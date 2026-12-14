using System.Net;
using System.Text.Json.Nodes;
using Area.Api.Health;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace Area.Api.Tests;

public class HealthTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task Health_is_healthy_and_reports_every_dependency_as_not_configured()
    {
        var response = await factory.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("healthy", (string?)body["status"]);
        var dependencies = body["dependencies"]!.AsObject();
        Assert.Equal(["database", "oidc", "scheduler"], dependencies.Select(pair => pair.Key).Order());
        Assert.All(dependencies, pair => Assert.Equal("not_configured", (string?)pair.Value));
    }

    [Fact]
    public async Task Health_answers_service_unavailable_and_reports_the_database_as_down_when_it_cannot_be_reached()
    {
        // Port 1 on loopback is closed: the connection is refused at once, no server needed.
        using var unreachable = factory.WithWebHostBuilder(host =>
        {
            host.UseSetting("ConnectionStrings:Database", "Host=127.0.0.1;Port=1;Database=area;Timeout=1");
            host.UseSetting("ConnectionStrings:Database", "Host=localhost;Database=area");
            host.UseSetting(TokenProtector.KeyConfigKey, ApiDatabaseFixture.TestKey);
            host.UseSetting(ServiceCollectionExtensions.MigrateAtStartupKey, "false");
            host.ConfigureTestServices(WithoutEngine);
        });

        var started = System.Diagnostics.Stopwatch.StartNew();
        var response = await unreachable.CreateClient().GetAsync("/health");
        started.Stop();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(3), $"/health took {started.Elapsed}");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("unhealthy", (string?)body["status"]);
        Assert.Equal("down", (string?)body["dependencies"]!["database"]);
        Assert.Equal("not_configured", (string?)body["dependencies"]!["oidc"]);
        Assert.Equal("not_configured", (string?)body["dependencies"]!["scheduler"]);
    }

    [Fact]
    public async Task Health_reports_a_healthy_probe_as_up_and_serves_json()
    {
        using var probed = factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => WithProbe(services, HealthCheckResult.Healthy())));

        var response = await probed.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("healthy", (string?)body["status"]);
        Assert.Equal("up", (string?)body["dependencies"]!["database"]);
    }

    [Fact]
    public async Task Health_answers_service_unavailable_when_a_dependency_is_down()
    {
        using var probed = factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => WithProbe(services, HealthCheckResult.Unhealthy())));

        var response = await probed.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("unhealthy", (string?)body["status"]);
        Assert.Equal("down", (string?)body["dependencies"]!["database"]);
    }

    [Fact]
    public async Task Health_answers_method_not_allowed_for_other_verbs()
    {
        var client = factory.CreateClient();

        // The document lists GET only; the endpoint has to stay honest about that.
        foreach (var method in new[] { HttpMethod.Post, HttpMethod.Delete, HttpMethod.Put })
        {
            Assert.Equal(HttpStatusCode.MethodNotAllowed, (await client.SendAsync(new HttpRequestMessage(method, "/health"))).StatusCode);
        }
    }

    [Fact]
    public async Task Health_answers_ok_and_names_the_dependency_degraded_when_a_probe_is_degraded()
    {
        using var probed = factory.WithWebHostBuilder(host =>
            host.ConfigureTestServices(services => WithProbe(services, HealthCheckResult.Degraded())));

        var response = await probed.CreateClient().GetAsync("/health");

        // Degraded is not an outage: the answer stays 200 and the dependency says so by itself.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("degraded", (string?)body["status"]);
        Assert.Equal("degraded", (string?)body["dependencies"]!["database"]);
    }

    [Fact]
    public async Task Health_reports_a_failing_probe_that_names_pending_as_down()
    {
        using var probed = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
            WithProbe(services, HealthCheckResult.Unhealthy(HealthOpenApi.Pending))));

        var response = await probed.CreateClient().GetAsync("/health");

        // A probe cannot write itself out of a failure: only a healthy probe chooses its own word.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("down", (string?)body["dependencies"]!["database"]);
    }

    [Fact]
    public void Every_registered_probe_is_named_by_the_contract()
    {
        var registered = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value
            .Registrations.Select(registration => registration.Name);

        // A probe under a name the document does not list would change the status code without
        // ever appearing in the body. Add the name to HealthOpenApi instead.
        Assert.Empty(registered.Except(HealthOpenApi.DependencyNames));
    }

    [Fact]
    public async Task OpenApi_document_lists_health()
    {
        var doc = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;
        var operation = doc["paths"]!["/health"]!["get"]!;
        var schema = operation["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        Assert.NotNull(operation["responses"]!["200"]);
        Assert.NotNull(operation["responses"]!["503"]);
        Assert.Equal(["healthy", "degraded", "unhealthy"],
            schema["properties"]!["status"]!["enum"]!.AsArray().Select(node => (string?)node));
        Assert.Equal(["not_configured", "pending", "up", "degraded", "down"],
            schema["properties"]!["dependencies"]!["properties"]!["database"]!["enum"]!
                .AsArray().Select(node => (string?)node));
        Assert.Equal(["database", "oidc", "scheduler"],
            schema["properties"]!["dependencies"]!["required"]!.AsArray().Select(node => (string?)node));
        Assert.DoesNotContain(operation["tags"]!.AsArray(), tag => (string?)tag is null);
    }

    [Fact]
    public async Task Health_answers_only_with_words_the_document_lists()
    {
        var client = factory.CreateClient();
        var body = JsonNode.Parse(await client.GetStringAsync("/health"))!;
        var operation = JsonNode.Parse(await client.GetStringAsync("/openapi.json"))!["paths"]!["/health"]!["get"]!;
        var schema = operation["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

        // The writer and the document are two pieces of code: this is what ties them together.
        var statusWords = schema["properties"]!["status"]!["enum"]!.AsArray().Select(node => (string?)node);
        Assert.Contains((string?)body["status"], statusWords);
        var dependencyWords = schema["properties"]!["dependencies"]!["properties"]!["database"]!["enum"]!
            .AsArray().Select(node => (string?)node);
        Assert.All(body["dependencies"]!.AsObject(), pair => Assert.Contains((string?)pair.Value, dependencyWords));
    }

    // The startup migration is declined through Database:MigrateAtStartup. The context stays, the
    // probe needs it; the engine's stores and loops go, because they would otherwise poll a
    // database that does not exist.
    private static void WithoutEngine(IServiceCollection services)
    {
        services.RemoveAll<ISchedulerStore>();
        services.RemoveAll<IRunQueue>();
        foreach (var loop in services.Where(d =>
                     d.ImplementationType == typeof(HookScheduler) || d.ImplementationType == typeof(RunWorker)).ToList())
        {
            services.Remove(loop);
        }
    }

    // Program registers its own database probe; this drops that one registration and puts the
    // test probe in its place, leaving any other probe (oidc, scheduler) untouched.
    private static void WithProbe(IServiceCollection services, HealthCheckResult result)
    {
        services.Configure<HealthCheckServiceOptions>(options =>
        {
            var current = options.Registrations.Single(registration => registration.Name == HealthOpenApi.Database);
            options.Registrations.Remove(current);
        });
        services.AddHealthChecks().AddCheck(HealthOpenApi.Database, () => result);
    }
}

/// <summary>/health against the suite's real PostgreSQL: the probe has to reach it, not guess.
/// Tagged Integration: it needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class HealthDatabaseTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    [Fact]
    public async Task Health_is_healthy_and_reports_the_database_as_up_when_it_answers()
    {
        var response = await api.Client().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("healthy", (string?)body["status"]);
        Assert.Equal("up", (string?)body["dependencies"]!["database"]);
    }
}

using System.Net;
using System.Text.Json.Nodes;
using Area.Api.Health;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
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
        Assert.All(dependencies, pair => Assert.Equal("not_configured", (string?)pair.Value!["status"]));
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

        // The first request of a fresh host pays for startup, which is not what the second budget is about.
        var client = unreachable.CreateClient();
        await client.GetAsync("/health");

        var started = System.Diagnostics.Stopwatch.StartNew();
        var response = await client.GetAsync("/health");
        started.Stop();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1), $"/health took {started.Elapsed}");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("unhealthy", (string?)body["status"]);
        Assert.Equal("down", Status(body, "database"));
        Assert.Equal("not_configured", Status(body, "oidc"));
        Assert.Equal("not_configured", Status(body, "scheduler"));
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
        Assert.Equal("up", Status(body, "database"));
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
        Assert.Equal("down", Status(body, "database"));
    }

    [Fact]
    public async Task Health_lists_one_entry_per_dependency_with_its_own_status_and_duration()
    {
        var beat = new FakeHeartbeat(Now, new SchedulerPass(Due: 2, Enqueued: 2, Skipped: 0, Failed: 0));
        using var probed = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            WithProbe(services, HealthCheckResult.Healthy());
            WithIdentityProvider(services, (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)));
            services.AddSingleton<TimeProvider>(new TestClock(Now));
            services.AddSingleton<IHostedService>(beat);
        }));

        var response = await probed.CreateClient().GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("healthy", (string?)body["status"]);
        Assert.True((long?)body["durationMs"] >= 0);
        var dependencies = body["dependencies"]!.AsObject();
        Assert.Equal(["database", "oidc", "scheduler"], dependencies.Select(pair => pair.Key).Order());
        Assert.All(dependencies, pair =>
        {
            Assert.Equal("up", (string?)pair.Value!["status"]);
            Assert.True((long?)pair.Value["durationMs"] >= 0);
        });
    }

    [Fact]
    public async Task Health_names_the_identity_provider_degraded_and_stays_ok_when_it_cannot_be_reached()
    {
        using var probed = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            WithProbe(services, HealthCheckResult.Healthy());
            WithIdentityProvider(services, (_, _) => throw new HttpRequestException("no route to host"));
        }));

        var response = await probed.CreateClient().GetAsync("/health");

        // The provider only matters for sign-in: the container must not be pulled for it.
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("degraded", (string?)body["status"]);
        Assert.Equal("degraded", Status(body, "oidc"));
        Assert.Equal("up", Status(body, "database"));
    }

    [Fact]
    public async Task Health_answers_in_under_one_second_when_dependencies_never_answer()
    {
        using var probed = factory.WithWebHostBuilder(host => host.ConfigureTestServices(services =>
        {
            WithHangingDatabase(services);
            WithIdentityProvider(services, async (_, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
        }));
        var client = probed.CreateClient();
        await client.GetAsync("/health");

        var started = System.Diagnostics.Stopwatch.StartNew();
        var response = await client.GetAsync("/health");
        started.Stop();

        // The identity provider is cut at its own budget and the database at the ceiling; both ran
        // together, so the answer takes the longer of the two, not their sum.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(1), $"/health took {started.Elapsed}");
        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.Equal("down", Status(body, "database"));
        Assert.Equal("degraded", Status(body, "oidc"));
        Assert.Equal("not_configured", Status(body, "scheduler"));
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
        Assert.Equal("degraded", Status(body, "database"));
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
        Assert.Equal("down", Status(body, "database"));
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
            schema["properties"]!["dependencies"]!["properties"]!["database"]!["properties"]!["status"]!["enum"]!
                .AsArray().Select(node => (string?)node));
        Assert.Equal(["status", "durationMs"],
            schema["properties"]!["dependencies"]!["properties"]!["database"]!["required"]!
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
        var dependencyWords = schema["properties"]!["dependencies"]!["properties"]!["database"]!["properties"]!["status"]!["enum"]!
            .AsArray().Select(node => (string?)node);
        Assert.All(body["dependencies"]!.AsObject(), pair => Assert.Contains((string?)pair.Value!["status"], dependencyWords));
    }

    private static string? Status(JsonNode body, string dependency) => (string?)body["dependencies"]![dependency]!["status"];

    // The identity provider's own client, aimed at a handler instead of the network, with one
    // configured provider so there is an endpoint to ask.
    private static void WithIdentityProvider(
        IServiceCollection services, Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer)
    {
        services.AddSingleton(new OAuthProviders([FakeOAuthServer.Provider()]));
        services.AddSingleton(new OAuthTokenClient(new HttpClient(new StubHandler(answer))));
    }

    // Keeps the database registration, so its time ceiling stays, and swaps what it runs for a
    // probe that waits for ever.
    private static void WithHangingDatabase(IServiceCollection services) =>
        services.Configure<HealthCheckServiceOptions>(options =>
            options.Registrations.Single(registration => registration.Name == HealthOpenApi.Database).Factory =
                _ => new HangingCheck());

    private sealed class HangingCheck : IHealthCheck
    {
        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return HealthCheckResult.Healthy();
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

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

/// <summary>The probes on their own, with a hand-made clock, a stub for the identity provider's HTTP
/// client and a fake scheduler heartbeat: no network, no database.</summary>
public class HealthProbeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(5);
    private static readonly SchedulerPass Drained = new(Due: 3, Enqueued: 3, Skipped: 0, Failed: 0);

    private readonly TestClock _clock = new(Now);

    [Fact]
    public async Task The_scheduler_is_not_configured_when_the_engine_is_off()
    {
        var result = await SchedulerCheck(heartbeat: null).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(HealthOpenApi.NotConfigured, result.Description);
    }

    [Fact]
    public async Task The_scheduler_is_pending_until_its_first_pass_has_finished()
    {
        var result = await SchedulerCheck(new FakeHeartbeat(null, null)).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(HealthOpenApi.Pending, result.Description);
    }

    [Fact]
    public async Task The_scheduler_is_up_while_its_last_pass_is_recent_and_queued_what_was_due()
    {
        var check = SchedulerCheck(new FakeHeartbeat(Now, Drained));
        _clock.Advance(Tick * 3);

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(HealthOpenApi.Up, result.Description);
    }

    [Fact]
    public async Task The_scheduler_is_down_once_three_ticks_pass_without_a_finished_pass()
    {
        var check = SchedulerCheck(new FakeHeartbeat(Now, Drained));
        _clock.Advance(Tick * 3 + TimeSpan.FromSeconds(1));

        var result = await check.CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Unhealthy, result.Status);
    }

    [Fact]
    public async Task The_scheduler_is_degraded_when_the_last_pass_found_due_areas_and_queued_none()
    {
        var stuck = new SchedulerPass(Due: 4, Enqueued: 0, Skipped: 0, Failed: 4);

        var result = await SchedulerCheck(new FakeHeartbeat(Now, stuck)).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task The_scheduler_stays_up_when_another_replica_claimed_every_due_area()
    {
        var shared = new SchedulerPass(Due: 4, Enqueued: 0, Skipped: 4, Failed: 0);

        var result = await SchedulerCheck(new FakeHeartbeat(Now, shared)).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
    }

    [Fact]
    public async Task The_identity_provider_is_not_configured_without_a_provider()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));

        var result = await OidcCheck(handler).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(HealthOpenApi.NotConfigured, result.Description);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task The_identity_provider_is_up_for_any_answer_below_500_even_one_that_refuses_the_request()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.MethodNotAllowed)));

        var result = await OidcCheck(handler, FakeOAuthServer.Provider()).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Healthy, result.Status);
        Assert.Equal(HealthOpenApi.Up, result.Description);
    }

    [Fact]
    public async Task The_identity_provider_is_degraded_when_it_answers_a_server_error()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)));

        var result = await OidcCheck(handler, FakeOAuthServer.Provider()).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(HealthStatus.Degraded, result.Status);
    }

    [Fact]
    public async Task The_identity_provider_is_degraded_within_its_budget_when_it_never_answers()
    {
        var handler = new StubHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var check = OidcCheck(handler, FakeOAuthServer.Provider());

        var started = System.Diagnostics.Stopwatch.StartNew();
        var result = await check.CheckHealthAsync(new HealthCheckContext());
        started.Stop();

        Assert.Equal(HealthStatus.Degraded, result.Status);
        Assert.True(started.Elapsed < TimeSpan.FromMilliseconds(800), $"the probe took {started.Elapsed}");
    }

    [Fact]
    public async Task The_identity_provider_answer_is_kept_for_thirty_seconds_then_asked_again()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var check = OidcCheck(handler, FakeOAuthServer.Provider());

        await check.CheckHealthAsync(new HealthCheckContext());
        _clock.Advance(TimeSpan.FromSeconds(29));
        await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(1, handler.Calls);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(2, handler.Calls);
    }

    [Fact]
    public async Task A_provider_that_serves_both_connections_and_sign_in_is_asked_once()
    {
        var handler = new StubHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)));
        var login = new LoginProviders([FakeOAuthServer.Provider("fake-login")], "http://localhost:8081/login");

        await OidcCheck(handler, [FakeOAuthServer.Provider()], login).CheckHealthAsync(new HealthCheckContext());

        Assert.Equal(1, handler.Calls);
    }

    private SchedulerHealthCheck SchedulerCheck(FakeHeartbeat? heartbeat)
    {
        var services = new ServiceCollection().AddSingleton<TimeProvider>(_clock);
        if (heartbeat is not null)
        {
            services.AddSingleton<IHostedService>(heartbeat);
        }
        return new SchedulerHealthCheck(services.BuildServiceProvider());
    }

    private OidcHealthCheck OidcCheck(StubHandler handler, params OAuthProvider[] providers) =>
        OidcCheck(handler, providers, login: null);

    private OidcHealthCheck OidcCheck(StubHandler handler, OAuthProvider[] providers, LoginProviders? login)
    {
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(_clock)
            .AddSingleton(new OAuthProviders(providers))
            .AddSingleton(new OAuthTokenClient(new HttpClient(handler)));
        if (login is not null)
        {
            services.AddSingleton(login);
        }
        return new OidcHealthCheck(services.BuildServiceProvider());
    }
}

/// <summary>A scheduler heartbeat that holds whatever the test gives it.</summary>
public sealed class FakeHeartbeat(DateTimeOffset? at, SchedulerPass? pass) : IHostedService, ISchedulerHeartbeat
{
    public SchedulerBeat? Last => at is { } time && pass is not null ? new SchedulerBeat(time, pass) : null;

    public TimeSpan Tick => TimeSpan.FromSeconds(5);

    public Task StartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>An HttpMessageHandler that answers with what the test says and counts the calls.</summary>
public sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
{
    private int _calls;

    public int Calls => _calls;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _calls);
        return answer(request, cancellationToken);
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
        Assert.Equal("up", (string?)body["dependencies"]!["database"]!["status"]);
    }
}

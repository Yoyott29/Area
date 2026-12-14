using System.Text.Json.Nodes;
using Area.Abstractions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// /about.json comes from the registry, so a connector that declares AuthKind.OAuth2 shows up as "oauth2"
/// with no change to the engine. Needs no Docker; tagged Integration so that gate runs it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class OAuthAboutTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task A_service_declared_oauth2_is_published_as_oauth2()
    {
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddService(new ServiceInfo("fake", "Fake OAuth service", AuthKind.OAuth2))));

        var about = JsonNode.Parse(await host.CreateClient().GetStringAsync("/about.json"))!;

        var services = about["server"]!["services"]!.AsArray();
        Assert.Equal("oauth2", (string?)services.Single(s => (string?)s!["name"] == "fake")!["auth"]);
        Assert.Equal("none", (string?)services.Single(s => (string?)s!["name"] == "timer")!["auth"]);
    }
}

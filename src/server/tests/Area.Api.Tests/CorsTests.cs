using Area.Api;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

public class CorsTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("http://localhost:8081", true)]
    [InlineData("http://evil.example", false)]
    public async Task Only_configured_origins_get_the_cors_header(string origin, bool allowed)
    {
        using var configured = factory.WithWebHostBuilder(host => host.UseSetting(Cors.AllowedOriginsKey, "http://localhost:8081"));
        using var request = new HttpRequestMessage(HttpMethod.Get, "/about.json");
        request.Headers.Add("Origin", origin);

        var response = await configured.CreateClient().SendAsync(request);

        Assert.Equal(allowed, response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}

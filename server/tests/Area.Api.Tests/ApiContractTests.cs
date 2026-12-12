using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

// Every route the web and mobile clients use, with its status codes.
public class ApiContractTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("post", "/auth/register", "201,400,409")]
    [InlineData("post", "/auth/login", "200,401")]
    [InlineData("get", "/me", "200,401")]
    [InlineData("get", "/areas", "200,401")]
    [InlineData("post", "/areas", "201,400,401")]
    [InlineData("get", "/areas/{id}", "200,401,404")]
    [InlineData("patch", "/areas/{id}", "200,401,404")]
    [InlineData("delete", "/areas/{id}", "204,401,404")]
    [InlineData("get", "/connections/{serviceId}/start", "200,401,404")]
    [InlineData("get", "/connections/callback", "200,400,403,502,503")]
    public async Task OpenApi_document_lists_the_route_with_its_status_codes(string method, string path, string statusCodes)
    {
        var doc = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;

        var operation = doc["paths"]?[path]?[method];
        Assert.NotNull(operation);
        var documented = operation["responses"]!.AsObject().Select(pair => pair.Key).Order();
        Assert.Equal(statusCodes.Split(',').Order(), documented);
    }

    [Theory]
    [InlineData("get", "/me", true)]
    [InlineData("post", "/auth/login", false)]
    [InlineData("post", "/auth/register", false)]
    [InlineData("get", "/areas", true)]
    [InlineData("post", "/areas", true)]
    [InlineData("get", "/areas/{id}", true)]
    [InlineData("patch", "/areas/{id}", true)]
    [InlineData("delete", "/areas/{id}", true)]
    [InlineData("get", "/connections/{serviceId}/start", true)]
    [InlineData("get", "/connections/callback", false)]
    public async Task OpenApi_document_marks_the_routes_that_need_a_bearer_token(string method, string path, bool needsToken)
    {
        var doc = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;

        Assert.Equal("bearer", doc["components"]?["securitySchemes"]?["Bearer"]?["scheme"]?.GetValue<string>());
        var security = doc["paths"]![path]![method]!["security"]?.AsArray();
        Assert.Equal(needsToken, security?.Any(requirement => requirement!.AsObject().ContainsKey("Bearer")) == true);
    }

    [Fact]
    public void A_jwt_secret_shorter_than_32_bytes_stops_the_server()
    {
        Assert.Throws<InvalidOperationException>(() => Auth.TokenService.CreateKey("too-short"));
    }
}

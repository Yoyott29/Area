using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

// Every route the web and mobile clients use, with its status codes.
public class ApiContractTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("post", "/auth/register", "201,400,409")]
    [InlineData("post", "/auth/login", "200,401,403")]
    [InlineData("get", "/auth/confirm", "200,302,400,405")]
    [InlineData("post", "/auth/confirm/resend", "202,429")]
    [InlineData("get", "/me", "200,401")]
    [InlineData("get", "/areas", "200,401")]
    [InlineData("post", "/areas", "201,400,401")]
    [InlineData("get", "/areas/{id}", "200,401,404")]
    [InlineData("patch", "/areas/{id}", "200,400,401,404")]
    [InlineData("delete", "/areas/{id}", "204,401,404")]
    [InlineData("get", "/areas/{id}/runs", "200,400,401,404")]
    [InlineData("post", "/areas/{id}/runs", "202,401,404")]
    [InlineData("post", "/hooks/{areaId}", "202,404,409")]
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
    [InlineData("get", "/auth/confirm", false)]
    [InlineData("post", "/auth/confirm/resend", false)]
    [InlineData("get", "/areas", true)]
    [InlineData("post", "/areas", true)]
    [InlineData("get", "/areas/{id}", true)]
    [InlineData("patch", "/areas/{id}", true)]
    [InlineData("delete", "/areas/{id}", true)]
    [InlineData("get", "/areas/{id}/runs", true)]
    [InlineData("post", "/areas/{id}/runs", true)]
    [InlineData("post", "/hooks/{areaId}", false)]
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
    public async Task OpenApi_document_describes_the_run_list_limit_as_an_optional_integer_query_parameter()
    {
        var doc = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;

        var parameters = doc["paths"]!["/areas/{id}/runs"]!["get"]!["parameters"]!.AsArray();
        var limit = Assert.Single(parameters, p => (string?)p!["name"] == "limit")!;
        Assert.Equal("query", (string?)limit["in"]);
        Assert.NotEqual(true, (bool?)limit["required"]);
        Assert.Equal("integer", (string?)limit["schema"]!["type"]);
    }

    [Fact]
    public void A_jwt_secret_shorter_than_32_bytes_stops_the_server()
    {
        Assert.Throws<InvalidOperationException>(() => Auth.TokenService.CreateKey("too-short"));
    }
}

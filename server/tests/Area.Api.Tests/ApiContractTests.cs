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
    public async Task OpenApi_document_lists_the_route_with_its_status_codes(string method, string path, string statusCodes)
    {
        var doc = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!;

        var operation = doc["paths"]?[path]?[method];
        Assert.NotNull(operation);
        var documented = operation["responses"]!.AsObject().Select(pair => pair.Key).Order();
        Assert.Equal(statusCodes.Split(',').Order(), documented);
    }
}

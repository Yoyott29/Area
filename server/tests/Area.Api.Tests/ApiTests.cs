using System.Net;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

public class ApiTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task OpenApi_document_is_served_and_lists_about_json()
    {
        var response = await factory.CreateClient().GetAsync("/openapi.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var doc = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        Assert.StartsWith("3.", (string?)doc["openapi"]);
        Assert.NotNull(doc["paths"]!["/about.json"]);
    }

    [Fact]
    public async Task About_json_lists_the_timer_service()
    {
        var about = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/about.json"))!;

        var timer = about["server"]!["services"]!.AsArray().Single(s => (string?)s!["name"] == "timer")!;
        var action = timer["actions"]!.AsArray().Single()!;
        Assert.Equal("timer.every_x_minutes", (string?)action["type"]);
        Assert.Equal("every_x_minutes", (string?)action["name"]);
        Assert.Equal(60, (int?)action["default_poll_interval_seconds"]);
        Assert.Equal(1, (int?)action["params"]!["properties"]!["minutes"]!["minimum"]);
        Assert.Equal("fired_at", (string?)action["outputs"]![0]!["key"]);

        // Everything a person reads in the catalogue is French; identifiers and keys are not.
        Assert.Equal("Se déclenche toutes les X minutes.", (string?)action["description"]);
        Assert.Equal("Intervalle en minutes", (string?)action["params"]!["properties"]!["minutes"]!["description"]);
        Assert.Equal("Heure du déclenchement, au format ISO 8601", (string?)action["outputs"]![0]!["description"]);
    }

    [Fact]
    public async Task Every_node_has_a_description_a_params_schema_and_outputs()
    {
        var about = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/about.json"))!;

        var nodes = about["server"]!["services"]!.AsArray()
            .SelectMany(s => s!["actions"]!.AsArray().Concat(s["reactions"]!.AsArray()));
        Assert.All(nodes, node =>
        {
            Assert.False(string.IsNullOrWhiteSpace((string?)node!["description"]));
            Assert.Equal("object", (string?)node["params"]!["type"]);
            Assert.NotEmpty(node["outputs"]!.AsArray());
        });
    }
}

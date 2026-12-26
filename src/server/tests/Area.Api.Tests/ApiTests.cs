using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Area.Core.Workflows;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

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
        var action = timer["actions"]!.AsArray().Single(a => (string?)a!["type"] == "timer.every_x_minutes")!;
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

    [Fact]
    public async Task About_json_publishes_seventeen_components_and_at_least_two_per_service()
    {
        var about = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/about.json"))!;

        var services = about["server"]!["services"]!.AsArray();
        var counts = services.ToDictionary(
            s => (string)s!["name"]!,
            s => s!["actions"]!.AsArray().Count + s["reactions"]!.AsArray().Count);
        Assert.Equal(17, counts.Values.Sum());
        Assert.All(counts, pair => Assert.True(pair.Value >= 2, $"{pair.Key} offers {pair.Value} component(s)."));
    }

    // The nodes published before the catalogue grew: same id, kind, wording, parameters and outputs.
    [Theory]
    [InlineData("timer", "actions", "timer.every_x_minutes", "Se déclenche toutes les X minutes.",
        "minutes", "fired_at")]
    [InlineData("github", "actions", "github.new_issue", "Se déclenche quand une issue est ouverte dans un dépôt.",
        "owner,repo", "number,title,url,author,labels")]
    [InlineData("gmail", "actions", "gmail.new_message",
        "Se déclenche quand un nouveau message arrive dans la boîte, filtré au besoin par une recherche Gmail.",
        "query,max_results", "message_id,thread_id,from,to,subject,snippet,received_at,label_ids")]
    [InlineData("github", "reactions", "github.comment_issue", "Publie un commentaire sur une issue d'un dépôt.",
        "owner,repo,issue_number,body", "url")]
    [InlineData("gmail", "reactions", "gmail.send_email", "Envoie un e-mail depuis le compte Gmail connecté.",
        "to,cc,subject,body,html", "message_id,thread_id")]
    [InlineData("discord", "reactions", "discord.send_webhook_message", "Envoie un message dans un canal Discord par un webhook.",
        "content,webhook_url", "content")]
    [InlineData("ntfy", "reactions", "ntfy.send_notification",
        "Envoie une notification push à tous les appareils abonnés à un sujet ntfy.",
        "topic,title,message", "message_id")]
    public async Task The_first_seven_nodes_keep_their_shape(
        string service, string kind, string type, string description, string parameters, string outputs)
    {
        var about = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/about.json"))!;

        var node = about["server"]!["services"]!.AsArray()
            .Single(s => (string?)s!["name"] == service)![kind]!.AsArray()
            .Single(n => (string?)n!["type"] == type)!;
        Assert.Equal(type[(type.IndexOf('.') + 1)..], (string?)node["name"]);
        Assert.Equal(description, (string?)node["description"]);
        Assert.Equal(parameters.Split(','), node["params"]!["properties"]!.AsObject().Select(p => p.Key));
        Assert.Equal(outputs.Split(','), node["outputs"]!.AsArray().Select(o => (string)o!["key"]!));
    }

    [Fact]
    public void A_workflow_made_of_the_new_nodes_passes_the_catalogue_validation()
    {
        var validator = factory.Services.GetRequiredService<WorkflowValidator>();
        var workflow = JsonDocument.Parse("""
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "github.new_pull_request", "params": { "owner": "octo", "repo": "demo" } },
              "steps": [
                { "id": "card", "type": "discord.send_embed_message",
                  "params": { "title": "{{ trigger.title }}", "url": "{{ trigger.url }}", "color": 3066993 } },
                { "id": "phone", "type": "ntfy.send_priority_notification",
                  "params": { "topic": "area-demo", "message": "{{ trigger.author }}", "priority": 4, "click": "{{ trigger.url }}" } }
              ]
            }
            """).RootElement;
        var daily = JsonDocument.Parse("""
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "timer.every_day_at", "params": { "hour": 8, "minute": 30 } },
              "steps": [ { "id": "ping", "type": "ntfy.send_notification", "params": { "topic": "t", "message": "{{ trigger.fired_at }}" } } ]
            }
            """).RootElement;

        Assert.Empty(validator.Validate(workflow));
        Assert.Empty(validator.Validate(daily));
    }

    [Fact]
    public void The_new_nodes_are_refused_with_their_french_message_when_a_parameter_is_wrong()
    {
        var validator = factory.Services.GetRequiredService<WorkflowValidator>();
        var workflow = JsonDocument.Parse("""
            {
              "schemaVersion": 1,
              "trigger": { "id": "trigger", "type": "timer.every_day_at", "params": { "hour": 24 } },
              "steps": [
                { "id": "card", "type": "discord.send_embed_message", "params": { "title": "t", "url": "ftp://x" } },
                { "id": "phone", "type": "ntfy.send_priority_notification", "params": { "topic": "t", "message": "m", "priority": 9 } }
              ]
            }
            """).RootElement;

        var errors = validator.Validate(workflow);

        Assert.Equal(
            ["definition.trigger.params.hour", "definition.steps[0].params.url", "definition.steps[1].params.priority"],
            errors.Select(e => e.Path));
        Assert.Equal(["out_of_range", "bad_format", "out_of_range"], errors.Select(e => e.Code));
        Assert.Equal("Le champ hour doit être un nombre compris entre 0 et 23.", errors[0].Message);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.Mvc;

namespace Area.Api.Tests;

/// <summary>Create, list, read, switch and delete automations against a real database. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class AreaTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    // Only the Timer connector exists for now, so: a timer trigger and a condition with empty branches.
    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [],
          "else": []
        }
        """).RootElement;
    private static readonly JsonElement UpdatedWorkflow =
        JsonDocument.Parse(Workflow.ToString().Replace("\"minutes\": 5", "\"minutes\": 10")).RootElement;

    [Fact]
    public async Task A_created_automation_can_be_listed_and_read()
    {
        var client = await api.LoggedInClientAsync();

        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Every 5 minutes", Workflow));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.Equal("Every 5 minutes", created.Name);
        Assert.True(created.Enabled);

        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{created.Id}"))!;
        Assert.True(JsonElement.DeepEquals(Workflow, read.Definition));

        var list = (await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!;
        Assert.Single(list);
        Assert.Equal("timer.every_x_minutes", list[0].TriggerType);
    }

    [Fact]
    public async Task An_invalid_workflow_gets_400_with_the_errors()
    {
        var client = await api.LoggedInClientAsync();
        var invalid = JsonDocument.Parse(Workflow.ToString().Replace("timer.every_x_minutes", "github.issue_opened")).RootElement;

        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("", invalid));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        Assert.Contains("name", problem.Errors.Keys);
        Assert.Contains("definition.trigger.type", problem.Errors.Keys);
        var codes = ((JsonElement)problem.Extensions["codes"]!).Deserialize<Dictionary<string, string[]>>()!;
        Assert.Equal(["name_length"], codes["name"]);
        Assert.Equal(["unknown_node_type"], codes["definition.trigger.type"]);
    }

    [Fact]
    public async Task An_automation_can_be_switched_off()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.False(read.Enabled);
    }

    [Fact]
    public async Task Patch_with_an_empty_body_leaves_enabled_alone()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.PatchAsync($"/areas/{area.Id}", JsonContent.Create(new { }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.True(read.Enabled);
    }

    [Fact]
    public async Task Patch_can_turn_an_automation_off_and_on()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var off = (await (await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(false))).Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.False(off.Enabled);
        var on = (await (await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(true))).Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.True(on.Enabled);
    }

    [Fact]
    public async Task Patch_can_update_the_name_and_workflow_definition()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.PatchAsJsonAsync(
            $"/areas/{area.Id}",
            new UpdateAreaRequest(null, "  Every 10 minutes  ", UpdatedWorkflow));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.Equal("Every 10 minutes", updated.Name);
        Assert.True(updated.Enabled);
        Assert.True(JsonElement.DeepEquals(UpdatedWorkflow, updated.Definition));
    }

    [Fact]
    public async Task Patch_rejects_an_invalid_workflow_without_changing_the_automation()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);
        var invalid = JsonDocument.Parse(Workflow.ToString().Replace(
            "timer.every_x_minutes",
            "unknown.trigger")).RootElement;

        var response = await client.PatchAsJsonAsync(
            $"/areas/{area.Id}",
            new UpdateAreaRequest(null, "Changed name", invalid));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.Equal(area.Name, read.Name);
        Assert.True(JsonElement.DeepEquals(Workflow, read.Definition));
    }

    [Fact]
    public async Task A_deleted_automation_is_gone()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.DeleteAsync($"/areas/{area.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/areas/{area.Id}")).StatusCode);
    }

    [Fact]
    public async Task Another_users_automation_gets_404()
    {
        var owner = await api.LoggedInClientAsync();
        var area = await CreateAsync(owner);
        var other = await api.LoggedInClientAsync();

        Assert.Empty((await other.GetFromJsonAsync<AreaSummary[]>("/areas"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/areas/{area.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(false))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/areas/{area.Id}")).StatusCode);
    }

    [Fact]
    public async Task Without_a_token_the_routes_answer_401()
    {
        var client = api.Client();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/areas")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Test", Workflow))).StatusCode);
    }

    private static async Task<AreaResponse> CreateAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest("Every 5 minutes", Workflow));
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
    }
}

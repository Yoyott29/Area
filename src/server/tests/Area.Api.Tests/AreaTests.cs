using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Api.Endpoints;
using Area.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>Create, list, read, switch and delete automations against a real database. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class AreaTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    // A timer trigger and a condition that is always true: the else reaction is never sent.
    private static readonly JsonElement Workflow = JsonDocument.Parse("""
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [],
          "condition": { "id": "has_time", "type": "core.condition",
                         "params": { "left": "{{ trigger.fired_at }}", "operator": "is_not_empty" } },
          "then": [],
          "else": [ { "id": "never", "type": "ntfy.send_notification", "params": { "topic": "area-tests", "message": "never sent" } } ]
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
    public async Task Patch_with_only_a_name_renames_and_keeps_the_workflow()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.PatchAsync($"/areas/{area.Id}", JsonContent.Create(new { name = "  Renamed  " }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.Equal("Renamed", updated.Name);
        Assert.True(updated.Enabled);
        Assert.True(JsonElement.DeepEquals(Workflow, updated.Definition));
        var list = (await client.GetFromJsonAsync<AreaSummary[]>("/areas"))!;
        Assert.Equal("timer.every_x_minutes", Assert.Single(list).TriggerType);
    }

    [Fact]
    public async Task Patch_with_a_blank_name_gets_400_and_keeps_the_old_name()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);

        var response = await client.PatchAsync($"/areas/{area.Id}", JsonContent.Create(new { name = "   " }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = (await response.Content.ReadFromJsonAsync<ValidationProblemDetails>())!;
        var codes = ((JsonElement)problem.Extensions["codes"]!).Deserialize<Dictionary<string, string[]>>()!;
        Assert.Equal(["name_length"], codes["name"]);
        var read = (await client.GetFromJsonAsync<AreaResponse>($"/areas/{area.Id}"))!;
        Assert.Equal(area.Name, read.Name);
    }

    [Fact]
    public async Task Patch_with_a_new_trigger_reschedules_the_automation_and_keeps_enabled()
    {
        var client = await api.LoggedInClientAsync();
        var area = await CreateAsync(client);
        // Paused, so the scheduler leaves the row alone, and moved away from the values PATCH must write.
        (await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(false))).EnsureSuccessStatusCode();
        using (var scope = api.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AreaDb>();
            await db.Areas.Where(a => a.Id == area.Id).ExecuteUpdateAsync(set => set
                .SetProperty(a => a.PollIntervalSeconds, 600)
                .SetProperty(a => a.NextPollAt, DateTimeOffset.UtcNow.AddDays(1)));
        }
        // The condition reads a key of the new trigger: fired_at is only published by the timer.
        var github = JsonDocument.Parse(Workflow.ToString()
            .Replace(
                "\"type\": \"timer.every_x_minutes\", \"params\": { \"minutes\": 5 }",
                "\"type\": \"github.new_issue\", \"params\": { \"owner\": \"octocat\", \"repo\": \"hello-world\" }")
            .Replace("{{ trigger.fired_at }}", "{{ trigger.title }}")).RootElement;

        var before = DateTimeOffset.UtcNow;
        var response = await client.PatchAsJsonAsync($"/areas/{area.Id}", new UpdateAreaRequest(Definition: github));
        var after = DateTimeOffset.UtcNow;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<AreaResponse>())!;
        Assert.False(updated.Enabled);
        Assert.True(JsonElement.DeepEquals(github, updated.Definition));
        using (var scope = api.Factory.Services.CreateScope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<AreaDb>().Areas.AsNoTracking().SingleAsync(a => a.Id == area.Id);
            Assert.Equal("github.new_issue", row.TriggerType);
            Assert.Equal(60, row.PollIntervalSeconds);
            Assert.InRange(row.NextPollAt, before.AddSeconds(-1), after.AddSeconds(1));
        }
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

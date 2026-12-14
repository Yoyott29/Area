using System.Text.Json;
using System.Text.Json.Nodes;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>
/// What the run worker does after a successful poll, on the demo workflows the repository ships:
/// steps, then the condition, then 'then' or 'else', each node recorded as its own step.
/// </summary>
public sealed class ReactionWorkerTests : ReactionHarness
{
    [Fact]
    public async Task A_labelled_bug_takes_then_with_references_resolved_and_one_row_per_node()
    {
        var run = Queue.Queue(AreaId, Load(Mvp));

        await PassAsync();

        Assert.Equal(["is_bug", "alert_discord", "mail_lead"], Queue.Reactions.Select(s => s.NodeId));
        Assert.All(Queue.Reactions, s => Assert.Null(s.Failure));
        var condition = Queue.Reactions[0];
        Assert.Equal(("core.condition", 1), (condition.NodeType, condition.Attempts));
        Assert.True(JsonElement.DeepEquals(Json("""{"left":["Bug","ui"],"operator":"contains","right":"bug"}"""), condition.Input!.Value));
        Assert.True(JsonElement.DeepEquals(Json("""{"result":true,"branch":"then"}"""), condition.Output!.Value));

        var alert = Assert.Single(Discord.Calls);
        Assert.Equal($"{run.RunId}:alert_discord", alert.IdempotencyKey);
        Assert.Equal("[BUG] #7 Crash on save (opened by ann)\nhttps://gh/7", alert.Parameters.GetProperty("content").GetString());
        Assert.Equal($"{run.RunId}:mail_lead", Assert.Single(Gmail.Calls).IdempotencyKey);
    }

    [Fact]
    public async Task An_issue_without_the_label_takes_else()
    {
        Labels = ["question"];
        Queue.Queue(AreaId, Load(Mvp));

        await PassAsync();

        Assert.Equal(["is_bug", "info_discord"], Queue.Reactions.Select(s => s.NodeId));
        Assert.Equal("else", Queue.Reactions[0].Output!.Value.GetProperty("branch").GetString());
        Assert.StartsWith("New issue #7", Assert.Single(Discord.Calls).Parameters.GetProperty("content").GetString());
        Assert.Empty(Gmail.Calls);
    }

    [Fact]
    public async Task The_four_reaction_demo_passes_the_archive_url_to_the_next_reactions()
    {
        Queue.Queue(AreaId, Load(Final));

        await PassAsync();

        Assert.Equal(["is_bug", "archive", "alert_discord", "mail_lead", "triage_slot"], Queue.Reactions.Select(s => s.NodeId));
        Assert.Contains("Archive: https://drive/bug-7.md", Discord.Calls[0].Parameters.GetProperty("content").GetString());
        Assert.Equal(24, Calendar.Calls[0].Parameters.GetProperty("start_in_hours").GetInt32());
    }

    [Fact]
    public async Task Steps_run_in_order_before_the_condition_and_the_condition_can_read_them()
    {
        Queue.Queue(AreaId, Load(Mvp, d =>
        {
            d["steps"] = Node("""
                [{"id":"archive","type":"drive.save_file","params":{"file_name":"bug-{{trigger.number}}.md"}},
                 {"id":"log","type":"discord.send_message","params":{"content":"saved {{archive.file_url}}"}}]
                """);
            d["condition"]!["params"] = Node("""{"left":"{{ archive.file_url }}","operator":"ends_with","right":".MD"}""");
        }));

        await PassAsync();

        Assert.Equal(["archive", "log", "is_bug", "alert_discord", "mail_lead"], Queue.Reactions.Select(s => s.NodeId));
        Assert.Equal("saved https://drive/bug-7.md", Discord.Calls[0].Parameters.GetProperty("content").GetString());
    }

    [Fact]
    public async Task An_empty_branch_ends_the_run_cleanly_after_the_condition()
    {
        Labels = [];
        Queue.Queue(AreaId, Load(Mvp, d => d["else"] = new JsonArray()));

        await PassAsync();

        Assert.Equal(["is_bug"], Queue.Reactions.Select(s => s.NodeId));
        Assert.Empty(Discord.Calls);
        Assert.Empty(Queue.Failures);
    }

    [Theory]
    [InlineData("""{"left":"{{trigger.milestone}}","operator":"is_empty"}""", "invalid_reference")]
    [InlineData("""{"left":"{{trigger.labels}}","operator":"greater_than","right":3}""", "invalid_condition")]
    public async Task A_condition_that_cannot_be_evaluated_fails_its_step_and_runs_neither_branch(string parameters, string code)
    {
        Queue.Queue(AreaId, Load(Mvp, d => d["condition"]!["params"] = Node(parameters)));

        await PassAsync();

        var step = Assert.Single(Queue.Reactions);
        Assert.Equal(("is_bug", code, true), (step.NodeId, step.Failure!.Code, step.Failure.Permanent));
        Assert.Empty(Discord.Calls);
        Assert.Single(Queue.Successes);
    }
}

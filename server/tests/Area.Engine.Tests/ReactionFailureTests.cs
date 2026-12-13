using System.ComponentModel.DataAnnotations;
using Area.Abstractions;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>
/// The run worker on what goes wrong or out of the ordinary after the trigger: a failing reaction,
/// several new events in one run, an illegal definition, and a definition with no reactions at all.
/// </summary>
public sealed class ReactionFailureTests : ReactionHarness
{
    [Fact]
    public async Task A_failed_reaction_is_recorded_and_a_later_reference_to_it_is_an_invalid_reference()
    {
        Queue.Queue(AreaId, Load(Final, d => d["then"]![0]!["type"] = "drive.broken"));

        await PassAsync();

        var steps = Queue.Reactions.ToDictionary(s => s.NodeId);
        Assert.Equal(("no_access", 1), (steps["archive"].Failure!.Code, steps["archive"].Attempts));
        Assert.Equal("invalid_reference", steps["alert_discord"].Failure!.Code);
        Assert.Null(steps["alert_discord"].Input);
        Assert.Equal("invalid_reference", steps["mail_lead"].Failure!.Code);
        Assert.Null(steps["triage_slot"].Failure);
        Assert.Empty(Discord.Calls);
    }

    [Fact]
    public async Task A_reaction_whose_params_fail_at_run_time_records_invalid_params_on_its_step()
    {
        // The real NodeBase binding, not a fake: the step's code is what the run history screen reads.
        ExtraNodes.Add(new StrictReaction());
        Queue.Queue(AreaId, Load(Final, d => d["then"]![0]!["type"] = StrictReaction.TypeName));

        await PassAsync();

        var failure = Queue.Reactions.Single(s => s.NodeId == "archive").Failure!;
        Assert.Equal("invalid_params", failure.Code);
        Assert.Contains("folder_id : Le champ folder_id est obligatoire.", failure.Message);
    }

    [Fact]
    public async Task Several_new_events_in_one_run_act_on_the_first_with_unsuffixed_keys()
    {
        Keys = ["issue-7", "issue-8"];
        var run = Queue.Queue(AreaId, Load(Mvp));

        await PassAsync();

        Assert.Equal(["is_bug", "alert_discord", "mail_lead"], Queue.Reactions.Select(s => s.NodeId));
        Assert.Equal($"{run.RunId}:alert_discord", Assert.Single(Discord.Calls).IdempotencyKey);
        Assert.Contains("#7", Discord.Calls[0].Parameters.GetProperty("content").GetString());
    }

    [Fact]
    public async Task A_definition_missing_else_fails_the_run_permanently_before_the_poll()
    {
        Queue.Queue(AreaId, Load(Mvp, d => d.Remove("else")));

        var trigger = await PassAsync();

        var failure = Assert.Single(Queue.Failures);
        Assert.Equal(("invalid_definition", true), (failure.Decision.ErrorCode, failure.Decision.DeadLetter));
        Assert.Contains("'else'", failure.Message);
        Assert.Null(failure.Step);
        Assert.Empty(trigger.Calls);
        Assert.Empty(Queue.Successes);
    }

    [Fact]
    public async Task A_trigger_only_definition_polls_and_records_exactly_as_before()
    {
        Queue.Queue(AreaId, Load(Mvp, d =>
        {
            d.Remove("condition");
            d.Remove("then");
            d.Remove("else");
        }));

        var trigger = await PassAsync();

        Assert.Single(trigger.Calls);
        var success = Assert.Single(Queue.Successes);
        Assert.Equal(("trigger", "github.issue_opened"), (success.Step.NodeId, success.Step.NodeType));
        Assert.Empty(Queue.Failures);
        Assert.Empty(Queue.Reactions);
    }

    private sealed record StrictParams(
        [property: Required(ErrorMessage = ValidationMessages.Required)] string FolderId);

    private sealed record StrictOutput(string FileUrl);

    // Needs a folder_id the shipped definitions never give it.
    private sealed class StrictReaction : Reaction<StrictParams, StrictOutput>
    {
        public const string TypeName = "drive.strict";

        public override string Type => TypeName;

        public override string Description => "Saves into a folder.";

        protected override Task<StrictOutput> ExecuteAsync(StrictParams parameters, ReactionContext ctx, CancellationToken ct) =>
            Task.FromResult(new StrictOutput("https://drive/" + parameters.FolderId));
    }
}

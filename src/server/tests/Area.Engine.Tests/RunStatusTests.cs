using Area.Abstractions;
using Area.Engine.Runs;
using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>
/// What the run says about itself once its reactions have run. The worker asks the queue to close the
/// run; the queue's own rule (the earliest failed step names the error) is covered by the integration tests.
/// </summary>
public sealed class RunStatusTests : ReactionHarness
{
    [Fact]
    public async Task A_run_whose_reaction_fails_permanently_ends_failed_with_the_error_code_of_that_step()
    {
        var run = Queue.Queue(AreaId, Load(Mvp, d => d["then"]![0]!["type"] = "drive.broken"));

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal((run.RunId, "failed", "no_access"), (finish.RunId, finish.Status, finish.ErrorCode));
        Assert.Null(finish.RetryAt);

        // The walk stopped at the failed step: the mail after it never ran.
        Assert.DoesNotContain(Queue.Reactions, s => s.NodeId == "mail_lead");
    }

    [Fact]
    public async Task A_transient_reaction_failure_waits_for_a_retry_with_the_configured_delay()
    {
        ExtraNodes.Add(Flaky);
        var run = Queue.Queue(AreaId, Load(Mvp, d => d["then"]![1]!["type"] = Flaky.Type));

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal((run.RunId, "waiting_retry", "transient_error"), (finish.RunId, finish.Status, finish.ErrorCode));

        // First wait: BaseDelaySeconds (5 s) moved by at most the 20 % jitter.
        var wait = finish.RetryAt!.Value - finish.Now;
        Assert.InRange(wait.TotalSeconds, 4, 6);
        Assert.Equal(1, Queue.Reactions.Single(s => s.NodeId == "mail_lead").Attempts);
    }

    [Fact]
    public async Task A_retry_skips_the_steps_that_succeeded_and_reuses_the_recorded_event()
    {
        ExtraNodes.Add(Flaky);
        var resume = new ResumeState(
            Json("""{"number":7,"title":"Crash on save","body":"","url":"https://gh/7","author":"ann","labels":["bug"]}"""),
            new Dictionary<string, System.Text.Json.JsonElement> { ["alert_discord"] = Json("""{"message_id":"m-1"}""") },
            new Dictionary<string, int> { ["mail_lead"] = 1 });
        Queue.Queue(AreaId, Load(Mvp, d => d["then"]![1]!["type"] = Flaky.Type), resume: resume);

        var trigger = await PassAsync();

        Assert.Empty(trigger.Calls);
        Assert.Empty(Discord.Calls);
        Assert.Single(Queue.Resumed);
        Assert.Equal(2, Queue.Reactions.Single(s => s.NodeId == "mail_lead").Attempts);
        Assert.Equal("waiting_retry", Assert.Single(Queue.Finishes).Status);
    }

    [Fact]
    public async Task A_transient_failure_on_the_last_attempt_dead_letters_the_run()
    {
        ExtraNodes.Add(Flaky);
        var resume = new ResumeState(
            Json("""{"number":7,"title":"Crash on save","body":"","url":"https://gh/7","author":"ann","labels":["bug"]}"""),
            new Dictionary<string, System.Text.Json.JsonElement> { ["alert_discord"] = Json("""{"message_id":"m-1"}""") },
            new Dictionary<string, int> { ["mail_lead"] = new EngineOptions().Retry.MaxAttempts - 1 });
        Queue.Queue(AreaId, Load(Mvp, d => d["then"]![1]!["type"] = Flaky.Type), resume: resume);

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal(("dead_letter", "transient_error", (DateTimeOffset?)null), (finish.Status, finish.ErrorCode, finish.RetryAt));
    }

    [Fact]
    public async Task A_retry_that_succeeds_ends_the_run_succeeded()
    {
        var resume = new ResumeState(
            Json("""{"number":7,"title":"Crash on save","body":"","url":"https://gh/7","author":"ann","labels":["bug"]}"""),
            new Dictionary<string, System.Text.Json.JsonElement> { ["alert_discord"] = Json("""{"message_id":"m-1"}""") },
            new Dictionary<string, int> { ["mail_lead"] = 2 });
        Queue.Queue(AreaId, Load(Mvp), resume: resume);

        await PassAsync();

        Assert.Empty(Discord.Calls);
        Assert.Single(Gmail.Calls);
        Assert.Equal("succeeded", Assert.Single(Queue.Finishes).Status);
    }

    private static readonly FakeReaction Flaky = new("mail.flaky", _ => throw new TransientNodeException("The mail server is unreachable."));

    [Fact]
    public async Task A_run_whose_reactions_all_succeed_ends_succeeded()
    {
        var run = Queue.Queue(AreaId, Load(Mvp));

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal((run.RunId, "succeeded", (string?)null), (finish.RunId, finish.Status, finish.ErrorCode));
    }

    [Fact]
    public async Task A_poll_that_produced_nothing_does_not_close_the_run()
    {
        Keys = [];
        Queue.Queue(AreaId, Load(Mvp));

        await PassAsync();

        Assert.Single(Queue.Successes);
        Assert.Empty(Queue.Reactions);
        Assert.Empty(Queue.Finishes);
    }

    [Fact]
    public async Task A_definition_without_reactions_does_not_close_the_run()
    {
        Queue.Queue(AreaId, Load(Mvp, d =>
        {
            d.Remove("condition");
            d.Remove("then");
            d.Remove("else");
        }));

        await PassAsync();

        Assert.Empty(Queue.Reactions);
        Assert.Empty(Queue.Finishes);
    }

    [Fact]
    public async Task A_poll_that_failed_does_not_close_the_run()
    {
        Queue.Queue(AreaId, Load(Mvp, d => d.Remove("else")));

        await PassAsync();

        Assert.Single(Queue.Failures);
        Assert.Empty(Queue.Finishes);
    }
}

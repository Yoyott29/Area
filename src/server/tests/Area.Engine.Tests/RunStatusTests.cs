using static Area.Engine.Tests.Fixtures;

namespace Area.Engine.Tests;

/// <summary>
/// What the run says about itself once its reactions have run. The worker asks the queue to close the
/// run; the queue's own rule (the earliest failed step names the error) is covered by the integration tests.
/// </summary>
public sealed class RunStatusTests : ReactionHarness
{
    [Fact]
    public async Task A_run_whose_reaction_fails_ends_failed_with_the_error_code_of_that_step()
    {
        var run = Queue.Queue(AreaId, Load(Mvp, d => d["then"]![0]!["type"] = "drive.broken"));

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal((run.RunId, "failed", "no_access"), (finish.RunId, finish.Status, finish.ErrorCode));

        // The reactions after the failed one still ran: the status comes from the steps, not from a stop.
        Assert.Null(Queue.Reactions.Single(s => s.NodeId == "mail_lead").Failure);
    }

    [Fact]
    public async Task A_run_with_several_failed_steps_takes_the_error_code_of_the_earliest()
    {
        // alert_discord fails with no_access, then mail_lead with unknown_reaction.
        Queue.Queue(AreaId, Load(Mvp, d =>
        {
            d["then"]![0]!["type"] = "drive.broken";
            d["then"]![1]!["type"] = "mail.unregistered";
        }));

        await PassAsync();

        var finish = Assert.Single(Queue.Finishes);
        Assert.Equal(("failed", "no_access"), (finish.Status, finish.ErrorCode));
        Assert.Equal(["no_access", "unknown_reaction"], Queue.Reactions.Where(s => s.Failure is not null).Select(s => s.Failure!.Code));
    }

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

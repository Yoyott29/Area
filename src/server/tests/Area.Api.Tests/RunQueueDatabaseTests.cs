using System.Globalization;
using System.Text.Json;
using Area.Engine.Runs;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

namespace Area.Api.Tests;

/// <summary>
/// The worker's promises are kept by SQL, not by C#: two replicas taking different runs, an event
/// recorded once, a run that comes back after a worker dies. These tests run the queue against a
/// real PostgreSQL. Integration, like DatabaseTests: they need Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class RunQueueDatabaseTests : IAsyncLifetime
{
    // Whole seconds: timestamptz keeps microseconds, so every value written comes back equal.
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private static readonly JsonElement Definition = Json(
        """{"schemaVersion":1,"trigger":{"id":"trigger","type":"timer.every_x_minutes","params":{"minutes":5}}}""");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("area")
        .WithUsername("area")
        .WithPassword("area-test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task Two_workers_reading_the_same_queue_take_different_runs()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        await AddRunAsync(db, area, "queued", Now);
        await AddRunAsync(db, area, "queued", Now);

        await using var first = await new RunQueue(NewDb()).TakeNextAsync(Now, CancellationToken.None);
        await using var second = await new RunQueue(NewDb()).TakeNextAsync(Now, CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first!.Run.RunId, second!.Run.RunId);
    }

    [Fact]
    public async Task A_run_handed_to_a_worker_that_never_settles_it_is_queued_again_unchanged()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        var taken = await new RunQueue(NewDb()).TakeNextAsync(Now, CancellationToken.None);
        Assert.NotNull(taken);
        await taken!.DisposeAsync(); // the worker dies here: nothing was written

        var again = await new RunQueue(NewDb()).TakeNextAsync(Now, CancellationToken.None);
        Assert.Equal(run.Id, again!.Run.RunId);
        await again.DisposeAsync();

        await db.Entry(run).ReloadAsync();
        Assert.Equal("queued", run.Status);
        Assert.Null(run.FinishedAt);
        Assert.Equal(0, await db.RunSteps.CountAsync(step => step.RunId == run.Id));
    }

    [Fact]
    public async Task A_succeeded_run_stops_being_due_and_leaves_one_step_marked_succeeded()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);
        await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None);

        await db.Entry(run).ReloadAsync();
        Assert.Equal("succeeded", run.Status);
        Assert.Null(run.NextAttemptAt);
        Assert.Equal(Now, run.FinishedAt);

        var step = Assert.Single(await db.RunSteps.Where(s => s.RunId == run.Id).ToListAsync());
        Assert.Equal("succeeded", step.Status);
        Assert.Equal(1, step.Attempts);
        Assert.Equal($"{run.Id}:trigger", step.IdempotencyKey);

        Assert.Null(await Queue().TakeNextAsync(Now, CancellationToken.None));
    }

    [Fact]
    public async Task The_same_event_seen_twice_stays_one_row_and_is_new_only_the_first_time()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var first = await AddRunAsync(db, area, "queued", Now);
        var second = await AddRunAsync(db, area, "queued", Now.AddMinutes(5));

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            var fresh = await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None);
            Assert.Equal(["tick-1"], fresh);
        }

        await using (var claimed = await Queue().TakeNextAsync(Now.AddMinutes(5), CancellationToken.None))
        {
            Assert.NotNull(claimed);
            Assert.Equal(second.Id, claimed!.Run.RunId);

            // The second run polls the same window: the key is already seen, so nothing is new.
            var fresh = await claimed.SucceedAsync(Step(1), [Event("tick-1")], null, Now.AddMinutes(5), CancellationToken.None);
            Assert.Empty(fresh);
        }

        Assert.Equal(1, await db.SeenEvents.CountAsync(seen => seen.AreaId == area.Id && seen.EventKey == "tick-1"));
        Assert.Equal(1, await db.SeenEvents.CountAsync());

        // The second poll acted on nothing: it left no run, only the first execution is in the history.
        Assert.Equal([first.Id], await db.Runs.Select(r => r.Id).ToListAsync());
    }

    [Fact]
    public async Task Two_unseen_events_are_acted_on_one_per_run_and_the_cursor_moves_only_after_the_last()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var first = await AddRunAsync(db, area, "queued", Now);
        var second = await AddRunAsync(db, area, "queued", Now.AddMinutes(5));
        var cursor = Json("""{"after":"2026-12-07T09:00:00Z"}""");

        // A trigger that reports both issues until its cursor moves: what the real ones do.
        var polled = new[] { Event("issue-1"), Event("issue-2") };

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            Assert.Equal(first.Id, claimed!.Run.RunId);
            Assert.Equal(["issue-1"], await claimed.SucceedAsync(Step(1), polled, cursor, Now, CancellationToken.None));
        }

        // Only the acted event is seen, and the cursor stays where it was: issue-2 will be reported again.
        Assert.Equal(["issue-1"], await db.SeenEvents.Select(s => s.EventKey).ToListAsync());
        await db.Entry(area).ReloadAsync();
        Assert.True(JsonElement.DeepEquals(Json("{}"), area.TriggerState));
        Assert.Equal(
            [("issue-1", true, true), ("issue-2", true, false)],
            await TriggerStepAsync(db, first));

        await using (var claimed = await Queue().TakeNextAsync(Now.AddMinutes(5), CancellationToken.None))
        {
            Assert.Equal(second.Id, claimed!.Run.RunId);
            Assert.Null(claimed.Run.Cursor);
            Assert.Equal(["issue-2"], await claimed.SucceedAsync(Step(1), polled, cursor, Now.AddMinutes(5), CancellationToken.None));
        }

        Assert.Equal(["issue-1", "issue-2"], await db.SeenEvents.Select(s => s.EventKey).OrderBy(k => k).ToListAsync());
        await db.Entry(area).ReloadAsync();
        Assert.True(JsonElement.DeepEquals(cursor, area.TriggerState));
        Assert.Equal(
            [("issue-1", false, false), ("issue-2", true, true)],
            await TriggerStepAsync(db, second));
    }

    [Fact]
    public async Task An_event_the_area_already_saw_is_passed_over_for_the_next_unseen_one()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        await AddRunAsync(db, area, "queued", Now);
        db.SeenEvents.Add(new SeenEvent { AreaId = area.Id, EventKey = "issue-1" });
        await db.SaveChangesAsync();
        var cursor = Json("""{"after":"2026-12-07T09:00:00Z"}""");

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);
        var acted = await claimed!.SucceedAsync(Step(1), [Event("issue-1"), Event("issue-2")], cursor, Now, CancellationToken.None);

        // Nothing is left over, so the cursor moves with this run.
        Assert.Equal(["issue-2"], acted);
        await db.Entry(area).ReloadAsync();
        Assert.True(JsonElement.DeepEquals(cursor, area.TriggerState));
    }

    [Fact]
    public async Task A_scheduled_poll_that_found_nothing_leaves_no_run_and_keeps_what_the_poll_moved()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now, PollRun.EventKey(Now));
        var cursor = Json("""{"after":"2026-12-07T09:00:00Z"}""");

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            Assert.Empty(await claimed!.SucceedAsync(Step(1), [], cursor, Now, CancellationToken.None));
        }

        Assert.False(await db.Runs.AnyAsync(r => r.Id == run.Id));
        Assert.Equal(0, await db.RunSteps.CountAsync());
        await db.Entry(area).ReloadAsync();
        Assert.True(JsonElement.DeepEquals(cursor, area.TriggerState));
        Assert.Equal(Now, area.NextPollAt);
    }

    [Fact]
    public async Task A_scheduled_poll_whose_events_were_all_seen_leaves_no_run()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        await AddRunAsync(db, area, "queued", Now, PollRun.EventKey(Now));
        var again = await AddRunAsync(db, area, "queued", Now.AddMinutes(5), PollRun.EventKey(Now.AddMinutes(5)));

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            Assert.Equal(["tick-1"], await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None));
        }

        await using (var claimed = await Queue().TakeNextAsync(Now.AddMinutes(5), CancellationToken.None))
        {
            Assert.Empty(await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now.AddMinutes(5), CancellationToken.None));
        }

        Assert.False(await db.Runs.AnyAsync(r => r.Id == again.Id));
        Assert.Equal(1, await db.Runs.CountAsync());
    }

    [Fact]
    public async Task A_manual_run_with_nothing_to_act_on_is_kept_and_listed_with_its_trigger_step()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now, "manual:" + Now.ToString("O", CultureInfo.InvariantCulture));

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            Assert.Empty(await claimed!.SucceedAsync(Step(1), [], null, Now, CancellationToken.None));
        }

        await db.Entry(run).ReloadAsync();
        Assert.Equal("succeeded", run.Status);
        Assert.Equal(Now, run.FinishedAt);
        var step = Assert.Single(await db.RunSteps.Where(s => s.RunId == run.Id).ToListAsync());
        Assert.Equal("succeeded", step.Status);
        Assert.Empty(await TriggerStepAsync(db, run));
    }

    [Fact]
    public async Task A_run_whose_reaction_waits_for_a_retry_resumes_with_the_recorded_event_and_skips_what_succeeded()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            Assert.Null(claimed!.Run.Resume);
            await claimed.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None, reactionsFollow: true);

            // While its reactions run, the run is held by a lease, not shown as finished.
            await db.Entry(run).ReloadAsync();
            Assert.Equal(("running", Now + RunQueue.RunningLease, (DateTimeOffset?)null), (run.Status, run.NextAttemptAt, run.FinishedAt));

            await claimed.RecordReactionAsync(Reaction("alert", Now.AddSeconds(1), null), Now.AddSeconds(2), CancellationToken.None);
            await claimed.RecordReactionAsync(Reaction("mail", Now.AddSeconds(2), "timeout"), Now.AddSeconds(3), CancellationToken.None);
            await claimed.FinishRunAsync(new RunOutcome("waiting_retry", "timeout", Now.AddSeconds(30)), Now.AddSeconds(3), CancellationToken.None);
        }

        await db.Entry(run).ReloadAsync();
        Assert.Equal(("waiting_retry", "timeout", Now.AddSeconds(30)), (run.Status, run.ErrorCode, run.NextAttemptAt));
        Assert.Null(run.FinishedAt);

        await using var retry = await Queue().TakeNextAsync(Now.AddSeconds(30), CancellationToken.None);
        var resume = retry!.Run.Resume!;
        Assert.Equal("hello", resume.TriggerOutput.GetProperty("text").GetString());
        Assert.Equal(["alert"], resume.Succeeded.Keys);
        Assert.Equal(1, resume.Attempts["mail"]);

        await retry.ResumeAsync(Now.AddSeconds(30), CancellationToken.None);
        await db.Entry(run).ReloadAsync();
        Assert.Equal("running", run.Status);
    }

    [Fact]
    public async Task A_run_closed_with_an_outcome_takes_its_status_and_error_code()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);
        await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None, reactionsFollow: true);
        await claimed.RecordReactionAsync(Reaction("alert", Now.AddSeconds(1), "no_access"), Now.AddSeconds(2), CancellationToken.None);
        await claimed.FinishRunAsync(new RunOutcome("failed", "no_access", null), Now.AddSeconds(3), CancellationToken.None);

        await db.Entry(run).ReloadAsync();
        Assert.Equal(("failed", "no_access", Now.AddSeconds(3)), (run.Status, run.ErrorCode, run.FinishedAt));
        Assert.Null(run.NextAttemptAt);
    }

    [Fact]
    public async Task A_run_whose_reactions_all_succeeded_ends_succeeded()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);
        await claimed!.SucceedAsync(Step(1), [Event("tick-1")], null, Now, CancellationToken.None, reactionsFollow: true);
        await claimed.RecordReactionAsync(Reaction("alert", Now.AddSeconds(1), null), Now.AddSeconds(2), CancellationToken.None);
        await claimed.FinishRunAsync(RunOutcome.Succeeded, Now.AddSeconds(3), CancellationToken.None);

        await db.Entry(run).ReloadAsync();
        Assert.Equal("succeeded", run.Status);
        Assert.Null(run.ErrorCode);
    }

    [Fact]
    public async Task A_failed_attempt_waits_and_the_next_attempt_updates_the_same_step()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            await claimed!.FailAsync(Step(1), new RetryDecision("transient_error", Now.AddMinutes(2)), "rate limited", Now, CancellationToken.None);
        }

        await db.Entry(run).ReloadAsync();
        Assert.Equal("waiting_retry", run.Status);
        Assert.Equal(Now.AddMinutes(2), run.NextAttemptAt);
        Assert.Equal("transient_error", run.ErrorCode);

        // The wait has not come yet: the run is not due.
        Assert.Null(await Queue().TakeNextAsync(Now.AddMinutes(1), CancellationToken.None));

        await using var retry = await Queue().TakeNextAsync(Now.AddMinutes(2), CancellationToken.None);
        Assert.NotNull(retry);
        Assert.Equal(1, retry!.Run.Attempts);
        await retry.SucceedAsync(Step(2), [Event("tick-1")], null, Now.AddMinutes(2), CancellationToken.None);

        // (run_id, node_id) is unique, so the second attempt rewrites the first step.
        var step = Assert.Single(await db.RunSteps.Where(s => s.RunId == run.Id).ToListAsync());
        Assert.Equal(2, step.Attempts);
        Assert.Equal("succeeded", step.Status);
    }

    [Fact]
    public async Task A_dead_lettered_run_is_kept_for_the_history_and_never_taken_again()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var run = await AddRunAsync(db, area, "queued", Now);

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);
        await claimed!.FailAsync(Step(1), new RetryDecision("no_access", null), "the user revoked the token", Now, CancellationToken.None);

        await db.Entry(run).ReloadAsync();
        Assert.Equal("dead_letter", run.Status);
        Assert.Equal(Now, run.FinishedAt);
        Assert.Equal("no_access", run.ErrorCode);
        Assert.Null(await Queue().TakeNextAsync(Now.AddDays(1), CancellationToken.None));
    }

    [Fact]
    public async Task An_area_that_has_never_polled_hands_the_trigger_no_cursor()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        await AddRunAsync(db, area, "queued", Now);

        await using var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None);

        // trigger_state defaults to '{}', which stands for "never polled", not for an empty cursor.
        Assert.Null(claimed!.Run.Cursor);
    }

    [Fact]
    public async Task The_cursor_a_poll_left_is_handed_to_the_next_poll_of_the_same_area()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db);
        var cursor = Json("""{"after":"2026-12-07T09:00:00Z"}""");

        await AddRunAsync(db, area, "queued", Now);
        await using (var claimed = await Queue().TakeNextAsync(Now, CancellationToken.None))
        {
            await claimed!.SucceedAsync(Step(1), [], cursor, Now, CancellationToken.None);
        }

        await AddRunAsync(db, area, "queued", Now.AddMinutes(5));
        await using var next = await Queue().TakeNextAsync(Now.AddMinutes(5), CancellationToken.None);

        Assert.True(JsonElement.DeepEquals(cursor, next!.Run.Cursor!.Value));
    }

    private RunQueue Queue() => new(NewDb());

    private AreaDb NewDb() =>
        new(new DbContextOptionsBuilder<AreaDb>().UseNpgsql(_postgres.GetConnectionString()).Options);

    private async Task<AreaDb> MigratedDbAsync()
    {
        var db = NewDb();
        await db.Database.MigrateAsync();
        return db;
    }

    private static PollStep Step(int attempt) => new("trigger", "timer.every_x_minutes", Json("""{"minutes":5}"""), attempt);

    private static PolledEvent Event(string key) => new(key, Json("""{"text":"hello"}"""));

    private static ReactionStep Reaction(string nodeId, DateTimeOffset startedAt, string? errorCode) =>
        new(nodeId, "discord.send_message", 1, null, null, errorCode is null ? null : new Failure(errorCode, "it failed", Permanent: true), startedAt);

    // What the trigger step says about each polled event: key, new, acted.
    private static async Task<List<(string Key, bool New, bool Acted)>> TriggerStepAsync(AreaDb db, Run run)
    {
        var step = await db.RunSteps.AsNoTracking().SingleAsync(s => s.RunId == run.Id && s.NodeId == "trigger");
        return step.Output!.Value.GetProperty("events").EnumerateArray()
            .Select(e => (e.GetProperty("key").GetString()!, e.GetProperty("new").GetBoolean(), e.GetProperty("acted").GetBoolean()))
            .ToList();
    }

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static async Task<AreaRow> AddAreaAsync(AreaDb db)
    {
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com" };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var area = new AreaRow
        {
            UserId = user.Id,
            Name = "Every five minutes",
            Definition = Definition,
            TriggerType = "timer.every_x_minutes",
            PollIntervalSeconds = 300,
            NextPollAt = Now,
        };
        db.Areas.Add(area);
        await db.SaveChangesAsync();
        await db.Entry(area).ReloadAsync();
        return area;
    }

    private static async Task<Run> AddRunAsync(AreaDb db, AreaRow area, string status, DateTimeOffset nextAttemptAt, string? eventKey = null)
    {
        var run = new Run
        {
            AreaId = area.Id,
            EventKey = eventKey ?? $"tick-{Guid.NewGuid():N}",
            DefinitionSnapshot = Definition,
            TriggerOutput = Json("{}"),
            Status = status,
            NextAttemptAt = nextAttemptAt,
            CreatedAt = Now,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync();
        return run;
    }
}

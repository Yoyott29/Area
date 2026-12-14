using System.Text.Json;
using Area.Engine;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.PostgreSql;

namespace Area.Api.Tests;

/// <summary>
/// The engine's promises only hold if the SQL keeps them, so these tests run the scheduler
/// against a real PostgreSQL: one tick queues one run, and a second replica on the same
/// database never queues that tick again. Integration, like DatabaseTests: they need Docker.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SchedulerDatabaseTests : IAsyncLifetime
{
    // Whole seconds: timestamptz keeps microseconds, so every value written comes back equal.
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 10, 0, 0, TimeSpan.Zero);

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17")
        .WithDatabase("area")
        .WithUsername("area")
        .WithPassword("area-test")
        .Build();

    public Task InitializeAsync() => _postgres.StartAsync();

    public async Task DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    public async Task One_pass_queues_exactly_one_run_and_moves_the_next_poll()
    {
        await using var db = await MigratedDbAsync();
        var area = await AddAreaAsync(db, nextPollAt: Now.AddMinutes(-1));
        var scheduler = Scheduler();

        var first = await scheduler.PassAsync(CancellationToken.None);
        var second = await scheduler.PassAsync(CancellationToken.None);

        Assert.Equal(new SchedulerPass(Due: 1, Enqueued: 1, Skipped: 0, Failed: 0), first);
        Assert.Equal(0, second.Due);

        var run = Assert.Single(await db.Runs.AsNoTracking().ToListAsync());
        Assert.Equal(area.Id, run.AreaId);
        Assert.Equal("queued", run.Status);
        Assert.Equal(Now, run.NextAttemptAt);
        Assert.Equal(PollRun.EventKey(Now.AddMinutes(-1)), run.EventKey);
        Assert.True(JsonElement.DeepEquals(area.Definition, run.DefinitionSnapshot));

        await db.Entry(area).ReloadAsync();
        Assert.Equal(Now.AddMinutes(4), area.NextPollAt);
    }

    [Fact]
    public async Task A_second_scheduler_that_read_the_same_tick_does_not_queue_it_again()
    {
        await using var db = await MigratedDbAsync();
        await AddAreaAsync(db, nextPollAt: Now.AddMinutes(-1));
        await using var replicaA = NewDb();
        await using var replicaB = NewDb();
        var a = new SchedulerStore(replicaA);
        var b = new SchedulerStore(replicaB);

        // Both replicas see the area as due before either claims it: the race the claim exists for.
        var seenByA = Assert.Single(await a.FindDueAsync(Now, 20, CancellationToken.None));
        var seenByB = Assert.Single(await b.FindDueAsync(Now, 20, CancellationToken.None));
        var next = PollSchedule.Next(seenByA.NextPollAt, TimeSpan.FromSeconds(seenByA.PollIntervalSeconds), Now);

        Assert.True(await a.TryClaimAsync(seenByA, next, Now, CancellationToken.None));
        Assert.False(await b.TryClaimAsync(seenByB, next, Now, CancellationToken.None));
        Assert.Equal(1, await db.Runs.CountAsync());
    }

    [Fact]
    public async Task Two_schedulers_running_at_the_same_time_queue_each_due_area_once()
    {
        await using var db = await MigratedDbAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 10; i++)
        {
            ids.Add((await AddAreaAsync(db, nextPollAt: Now.AddMinutes(-1 - i))).Id);
        }

        var passes = await Task.WhenAll(
            Scheduler().PassAsync(CancellationToken.None),
            Scheduler().PassAsync(CancellationToken.None));

        Assert.Equal(10, passes.Sum(p => p.Enqueued));
        Assert.Equal(0, passes.Sum(p => p.Failed));
        var queued = await db.Runs.Select(r => r.AreaId).ToListAsync();
        Assert.Equal(ids.Order(), queued.Order());
    }

    [Fact]
    public async Task A_disabled_area_is_never_queued_even_when_its_poll_time_has_passed()
    {
        await using var db = await MigratedDbAsync();
        await AddAreaAsync(db, nextPollAt: Now.AddMinutes(-10), enabled: false);

        var pass = await Scheduler().PassAsync(CancellationToken.None);

        Assert.Equal(0, pass.Due);
        Assert.Equal(0, await db.Runs.CountAsync());
    }

    // Each call builds its own container, so two schedulers hold two connections, as two replicas would.
    private HookScheduler Scheduler()
    {
        var services = new ServiceCollection()
            .AddDbContext<AreaDb>(options => options.UseNpgsql(_postgres.GetConnectionString()))
            .AddScoped<ISchedulerStore, SchedulerStore>()
            .BuildServiceProvider();

        return new HookScheduler(
            services.GetRequiredService<IServiceScopeFactory>(),
            new FixedClock(Now),
            Options.Create(new EngineOptions()),
            NullLogger<HookScheduler>.Instance);
    }

    private AreaDb NewDb() =>
        new(new DbContextOptionsBuilder<AreaDb>().UseNpgsql(_postgres.GetConnectionString()).Options);

    private async Task<AreaDb> MigratedDbAsync()
    {
        var db = NewDb();
        await db.Database.MigrateAsync();
        return db;
    }

    private static async Task<AreaRow> AddAreaAsync(AreaDb db, DateTimeOffset nextPollAt, bool enabled = true)
    {
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com" };
        db.Users.Add(user);
        await db.SaveChangesAsync();

        var area = new AreaRow
        {
            UserId = user.Id,
            Name = "Every five minutes",
            Enabled = enabled,
            Definition = JsonDocument.Parse(
                """{"schemaVersion":1,"trigger":{"id":"trigger","type":"timer.every_x_minutes","params":{"minutes":5}}}""")
                .RootElement.Clone(),
            TriggerType = "timer.every_x_minutes",
            PollIntervalSeconds = 300,
            NextPollAt = nextPollAt,
        };
        db.Areas.Add(area);
        await db.SaveChangesAsync();
        await db.Entry(area).ReloadAsync();
        return area;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}

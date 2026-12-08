using System.Text.Json;
using Area.Engine.Scheduling;
using Area.Infrastructure.Entities;

namespace Area.Engine.Tests;

/// <summary>
/// The areas table in memory. Due areas are found with the real <see cref="PollSchedule.IsDue"/>
/// expression, and a claim succeeds on the same condition as the SQL one: the row is still
/// enabled and still holds the poll time that was read.
/// </summary>
public sealed class FakeSchedulerStore : ISchedulerStore
{
    public List<AreaRow> Areas { get; } = [];

    public List<(Guid AreaId, DateTimeOffset DueAt, DateTimeOffset QueuedAt)> Runs { get; } = [];

    /// <summary>Runs just before a claim, to play another replica or a user editing the area.</summary>
    public Action<AreaRow>? BeforeClaim { get; set; }

    public AreaRow Add(DateTimeOffset nextPollAt, bool enabled = true, int pollIntervalSeconds = 300)
    {
        var area = new AreaRow
        {
            Id = Guid.NewGuid(),
            Enabled = enabled,
            NextPollAt = nextPollAt,
            PollIntervalSeconds = pollIntervalSeconds,
            TriggerType = "fake.tick",
            Definition = JsonDocument.Parse("{}").RootElement,
        };
        Areas.Add(area);
        return area;
    }

    public Task<IReadOnlyList<DueArea>> FindDueAsync(DateTimeOffset now, int limit, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<DueArea>>(Areas.AsQueryable()
            .Where(PollSchedule.IsDue(now))
            .OrderBy(a => a.NextPollAt)
            .Take(limit)
            .Select(a => new DueArea(a.Id, a.NextPollAt, a.PollIntervalSeconds))
            .ToList());

    public Task<bool> TryClaimAsync(DueArea area, DateTimeOffset nextPollAt, DateTimeOffset now, CancellationToken ct)
    {
        var row = Areas.Single(a => a.Id == area.Id);
        BeforeClaim?.Invoke(row);

        if (!row.Enabled || row.NextPollAt != area.NextPollAt)
        {
            return Task.FromResult(false);
        }

        row.NextPollAt = nextPollAt;
        Runs.Add((area.Id, area.NextPollAt, now));
        return Task.FromResult(true);
    }
}

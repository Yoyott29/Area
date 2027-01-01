using System.Globalization;
using Area.Engine.Scheduling;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.EntityFrameworkCore;

namespace Area.Engine.Runs;

/// <summary>What became of an incoming webhook.</summary>
/// <param name="Found">False when no automation has this id.</param>
/// <param name="RunId">The run that was queued; null when the automation is unknown or paused.</param>
public sealed record WebhookStart(bool Found, Guid? RunId);

public static class WebhookEntry
{
    /// <summary>
    /// Queues a run of the automation, which polls its trigger without waiting for the next tick. Unlike a
    /// manual run, it is refused while the automation is paused: its owner is not the one asking.
    /// </summary>
    public static async Task<WebhookStart> StartAsync(AreaDb db, Guid areaId, DateTimeOffset now, CancellationToken ct)
    {
        var area = await db.Areas
            .AsNoTracking()
            .Where(a => a.Id == areaId)
            .Select(a => new { a.Enabled, a.Definition })
            .SingleOrDefaultAsync(ct);
        if (area is not { Enabled: true })
        {
            return new WebhookStart(area is not null, null);
        }

        var run = new Run
        {
            AreaId = areaId,
            EventKey = PollRun.WebhookPrefix + now.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            DefinitionSnapshot = area.Definition,
            TriggerOutput = PollRun.NoOutput,
            Status = "queued",
            NextAttemptAt = now,
        };
        db.Runs.Add(run);
        await db.SaveChangesAsync(ct);
        return new WebhookStart(true, run.Id);
    }
}

using Microsoft.EntityFrameworkCore;

namespace Area.Infrastructure.Runs;

/// <summary>
/// Reads the runs of one user across all their automations. Every query starts from the automations
/// the user owns, so a run of someone else can neither be listed nor counted.
/// </summary>
public sealed class RunReadStore(AreaDb db)
{
    public async Task<RunPageRead> ListAsync(Guid? userId, RunFilter filter, RunCursor? after, int limit, CancellationToken ct)
    {
        var owned =
            from run in db.Runs.AsNoTracking()
            join area in db.Areas on run.AreaId equals area.Id
            where area.UserId == userId
            select new { run, area.Name };
        if (filter.AreaId is { } areaId)
        {
            owned = owned.Where(x => x.run.AreaId == areaId);
        }
        if (filter.Status is { } status)
        {
            owned = owned.Where(x => x.run.Status == status);
        }
        if (after is not null)
        {
            // (created_at, id) < (x, y), the order of the list: runs queued between two pages shift nothing,
            // and two runs created at the same instant are neither repeated nor skipped.
            owned = owned.Where(x => EF.Functions.LessThan(
                ValueTuple.Create(x.run.CreatedAt, x.run.Id),
                ValueTuple.Create(after.CreatedAt, after.Id)));
        }

        // One more than asked: its presence says there is a next page. The jsonb columns are not read.
        var rows = await owned
            .OrderByDescending(x => x.run.CreatedAt)
            .ThenByDescending(x => x.run.Id)
            .Take(limit + 1)
            .Select(x => new
            {
                x.run.Id,
                x.run.AreaId,
                x.Name,
                x.run.Status,
                x.run.Branch,
                x.run.EventKey,
                x.run.CreatedAt,
                x.run.NextAttemptAt,
                x.run.FinishedAt,
                x.run.ErrorCode,
            })
            .ToListAsync(ct);
        var page = rows.Take(limit).ToList();

        var runIds = page.Select(r => r.Id).ToList();
        var steps = (await db.RunSteps
                .AsNoTracking()
                .Where(s => runIds.Contains(s.RunId))
                .OrderBy(s => s.StartedAt)
                .Select(s => new RunStepRead(s.RunId, s.NodeId, s.NodeType, s.Status, s.Attempts, s.ErrorCode, s.ErrorMessage))
                .ToListAsync(ct))
            .ToLookup(s => s.RunId);

        return new RunPageRead(
            page.Select(r => new RunRead(
                    r.Id, r.AreaId, r.Name, r.Status, r.Branch, r.EventKey, r.CreatedAt, r.NextAttemptAt, r.FinishedAt,
                    r.ErrorCode, steps[r.Id].ToList()))
                .ToList(),
            rows.Count > limit ? new RunCursor(page[^1].CreatedAt, page[^1].Id) : null);
    }

    /// <summary>The user's runs per UTC day, from the oldest day to <paramref name="today"/>; a day without runs counts zero.</summary>
    public async Task<IReadOnlyList<RunDayRead>> CountByDayAsync(Guid? userId, DateOnly today, int days, CancellationToken ct)
    {
        var first = today.AddDays(1 - days);
        var start = new DateTimeOffset(first.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var end = start.AddDays(days);

        var counts = await (
                from run in db.Runs
                join area in db.Areas on run.AreaId equals area.Id
                where area.UserId == userId && run.CreatedAt >= start && run.CreatedAt < end
                group run by new { Day = DateOnly.FromDateTime(run.CreatedAt.UtcDateTime), run.Status } into g
                select new { g.Key.Day, g.Key.Status, Count = g.Count() })
            .ToListAsync(ct);
        var byDay = counts.ToLookup(c => c.Day);

        return Enumerable.Range(0, days)
            .Select(first.AddDays)
            .Select(day => new RunDayRead(
                day,
                byDay[day].Sum(c => c.Count),
                byDay[day].Where(c => c.Status == RunStatuses.Succeeded).Sum(c => c.Count),
                byDay[day].Where(c => c.Status is RunStatuses.Failed or RunStatuses.DeadLetter).Sum(c => c.Count)))
            .ToList();
    }
}

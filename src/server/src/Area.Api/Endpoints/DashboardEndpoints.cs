using System.Security.Claims;
using Area.Api.Auth;
using Area.Infrastructure;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Area.Api.Endpoints;

// One day of the runs chart (UTC date, "YYYY-MM-DD").
public sealed record DayStats(string Date, int Succeeded, int Failed);

// Answer of GET /stats.
public sealed record StatsResponse(
    int Areas,
    int EnabledAreas,
    int Connections,
    int Runs24h,
    int Succeeded24h,
    int Failed24h,
    DayStats[] RunsPerDay);

public static class DashboardEndpoints
{
    private const int Days = 14;

    public static IEndpointRouteBuilder MapDashboardEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/runs", AreaEndpoints.ListAllRuns)
            .RequireAuthorization()
            .WithName("ListRuns")
            .WithTags("Areas")
            .WithSummary("The executions of all the user's automations, newest first.")
            .Produces(StatusCodes.Status401Unauthorized);
        app.MapGet("/stats", Stats)
            .RequireAuthorization()
            .WithName("GetStats")
            .WithTags("Areas")
            .WithSummary("Counters and a 14-day runs chart for the dashboard.")
            .Produces(StatusCodes.Status401Unauthorized);
        return app;
    }

    private static async Task<Results<Ok<StatsResponse>, UnauthorizedHttpResult>> Stats(
        ClaimsPrincipal user, [FromServices] AreaDb db, [FromServices] TimeProvider clock, CancellationToken ct)
    {
        if (user.UserId() is not { } userId)
        {
            return TypedResults.Unauthorized();
        }
        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var since = new DateTimeOffset(today.AddDays(1 - Days).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var areas = await db.Areas.AsNoTracking().Where(a => a.UserId == userId).Select(a => a.Enabled).ToListAsync(ct);
        var connections = await db.UserServices.CountAsync(s => s.UserId == userId, ct);
        var runs = await db.Runs.AsNoTracking()
            .Where(r => r.CreatedAt >= since && db.Areas.Any(a => a.Id == r.AreaId && a.UserId == userId))
            .Select(r => new { r.CreatedAt, r.Status })
            .ToListAsync(ct);

        static bool Failed(string s) => s is "failed" or "dead_letter";
        var last24 = runs.Where(r => r.CreatedAt >= now.AddHours(-24)).ToList();
        var perDay = Enumerable.Range(0, Days)
            .Select(i => today.AddDays(i + 1 - Days))
            .Select(day =>
            {
                var of = runs.Where(r => DateOnly.FromDateTime(r.CreatedAt.UtcDateTime) == day).ToList();
                return new DayStats(day.ToString("yyyy-MM-dd"),
                    of.Count(r => r.Status == "succeeded"), of.Count(r => Failed(r.Status)));
            })
            .ToArray();

        return TypedResults.Ok(new StatsResponse(
            areas.Count,
            areas.Count(e => e),
            connections,
            last24.Count,
            last24.Count(r => r.Status == "succeeded"),
            last24.Count(r => Failed(r.Status)),
            perDay));
    }
}

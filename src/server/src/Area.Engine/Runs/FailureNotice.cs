using System.Text.Json;
using Area.Abstractions;
using Area.Core.Registry;
using Area.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Area.Engine.Runs;

/// <summary>Warns the owner of an automation that one of its runs ended in failure.</summary>
public interface IFailureNotice
{
    /// <summary>Called once a run is over, never between two attempts. Does nothing when the automation did not
    /// ask for the warning, when its owner has no mail connection, or when this run was already warned about.</summary>
    Task SendAsync(Guid runId, string? errorCode, CancellationToken ct);
}

/// <summary>
/// Sends the warning from the owner's own Gmail account to the address of their AREA account, with the same
/// reaction the workflows use.
/// </summary>
public sealed class FailureNotice(
    AreaDb db, INodeRegistry registry, IServiceScopeFactory scopes, TimeProvider clock, ILogger<FailureNotice> logger)
    : IFailureNotice
{
    public const string MailReaction = "gmail.send_email";

    public async Task SendAsync(Guid runId, string? errorCode, CancellationToken ct)
    {
        var failed = await (
                from run in db.Runs
                join area in db.Areas on run.AreaId equals area.Id
                join user in db.Users on area.UserId equals user.Id
                where run.Id == runId && area.NotifyOnFailure && run.FailureNotifiedAt == null
                select new { area.Name, area.UserId, user.Email, run.CreatedAt })
            .SingleOrDefaultAsync(ct);
        if (failed is null || registry.Find(MailReaction) is not IReactionNode mail)
        {
            return;
        }

        // Read here and handed over: left to itself the reaction falls back to the server's own mailbox
        // (GMAIL_ACCESS_TOKEN) for a user who connected none, and this mail must not leave from there.
        string token;
        try
        {
            token = await new StoredConnection(scopes, failed.UserId, mail.ServiceId).GetAccessTokenAsync(ct);
        }
        catch (PermanentNodeException exception) when (exception.Code == "not_connected")
        {
            logger.LogDebug("Run {RunId} failed and its owner has no mail connection, no warning sent.", runId);
            return;
        }

        // Compare-and-set before sending: a mail lost to a Gmail error is better than the same mail twice.
        var now = clock.GetUtcNow();
        var claimed = await db.Runs
            .Where(r => r.Id == runId && r.FailureNotifiedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(r => r.FailureNotifiedAt, now), ct);
        if (claimed == 0)
        {
            return;
        }

        var code = errorCode ?? "unknown";
        var parameters = JsonSerializer.SerializeToElement(new
        {
            to = failed.Email,
            subject = "AREA: an automation failed",
            body = $"""
                A run of your automation "{failed.Name}" failed.
                Started: {failed.CreatedAt:yyyy-MM-dd HH:mm} UTC
                Error: {code}
                Run: {runId}

                Une exécution de votre automatisation « {failed.Name} » a échoué.
                Début : {failed.CreatedAt:yyyy-MM-dd HH:mm} UTC
                Erreur : {code}
                Exécution : {runId}
                """,
        });
        await mail.ExecuteAsync(
            new ReactionContext(failed.UserId, $"{runId}:failure_notice", parameters, new OwnerConnection(token)), ct);
    }

    private sealed class OwnerConnection(string token) : IConnectionAccessor
    {
        public Task<string> GetAccessTokenAsync(CancellationToken ct) => Task.FromResult(token);
    }
}

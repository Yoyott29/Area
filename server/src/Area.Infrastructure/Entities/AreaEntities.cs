using System.Text.Json;

namespace Area.Infrastructure.Entities;

// AREAs (workflows) and the events already handled by them.

/// <summary>
/// One automation. The whole workflow graph lives in <see cref="Definition"/> as JSON
/// (ADR 02), but the fields the scheduler needs to find due AREAs are real columns:
/// reading them must not require parsing JSON.
/// </summary>
public sealed class AreaRow
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public string Name { get; set; } = "";

    public bool Enabled { get; set; } = true;

    /// <summary>The workflow: trigger, optional condition, reactions. Stored as jsonb.</summary>
    public JsonElement Definition { get; set; }

    /// <summary>+1 on every edit.</summary>
    public int DefinitionVersion { get; set; } = 1;

    /// <summary>Copied out of the definition, for example 'github.issue_opened'.</summary>
    public string TriggerType { get; set; } = "";

    public int PollIntervalSeconds { get; set; } = 300;

    /// <summary>When the scheduler must ask this trigger for new events.</summary>
    public DateTimeOffset NextPollAt { get; set; }

    /// <summary>Where the last poll stopped (last issue number, etag, ...). Stored as jsonb.</summary>
    public JsonElement TriggerState { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// An event an AREA has already handled. The primary key is the deduplication: the
/// same event key can never start a second run (the subject forbids it).
/// </summary>
public sealed class SeenEvent
{
    public Guid AreaId { get; set; }

    /// <summary>Stable key built by the hook, for example 'github:issue:area-team/area#42'.</summary>
    public string EventKey { get; set; } = "";

    public DateTimeOffset SeenAt { get; set; }
}

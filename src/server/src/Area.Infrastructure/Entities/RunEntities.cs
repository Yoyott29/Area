using System.Text.Json;

namespace Area.Infrastructure.Entities;

// Execution: what happened, and did it work. A run and its steps are written
// together, so the history a user sees always matches what the engine did.

/// <summary>One execution of an AREA, for one event.</summary>
public sealed class Run
{
    public Guid Id { get; set; }

    public Guid AreaId { get; set; }

    /// <summary>The event that started this run; kept so the history is readable.</summary>
    public string EventKey { get; set; } = "";

    /// <summary>The workflow as it was when the event arrived, not as it is now.</summary>
    public JsonElement DefinitionSnapshot { get; set; }

    /// <summary>Event data: title, author, labels, url. Stored as jsonb.</summary>
    public JsonElement TriggerOutput { get; set; }

    /// <summary>
    /// 'queued', 'running', 'waiting_retry', 'succeeded', 'failed' or 'dead_letter'. 'succeeded' means
    /// every step that ran succeeded; 'failed' means the poll worked but a reaction step failed, and
    /// error_code is that step's. 'dead_letter' is a poll that could not be completed.
    /// </summary>
    public string Status { get; set; } = "queued";

    /// <summary>Which side of the condition ran: 'then' or 'else'. Null without a condition.</summary>
    public string? Branch { get; set; }

    /// <summary>Set while the run waits for a retry; null when nothing is pending.</summary>
    public DateTimeOffset? NextAttemptAt { get; set; }

    public string? ErrorCode { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>When the failure mail of this run was handed to the mail service; null while none was. Set
    /// before the mail leaves, so neither a replay nor a second worker sends another.</summary>
    public DateTimeOffset? FailureNotifiedAt { get; set; }
}

/// <summary>One node (condition or reaction) inside a run.</summary>
public sealed class RunStep
{
    public Guid Id { get; set; }

    public Guid RunId { get; set; }

    /// <summary>The node's id inside the workflow definition, for example 'alert_discord'.</summary>
    public string NodeId { get; set; } = "";

    /// <summary>Node type, for example 'discord.send_message'.</summary>
    public string NodeType { get; set; } = "";

    /// <summary>'running', 'succeeded', 'failed' or 'unknown'. 'unknown' means the effect
    /// may or may not have happened, so the engine must not blindly repeat it.</summary>
    public string Status { get; set; } = "running";

    public int Attempts { get; set; }

    /// <summary>'&lt;run id&gt;:&lt;node id&gt;', sent to the reaction so a retry cannot double its effect.</summary>
    public string IdempotencyKey { get; set; } = "";

    /// <summary>Parameters after {{ ... }} substitution. Null until the step starts.</summary>
    public JsonElement? Input { get; set; }

    /// <summary>Values published for the following steps.</summary>
    public JsonElement? Output { get; set; }

    public string? ErrorCode { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }
}

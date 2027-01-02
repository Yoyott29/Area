namespace Area.Infrastructure.Runs;

/// <summary>The values of runs.status, as the check constraint runs_status_check lists them.</summary>
public static class RunStatuses
{
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
    public const string DeadLetter = "dead_letter";

    public static readonly string[] All = ["queued", "running", "waiting_retry", Succeeded, Failed, DeadLetter];
}

/// <summary>Where a page of runs stopped: the last run it holds. The next page starts right after it.</summary>
public sealed record RunCursor(DateTimeOffset CreatedAt, Guid Id);

/// <summary>What a list of runs is reduced to. A null field filters nothing.</summary>
public sealed record RunFilter(Guid? AreaId = null, string? Status = null);

/// <summary>A run with the name of its automation and its steps, without the workflow and the payloads.</summary>
public sealed record RunRead(
    Guid Id,
    Guid AreaId,
    string AreaName,
    string Status,
    string? Branch,
    string EventKey,
    DateTimeOffset CreatedAt,
    DateTimeOffset? NextAttemptAt,
    DateTimeOffset? FinishedAt,
    string? ErrorCode,
    IReadOnlyList<RunStepRead> Steps);

public sealed record RunStepRead(
    Guid RunId,
    string NodeId,
    string NodeType,
    string Status,
    int Attempts,
    string? ErrorCode,
    string? ErrorMessage);

/// <summary>One page of runs, newest first. Next is null on the last page.</summary>
public sealed record RunPageRead(IReadOnlyList<RunRead> Runs, RunCursor? Next);

/// <summary>The runs created on one UTC day. Total also counts the runs that have not ended.</summary>
public sealed record RunDayRead(DateOnly Date, int Total, int Succeeded, int Failed);

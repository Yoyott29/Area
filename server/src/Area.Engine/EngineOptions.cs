namespace Area.Engine;

/// <summary>
/// Engine settings, read from the "Engine" configuration section (Engine__BatchSize in an
/// environment variable). The defaults are the values the architecture page states.
/// </summary>
public sealed class EngineOptions
{
    public const string Section = "Engine";

    /// <summary>How long the hook scheduler waits between two passes over the due areas.</summary>
    public int SchedulerTickSeconds { get; set; } = 5;

    /// <summary>How many due areas one scheduler pass claims at most.</summary>
    public int BatchSize { get; set; } = 20;

    internal bool IsValid() => SchedulerTickSeconds > 0 && BatchSize > 0;
}

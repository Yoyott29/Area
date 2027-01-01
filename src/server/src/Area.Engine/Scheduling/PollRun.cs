using System.Globalization;
using System.Text.Json;

namespace Area.Engine.Scheduling;

/// <summary>How the runs the scheduler queues are written.</summary>
public static class PollRun
{
    /// <summary>A queued run does not know its events yet: the tick it polls for is what started it.</summary>
    public static string EventKey(DateTimeOffset dueAt) =>
        "poll:" + dueAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    /// <summary>Starts the event key of a run the user asked for.</summary>
    public const string ManualPrefix = "manual:";

    /// <summary>Starts the event key of a run an incoming webhook asked for.</summary>
    public const string WebhookPrefix = "webhook:";

    /// <summary>Whether someone outside the scheduler asked for this run and was given its id.</summary>
    public static bool WasRequested(string eventKey) =>
        eventKey.StartsWith(ManualPrefix, StringComparison.Ordinal) || eventKey.StartsWith(WebhookPrefix, StringComparison.Ordinal);

    /// <summary>trigger_output is NOT NULL, and the events only exist once the worker has polled.</summary>
    public static JsonElement NoOutput { get; } = JsonDocument.Parse("{}").RootElement.Clone();
}

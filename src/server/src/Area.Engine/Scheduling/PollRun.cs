using System.Globalization;
using System.Text.Json;

namespace Area.Engine.Scheduling;

/// <summary>How the runs the scheduler queues are written.</summary>
public static class PollRun
{
    /// <summary>A queued run does not know its events yet: the tick it polls for is what started it.</summary>
    public static string EventKey(DateTimeOffset dueAt) =>
        "poll:" + dueAt.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    /// <summary>trigger_output is NOT NULL, and the events only exist once the worker has polled.</summary>
    public static JsonElement NoOutput { get; } = JsonDocument.Parse("{}").RootElement.Clone();
}

using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>
/// The connection triggers get while no token store is wired to the engine. A trigger that needs
/// an account fails permanently with a code the history can show, instead of being retried for
/// nothing. Triggers without authentication, such as the timer, never call it.
/// </summary>
public sealed class NoConnection : IConnectionAccessor
{
    public static NoConnection Instance { get; } = new();

    public Task<string> GetAccessTokenAsync(CancellationToken ct) =>
        Task.FromException<string>(new PermanentNodeException("not_connected", "No connected account is available to this trigger."));
}

using Area.Abstractions;

namespace Area.Engine.Runs;

/// <summary>What went wrong with a poll, in the terms the retry decision needs.</summary>
public sealed record Failure(string Code, string Message, bool Permanent, TimeSpan? RetryAfter = null)
{
    public static Failure Timeout(TimeSpan limit) =>
        new("timeout", $"The trigger did not answer within {limit.TotalSeconds:0} s.", Permanent: false);
}

/// <summary>When to try the run again; no time means the run goes to the dead letters.</summary>
public sealed record RetryDecision(string ErrorCode, DateTimeOffset? RetryAt)
{
    public bool DeadLetter => RetryAt is null;
}

public static class RetryPolicy
{
    public static Failure Classify(Exception exception) => exception switch
    {
        PermanentNodeException permanent => new(permanent.Code, permanent.Message, Permanent: true),
        TransientNodeException transient => new("transient_error", transient.Message, Permanent: false, transient.RetryAfter),

        // A connector that let an HttpRequestException or a bug through: retrying is bounded, and
        // a network error is the likelier cause.
        _ => new("unexpected_error", exception.Message, Permanent: false),
    };

    /// <param name="attempt">The attempt that just failed, 1 for the first one.</param>
    /// <param name="jitter">A draw between -1 and 1, scaled by <see cref="RetryOptions.Jitter"/>.</param>
    public static RetryDecision Decide(Failure failure, int attempt, DateTimeOffset now, RetryOptions options, double jitter)
    {
        if (failure.Permanent || attempt >= options.MaxAttempts)
        {
            return new RetryDecision(failure.Code, RetryAt: null);
        }

        var seconds = options.BaseDelaySeconds * Math.Pow(options.Factor, attempt - 1) * (1 + options.Jitter * jitter);
        var delay = TimeSpan.FromSeconds(seconds);

        // A service that names its own Retry-After knows better than our backoff; it still counts as an attempt.
        if (failure.RetryAfter > delay)
        {
            delay = failure.RetryAfter.Value;
        }

        return new RetryDecision(failure.Code, now + delay);
    }
}

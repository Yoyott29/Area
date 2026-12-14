namespace Area.Abstractions;

/// <summary>Retrying will not help (bad parameters, 4xx, revoked access): the step fails at once.</summary>
public class PermanentNodeException(string code, string message) : Exception(message)
{
    public string Code => code;
}

/// <summary>Worth retrying (timeout, 5xx, rate limit).</summary>
public class TransientNodeException(string message, TimeSpan? retryAfter = null) : Exception(message)
{
    public TimeSpan? RetryAfter => retryAfter;
}

namespace Area.Infrastructure;

/// <summary>
/// A stored token blob that will not open: its key version no longer names the key that wrote it, the blob
/// was edited, or it came from another instance. Reading it again cannot help, so the connection layer turns
/// it into a reconnection request instead of an unknown server fault. It stays an InvalidOperationException,
/// so the callers that only report a bad read keep working.
/// </summary>
public sealed class TokenUnreadableException(string message, Exception? inner = null) : InvalidOperationException(message, inner);

using System.Diagnostics.CodeAnalysis;

namespace Area.DemoIdp;

/// <summary>
/// A bounded in-memory map whose entries expire. At capacity the expired entries go first, then the
/// one closest to expiry, so an abandoned flow can never grow the process without limit.
/// </summary>
internal sealed class ExpiringMap<T>(TimeProvider clock, int capacity)
{
    private readonly Dictionary<string, (T Value, DateTimeOffset ExpiresAt)> _items = new(StringComparer.Ordinal);
    private readonly object _gate = new();

    public void Add(string key, T value, TimeSpan lifetime)
    {
        var now = clock.GetUtcNow();
        lock (_gate)
        {
            if (_items.Count >= capacity)
            {
                foreach (var expired in _items.Where(i => i.Value.ExpiresAt <= now).Select(i => i.Key).ToList())
                {
                    _items.Remove(expired);
                }
            }
            if (_items.Count >= capacity)
            {
                _items.Remove(_items.MinBy(i => i.Value.ExpiresAt).Key);
            }
            _items[key] = (value, now + lifetime);
        }
    }

    /// <summary>Removes the entry and returns it when it was there and has not expired: it can be taken once.</summary>
    public bool TryTake(string key, [MaybeNullWhen(false)] out T value)
    {
        lock (_gate)
        {
            if (_items.Remove(key, out var entry) && entry.ExpiresAt > clock.GetUtcNow())
            {
                value = entry.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    /// <summary>Reads an unexpired entry and leaves it in place.</summary>
    public bool TryGet(string key, [MaybeNullWhen(false)] out T value)
    {
        lock (_gate)
        {
            if (_items.TryGetValue(key, out var entry) && entry.ExpiresAt > clock.GetUtcNow())
            {
                value = entry.Value;
                return true;
            }
        }
        value = default;
        return false;
    }
}

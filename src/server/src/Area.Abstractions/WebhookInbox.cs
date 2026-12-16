using System.Collections.Concurrent;
using System.Text.Json;

namespace Area.Abstractions;

/// <summary>
/// Payloads received on POST /hooks/{areaId}, waiting for the area's webhook.* trigger to poll them.
/// In memory: a payload not yet polled is lost on restart, which an incoming webhook tolerates.
/// </summary>
public interface IWebhookInbox
{
    void Push(Guid areaId, JsonElement payload);

    /// <summary>Removes and returns what is waiting for the area, oldest first.</summary>
    IReadOnlyList<WebhookPayload> Drain(Guid areaId);

    /// <summary>The last payload received for the area, kept after drain (for manual test runs).</summary>
    WebhookPayload? Last(Guid areaId);
}

public sealed record WebhookPayload(string Id, JsonElement Body, DateTimeOffset ReceivedAt);

public sealed class InMemoryWebhookInbox(TimeProvider clock) : IWebhookInbox
{
    private const int MaxPerArea = 100;
    private readonly ConcurrentDictionary<Guid, ConcurrentQueue<WebhookPayload>> _queues = new();
    private readonly ConcurrentDictionary<Guid, WebhookPayload> _last = new();

    public void Push(Guid areaId, JsonElement payload)
    {
        var item = new WebhookPayload(Guid.NewGuid().ToString("N"), payload.Clone(), clock.GetUtcNow());
        var queue = _queues.GetOrAdd(areaId, _ => new ConcurrentQueue<WebhookPayload>());
        queue.Enqueue(item);
        while (queue.Count > MaxPerArea && queue.TryDequeue(out _))
        {
        }
        _last[areaId] = item;
    }

    public IReadOnlyList<WebhookPayload> Drain(Guid areaId)
    {
        var drained = new List<WebhookPayload>();
        if (_queues.TryGetValue(areaId, out var queue))
        {
            while (queue.TryDequeue(out var item))
            {
                drained.Add(item);
            }
        }
        return drained;
    }

    public WebhookPayload? Last(Guid areaId) => _last.GetValueOrDefault(areaId);
}

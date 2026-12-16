using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Data;

public sealed record LaunchSoonParams(
    [property: Range(1, 168, ErrorMessage = ValidationMessages.Range), DefaultValue(24), Description("Fenêtre en heures : se déclenche pour un lancement prévu dans ce délai")] int Hours = 24);

public sealed record LaunchOutput(
    [property: Description("Nom du lancement (lanceur | mission)")] string Name,
    [property: Description("Heure prévue du lancement, NET (ISO 8601, UTC)")] string Net,
    [property: Description("Statut du lancement, par exemple Go ou TBC")] string Status,
    [property: Description("Heures restantes avant le lancement")] double HoursUntil);

public sealed class LaunchSoonTrigger(IHttpClientFactory http, TimeProvider clock) : Trigger<LaunchSoonParams, LaunchOutput>
{
    public override string Type => "space_launches.launch_soon";
    public override string Description => "Se déclenche quand un lancement spatial est prévu dans les prochaines heures.";
    // The free Space Devs API allows 15 requests per hour.
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(30);

    protected override async Task<PollResult> PollAsync(LaunchSoonParams p, TriggerContext ctx, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var json = await Api.GetAsync(http,
            $"https://ll.thespacedevs.com/2.3.0/launches/upcoming/?limit=5&mode=list&ordering=net&net__gte={Api.Iso(now)}", "The Space Devs", ct);
        var launches = (json.TryGetProperty("results", out var r) && r.ValueKind == JsonValueKind.Array ? r.EnumerateArray() : Enumerable.Empty<JsonElement>())
            .Select(l => (Id: l.Str("id"), Out: Map(l, now)))
            .Where(x => x.Out is not null).Select(x => (x.Id, Out: x.Out!)).ToList();
        if (ctx.Manual)
        {
            var first = launches.FirstOrDefault();
            return new PollResult(first.Out is null ? [] : [Event("manual:" + now.ToUnixTimeSeconds(), first.Out)], null);
        }
        var soon = launches.Where(l => l.Out.HoursUntil <= p.Hours).Select(l => Event("launch:" + l.Id, l.Out)).ToList();
        return new PollResult(soon, null);
    }

    static LaunchOutput? Map(JsonElement l, DateTimeOffset now) =>
        DateTimeOffset.TryParse(l.Str("net"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var net)
            ? new LaunchOutput(l.Str("name"), Api.Iso(net), l.TryGetProperty("status", out var s) ? s.Str("abbrev") : "", Math.Round((net - now).TotalHours, 1))
            : null;
}

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record EventStartingParams(
    [property: Range(1, 1440, ErrorMessage = ValidationMessages.Range), DefaultValue(15),
        Description("Prévenir ce nombre de minutes avant le début de l'événement")] int MinutesBefore = 15,
    [property: DefaultValue("primary"), Display(Prompt = "primary"),
        Description("Identifiant de l'agenda (primary pour l'agenda principal)")] string CalendarId = "primary");

public sealed record NewEventParams(
    [property: DefaultValue("primary"), Display(Prompt = "primary"),
        Description("Identifiant de l'agenda (primary pour l'agenda principal)")] string CalendarId = "primary");

public sealed record CalendarEventOutput(
    [property: Description("Identifiant de l'événement")] string Id,
    [property: Description("Titre de l'événement")] string Title,
    [property: Description("Début de l'événement (date ISO 8601)")] string Start,
    [property: Description("Fin de l'événement (date ISO 8601)")] string End,
    [property: Description("Lieu de l'événement")] string Location,
    [property: Description("Description de l'événement")] string Description,
    [property: Description("Adresse web de l'événement dans Google Agenda")] string Url);

internal static class CalendarApi
{
    public static string Events(string calendarId) =>
        $"https://www.googleapis.com/calendar/v3/calendars/{Prod.Q(string.IsNullOrWhiteSpace(calendarId) ? "primary" : calendarId.Trim())}/events";

    public static string When(JsonElement t) => t.Str("dateTime") is { Length: > 0 } d ? d : t.Str("date");

    public static CalendarEventOutput ToOutput(JsonElement e) => new(
        e.Str("id"), e.Str("summary") is { Length: > 0 } s ? s : "(sans titre)", When(e.Prop("start")), When(e.Prop("end")),
        e.Str("location"), e.Str("description"), e.Str("htmlLink"));
}

public sealed class EventStartingSoonTrigger(IHttpClientFactory f) : ProdTrigger<EventStartingParams, CalendarEventOutput>(f)
{
    public override string Type => "google_calendar.event_starting_soon";
    public override string Description => "Se déclenche quelques minutes avant le début d'un événement de Google Agenda.";
    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(EventStartingParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var now = DateTimeOffset.UtcNow;
        var limit = now.AddMinutes(p.MinutesBefore);
        var url = $"{CalendarApi.Events(p.CalendarId)}?singleEvents=true&orderBy=startTime&maxResults=10&timeMin={Prod.Q(Prod.Iso(now))}"
            + (ctx.Manual ? "" : $"&timeMax={Prod.Q(Prod.Iso(limit))}");
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, ConnectorHttp.Bearer(token), "Google Calendar");
        var events = new List<TriggerEvent>();
        foreach (var e in Prod.Items(json.Prop("items")))
        {
            var start = CalendarApi.When(e.Prop("start"));
            // Skip events already started (timeMin matches on the end) and, outside a manual run, those too far away.
            if (!DateTimeOffset.TryParse(start, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at)
                || at <= now || (!ctx.Manual && at > limit))
            {
                continue;
            }
            events.Add(Ev($"evt:{e.Str("id")}:{start}", CalendarApi.ToOutput(e)));
            if (ctx.Manual)
            {
                break;
            }
        }
        return new PollResult(events, null);
    }
}

public sealed class NewCalendarEventTrigger(IHttpClientFactory f) : ProdTrigger<NewEventParams, CalendarEventOutput>(f)
{
    public override string Type => "google_calendar.new_event";
    public override string Description => "Se déclenche quand un événement est créé dans Google Agenda.";

    protected override async Task<PollResult> PollAsync(NewEventParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        // Events come ordered by last update, oldest first: read the recently updated ones and sort by creation.
        var url = $"{CalendarApi.Events(p.CalendarId)}?orderBy=updated&maxResults=250&updatedMin={Prod.Q(Prod.Iso(DateTimeOffset.UtcNow.AddDays(-7)))}";
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, ConnectorHttp.Bearer(token), "Google Calendar");
        var items = Prod.Items(json.Prop("items")).Where(e => e.Str("status") != "cancelled")
            .OrderByDescending(e => e.Str("created"), StringComparer.Ordinal).Take(10);
        return NewItems(ctx, items.Select(e => Ev("event:" + e.Str("id"), CalendarApi.ToOutput(e))));
    }
}

public sealed record CreateEventParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1024, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de l'événement")] string Title,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Display(Prompt = "2026-12-24T18:00:00+01:00 ou in 30 minutes"),
        Description("Début : date ISO 8601, ou une durée relative comme « in 30 minutes », « in 2 hours »")] string Start,
    [property: Range(1, 10080, ErrorMessage = ValidationMessages.Range), DefaultValue(30),
        Description("Durée en minutes")] int DurationMinutes = 30,
    [property: DataType(DataType.MultilineText), Description("Description de l'événement")] string? Description = null,
    [property: DefaultValue("primary"), Description("Identifiant de l'agenda (primary pour l'agenda principal)")] string CalendarId = "primary");

public sealed class CreateCalendarEventReaction(IHttpClientFactory f) : ProdReaction<CreateEventParams, CalendarEventOutput>(f)
{
    public override string Type => "google_calendar.create_event";
    public override string Description => "Crée un événement dans Google Agenda.";

    protected override async Task<CalendarEventOutput> ExecuteAsync(CreateEventParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var start = Prod.ParseWhen(p.Start, DateTimeOffset.UtcNow, "start");
        var body = new
        {
            summary = p.Title,
            description = p.Description ?? "",
            start = new { dateTime = start.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) },
            end = new { dateTime = start.AddMinutes(p.DurationMinutes).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture) },
        };
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, CalendarApi.Events(p.CalendarId), body, ct, ConnectorHttp.Bearer(token), "Google Calendar");
        return CalendarApi.ToOutput(json);
    }
}

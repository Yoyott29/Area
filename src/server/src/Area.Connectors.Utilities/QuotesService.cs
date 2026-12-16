using System.ComponentModel;
using System.Text.Json;
using Area.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.Utilities;

internal static class QuotesService
{
    public static IServiceCollection AddQuotesService(this IServiceCollection services)
    {
        services.AddService(new ServiceInfo("quotes", "Citations", AuthKind.None)
        {
            Category = ServiceCategories.Media,
            Color = "#8B5CF6",
            Icon = null,
            Description = "Citations célèbres (en anglais), à la demande ou une fois par jour.",
        });
        services.AddNode<GetQuoteReaction>();
        return services.AddNode<QuoteOfTheDayTrigger>();
    }

    public static async Task<QuoteOutput> FetchAsync(HttpClient http, string path, CancellationToken ct)
    {
        var json = await ConnectorHttp.GetJsonAsync(http, "https://zenquotes.io/api/" + path, ct, service: "ZenQuotes");
        var first = json.ValueKind == JsonValueKind.Array && json.GetArrayLength() > 0 ? json[0] : default;
        var quote = first.ValueKind == JsonValueKind.Object ? first.Str("q") : "";
        if (quote == "")
        {
            throw new TransientNodeException("ZenQuotes returned no quote.");
        }
        return new QuoteOutput(quote, first.Str("a"));
    }
}

public sealed record QuoteOutput(
    [property: Description("Texte de la citation")] string Quote,
    [property: Description("Auteur de la citation")] string Author);

public sealed class GetQuoteReaction(IHttpClientFactory httpClients) : Reaction<NoParams, QuoteOutput>
{
    public override string Type => "quotes.get_quote";

    public override string Description => "Récupère une citation au hasard.";

    protected override Task<QuoteOutput> ExecuteAsync(NoParams p, ReactionContext ctx, CancellationToken ct) =>
        QuotesService.FetchAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), "random", ct);
}

public sealed class QuoteOfTheDayTrigger(IHttpClientFactory httpClients, TimeProvider clock) : Trigger<NoParams, QuoteOutput>
{
    public override string Type => "quotes.quote_of_the_day";

    public override string Description => "Se déclenche une fois par jour avec la citation du jour.";

    protected override async Task<PollResult> PollAsync(NoParams p, TriggerContext ctx, CancellationToken ct)
    {
        var today = Helpers.Today(clock);
        var done = ctx.Cursor is { ValueKind: JsonValueKind.Object } c && c.Str("date") == today;
        if (done && !ctx.Manual)
        {
            return new PollResult([], ctx.Cursor);
        }
        var quote = await QuotesService.FetchAsync(httpClients.CreateClient(UtilitiesConnectors.HttpClientName), "today", ct);
        var key = ctx.Manual ? "manual:" + clock.GetUtcNow().UtcTicks : "quote:" + today;
        return new PollResult([Event(key, quote)], done ? ctx.Cursor : Helpers.Cursor(new { date = today }));
    }
}

using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateCardParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant de la liste Trello qui reçoit la carte")] string ListId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(16384, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de la carte")] string Name,
    [property: DataType(DataType.MultilineText), StringLength(16384, ErrorMessage = ValidationMessages.MaxLength),
        Description("Description de la carte, au format markdown")] string? Desc = null);

public sealed record NewCardParams(
    [property: Description("Identifiant du tableau à surveiller (ou laissez vide et indiquez une liste)")] string? BoardId = null,
    [property: Description("Identifiant de la liste à surveiller (prioritaire sur le tableau)")] string? ListId = null);

public sealed record CardOutput(
    [property: Description("Identifiant de la carte")] string Id,
    [property: Description("Titre de la carte")] string Name,
    [property: Description("Description de la carte")] string Desc,
    [property: Description("Adresse web de la carte")] string Url);

internal static class TrelloApi
{
    public static async Task<string> AuthAsync(IConnectionAccessor c, CancellationToken ct) =>
        $"key={Prod.Q(await Credentials.ReadAsync(c, "api_key", ct))}&token={Prod.Q(await Credentials.ReadAsync(c, "token", ct))}";

    public static CardOutput ToOutput(JsonElement c) => new(c.Str("id"), c.Str("name"), c.Str("desc"), c.Str("shortUrl") is { Length: > 0 } u ? u : c.Str("url"));
}

public sealed class CreateCardReaction(IHttpClientFactory f) : ProdReaction<CreateCardParams, CardOutput>(f)
{
    public override string Type => "trello.create_card";
    public override string Description => "Crée une carte dans une liste Trello.";

    protected override async Task<CardOutput> ExecuteAsync(CreateCardParams p, ReactionContext ctx, CancellationToken ct)
    {
        var url = "https://api.trello.com/1/cards?" + await TrelloApi.AuthAsync(ctx.Connection, ct);
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, url,
            new { idList = p.ListId.Trim(), name = p.Name, desc = p.Desc ?? "" }, ct, service: "Trello");
        return TrelloApi.ToOutput(json);
    }
}

public sealed class NewCardTrigger(IHttpClientFactory f) : ProdTrigger<NewCardParams, CardOutput>(f)
{
    public override string Type => "trello.new_card";
    public override string Description => "Se déclenche quand une carte est créée dans une liste ou un tableau Trello.";

    protected override async Task<PollResult> PollAsync(NewCardParams p, TriggerContext ctx, CancellationToken ct)
    {
        var path = !string.IsNullOrWhiteSpace(p.ListId) ? $"lists/{Prod.Q(p.ListId.Trim())}/cards"
            : !string.IsNullOrWhiteSpace(p.BoardId) ? $"boards/{Prod.Q(p.BoardId.Trim())}/cards"
            : throw new PermanentNodeException("invalid_params", "Provide a board_id or a list_id.");
        var json = await ConnectorHttp.GetJsonAsync(Http,
            $"https://api.trello.com/1/{path}?fields=name,desc,url,shortUrl&{await TrelloApi.AuthAsync(ctx.Connection, ct)}", ct, service: "Trello");
        // A card id starts with its creation time (8 hex digits, Unix seconds): newest first.
        var newest = Prod.Items(json).OrderByDescending(c => long.TryParse(c.Str("id").AsSpan(0, Math.Min(8, c.Str("id").Length)), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var t) ? t : 0);
        return NewItems(ctx, newest.Take(10).Select(c => Ev("card:" + c.Str("id"), TrelloApi.ToOutput(c))));
    }
}

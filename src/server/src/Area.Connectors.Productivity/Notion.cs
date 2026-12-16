using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreatePageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant de la base de données Notion (partagée avec votre intégration)")] string DatabaseId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(2000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de la page")] string Title,
    [property: DataType(DataType.MultilineText), Description("Contenu de la page (un paragraphe par ligne)")] string? Content = null);

public sealed record NewPageParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant de la base de données Notion (partagée avec votre intégration)")] string DatabaseId);

public sealed record PageOutput(
    [property: Description("Identifiant de la page")] string Id,
    [property: Description("Titre de la page")] string Title,
    [property: Description("Adresse web de la page")] string Url,
    [property: Description("Date de création, au format ISO 8601")] string CreatedAt);

internal static class NotionApi
{
    public static async Task<Action<HttpRequestMessage>> AuthAsync(IConnectionAccessor c, CancellationToken ct)
    {
        var token = await Credentials.ReadAsync(c, "token", ct);
        return r =>
        {
            ConnectorHttp.Bearer(token)(r);
            r.Headers.Add("Notion-Version", "2022-06-28");
        };
    }

    public static string TitleOf(JsonElement page)
    {
        foreach (var prop in page.Prop("properties").ValueKind == JsonValueKind.Object ? page.GetProperty("properties").EnumerateObject() : [])
        {
            if (prop.Value.Str("type") == "title")
            {
                return string.Concat(Prod.Items(prop.Value.Prop("title")).Select(t => t.Str("plain_text")));
            }
        }
        return "";
    }

    public static PageOutput ToOutput(JsonElement p) => new(p.Str("id"), TitleOf(p), p.Str("url"), p.Str("created_time"));
}

public sealed class CreatePageReaction(IHttpClientFactory f) : ProdReaction<CreatePageParams, PageOutput>(f)
{
    public override string Type => "notion.create_page";
    public override string Description => "Crée une page dans une base de données Notion.";

    protected override async Task<PageOutput> ExecuteAsync(CreatePageParams p, ReactionContext ctx, CancellationToken ct)
    {
        var auth = await NotionApi.AuthAsync(ctx.Connection, ct);
        var id = Prod.Q(p.DatabaseId.Trim());
        // The title column has a user-chosen name: read it from the database schema.
        var db = await ConnectorHttp.GetJsonAsync(Http, $"https://api.notion.com/v1/databases/{id}", ct, auth, "Notion");
        var titleProp = db.Prop("properties").ValueKind == JsonValueKind.Object
            ? db.GetProperty("properties").EnumerateObject().FirstOrDefault(x => x.Value.Str("type") == "title").Name
            : null;
        if (string.IsNullOrEmpty(titleProp))
        {
            throw new PermanentNodeException("invalid_params", "The Notion database has no title column.");
        }
        var children = (p.Content ?? "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Take(100)
            .Select(line => new
            {
                @object = "block",
                type = "paragraph",
                paragraph = new { rich_text = new[] { new { type = "text", text = new { content = line.Length > 2000 ? line[..2000] : line } } } },
            }).ToList();
        var body = new
        {
            parent = new { database_id = p.DatabaseId.Trim() },
            properties = new Dictionary<string, object> { [titleProp] = new { title = new[] { new { text = new { content = p.Title } } } } },
            children,
        };
        return NotionApi.ToOutput(await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, "https://api.notion.com/v1/pages", body, ct, auth, "Notion"));
    }
}

public sealed class NewPageInDatabaseTrigger(IHttpClientFactory f) : ProdTrigger<NewPageParams, PageOutput>(f)
{
    public override string Type => "notion.new_page_in_database";
    public override string Description => "Se déclenche quand une page est ajoutée à une base de données Notion.";

    protected override async Task<PollResult> PollAsync(NewPageParams p, TriggerContext ctx, CancellationToken ct)
    {
        var auth = await NotionApi.AuthAsync(ctx.Connection, ct);
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, $"https://api.notion.com/v1/databases/{Prod.Q(p.DatabaseId.Trim())}/query",
            new { page_size = 10, sorts = new[] { new { timestamp = "created_time", direction = "descending" } } }, ct, auth, "Notion");
        return NewItems(ctx, Prod.Items(json.Prop("results")).Select(x => Ev("page:" + x.Str("id"), NotionApi.ToOutput(x))));
    }
}

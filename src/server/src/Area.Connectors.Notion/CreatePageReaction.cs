using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.Notion;

public sealed record CreatePageParams(
    // No default values on purpose: a missing key binds to null all the same, and the catalogue keeps the
    // order a form shows (parent, title, body). Exactly one of database_id and page_id must be set; the
    // parameter attributes cannot look at a sibling, so ExecuteAsync checks it.
    [property: RegularExpression(NotionIds.Pattern, ErrorMessage = NotionIds.DatabaseMessage),
        Description("Identifiant de la base de données Notion où créer la page (à la place de page_id)")] string? DatabaseId,
    [property: RegularExpression(NotionIds.Pattern, ErrorMessage = NotionIds.PageMessage),
        Description("Identifiant de la page Notion sous laquelle créer la page (à la place de database_id)")] string? PageId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(500, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Titre de la nouvelle page")] string Title,
    [property: MinLength(1, ErrorMessage = ValidationMessages.Empty),
        Description("Texte de la page, en texte brut : un paragraphe par ligne (facultatif)")] string? Body);

public sealed record CreatePageOutput(
    [property: Description("Identifiant Notion de la page créée")] string PageId,
    [property: Description("Adresse de la page créée dans Notion")] string PageUrl);

public sealed class CreatePageReaction(IHttpClientFactory httpFactory) : Reaction<CreatePageParams, CreatePageOutput>
{
    private readonly NotionHttp notion = new(httpFactory);

    public override string Type => "notion.create_page";

    public override string Description => "Crée une page dans une base de données Notion, ou sous une page existante.";

    protected override async Task<CreatePageOutput> ExecuteAsync(CreatePageParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        // An empty string passes the pattern and means "not set".
        var inDatabase = !string.IsNullOrEmpty(parameters.DatabaseId);
        var underPage = !string.IsNullOrEmpty(parameters.PageId);
        if (inDatabase == underPage)
        {
            throw new PermanentNodeException(
                ValidationCodes.InvalidParams,
                "Indiquez exactement un des champs database_id et page_id : le parent de la nouvelle page.");
        }

        var token = await NotionHttp.ResolveTokenAsync(ctx.Connection, ct);

        var parentKind = inDatabase ? "database_id" : "page_id";
        var parentId = inDatabase ? parameters.DatabaseId! : parameters.PageId!;
        var body = new Dictionary<string, object>
        {
            ["parent"] = new Dictionary<string, string> { [parentKind] = parentId },
            ["properties"] = new
            {
                title = new { title = new[] { Text(parameters.Title) } },
            },
        };
        // A blank line makes no block: Notion has no use for an empty paragraph here.
        var paragraphs = (parameters.Body ?? "").Split('\n')
            .Select(line => line.TrimEnd('\r'))
            .Where(line => !string.IsNullOrWhiteSpace(line))
            .Select(line => new { type = "paragraph", paragraph = new { rich_text = new[] { Text(line) } } })
            .ToList();
        if (paragraphs.Count > 0)
        {
            body["children"] = paragraphs;
        }

        // Notion's create call takes no idempotency key, so a timeout after Notion accepted the page can
        // create it twice on retry. The engine's retry is still the better default than dropping it.
        var page = await notion.CreatePageAsync(body, (inDatabase ? "database " : "page ") + parentId, token, ct);
        return new CreatePageOutput(page.Id!, page.Url ?? "");
    }

    private static object Text(string content) => new { type = "text", text = new { content } };
}

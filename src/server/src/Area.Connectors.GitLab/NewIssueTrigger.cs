using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitLab;

public sealed record NewIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitLabProjects.Pattern, ErrorMessage = GitLabProjects.Message),
        Description("Projet à surveiller : son identifiant numérique ou son chemin complet, par exemple groupe/projet")] string Project,
    [property: Range(1, 100, ErrorMessage = ValidationMessages.Range),
        Description("Nombre d'issues récentes lues par requête à chaque vérification (100 au plus, limite de GitLab)")] int MaxIssues = 20);

public sealed record NewIssueOutput(
    [property: Description("Projet surveillé, tel qu'il a été saisi : réutilisable dans le paramètre project de la réaction")] string Project,
    [property: Description("Numéro de l'issue dans le projet (iid)")] long IssueIid,
    [property: Description("Titre de l'issue")] string Title,
    [property: Description("Adresse web de l'issue")] string Url,
    [property: Description("Nom d'utilisateur de la personne qui a ouvert l'issue")] string Author,
    [property: Description("Date de création de l'issue, en UTC, au format ISO 8601")] string CreatedAt);

/// <summary>
/// Fires once for each issue opened in a project. The first poll only records where the project stands: an
/// issue somebody opened before the workflow existed is not news, so nothing fires for it. Confidential issues
/// never fire: the event, and so the run history, would carry a private title and address.
/// </summary>
public sealed class NewIssueTrigger(IHttpClientFactory httpFactory, GitLabOptions options) : Trigger<NewIssueParams, NewIssueOutput>
{
    private readonly GitLabHttp gitlab = new(httpFactory, options);

    public override string Type => "gitlab.new_issue";

    public override string Description => "Se déclenche quand une issue est ouverte dans un projet GitLab.";

    public override TimeSpan DefaultPollInterval => TimeSpan.FromMinutes(1);

    protected override async Task<PollResult> PollAsync(NewIssueParams parameters, TriggerContext ctx, CancellationToken ct)
    {
        var token = await GitLabHttp.ResolveTokenAsync(ctx.Connection, ct);
        var cursor = ReadCursor(ctx.Cursor);

        var issues = await gitlab.ListOpenIssuesAsync(parameters.Project, parameters.MaxIssues, cursor, token, ct);

        // The cursor is the highest issue id seen, confidential issues included. Ids come from a database
        // sequence and never change, so an issue opened after the last poll has an id above everything seen
        // before: it cannot be emitted twice, and an edit, a comment or a label (which only move updated_at)
        // never brings an old issue back. Nothing above the cursor can be missed either: the list is read
        // newest first, and paging follows X-Next-Page until a page reaches an id at or below the cursor, so a
        // burst larger than one page is read whole (up to GitLabHttp.MaxPages pages). What stays outside
        // are an issue closed or deleted before the poll, which state=opened no longer lists, and one
        // imported with a creation date older than the ids already seen, which sorts below the cursor.
        if (cursor is null)
        {
            // First poll: store where the project stands and fire for nothing. The issues already open were
            // opened before this workflow asked to be told about them, so answering now would reply to a
            // request nobody made. An empty project stores 0, and every issue opened from then on fires once.
            return new PollResult([], WriteCursor(issues.Count > 0 ? issues.Max(i => i.Id) : 0));
        }

        var fresh = issues.Where(i => i.Id > cursor).DistinctBy(i => i.Id).OrderBy(i => i.Id).ToList();
        if (fresh.Count == 0)
        {
            return new PollResult([], WriteCursor(cursor.Value));
        }

        // A confidential issue moves the cursor on like any other and fires nothing. A missing flag counts as
        // confidential: when in doubt, nothing private leaves the project.
        var events = fresh.Where(i => i.Confidential == false).Select(i => ToEvent(i, parameters)).ToList();
        return new PollResult(events, WriteCursor(fresh[^1].Id));
    }

    private static TriggerEvent ToEvent(GitLabIssue issue, NewIssueParams parameters) =>
        Event(issue.Id.ToString(CultureInfo.InvariantCulture), new NewIssueOutput(
            parameters.Project,
            issue.Iid,
            issue.Title ?? "",
            issue.WebUrl ?? "",
            issue.Author?.Username ?? "",
            issue.CreatedAt ?? ""));

    /// <summary>Null on the first poll, and also for a cursor this version cannot read, which then starts over.</summary>
    private static long? ReadCursor(JsonElement? cursor) =>
        cursor is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var id) && id >= 0 ? id : null;

    private static JsonElement WriteCursor(long id) => JsonSerializer.SerializeToElement(id);
}

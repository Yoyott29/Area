using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using Area.Abstractions;

namespace Area.Connectors.GitLab;

public sealed record CommentOnIssueParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        RegularExpression(GitLabProjects.Pattern, ErrorMessage = GitLabProjects.Message),
        Description("Projet de l'issue : son identifiant numérique ou son chemin complet, par exemple groupe/projet")] string Project,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Range(1, int.MaxValue, ErrorMessage = "Le champ {0} doit être le numéro d'une issue dans son projet (iid) : un nombre entier à partir de 1."),
        Description("Numéro de l'issue à commenter dans son projet (iid)")] int IssueIid,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(1000000, MinimumLength = 1, ErrorMessage = ValidationMessages.Length),
        Description("Texte du commentaire, au format markdown de GitLab")] string Body);

public sealed record CommentOnIssueOutput(
    [property: Description("Identifiant du commentaire créé")] long NoteId);

/// <summary>Posts a note on an issue of a project. Needs a connection granted the api scope.</summary>
public sealed class CommentOnIssueReaction(IHttpClientFactory httpFactory, GitLabOptions options)
    : Reaction<CommentOnIssueParams, CommentOnIssueOutput>
{
    private readonly GitLabHttp gitlab = new(httpFactory, options);

    public override string Type => "gitlab.comment_on_issue";

    public override string Description => "Publie un commentaire sur une issue d'un projet GitLab.";

    protected override async Task<CommentOnIssueOutput> ExecuteAsync(
        CommentOnIssueParams parameters, ReactionContext ctx, CancellationToken ct)
    {
        var token = await GitLabHttp.ResolveTokenAsync(ctx.Connection, ct);

        // GitLab's note call takes no idempotency key, so a timeout after GitLab accepted the note can post it
        // twice on retry. The engine's retry is still the better default than dropping it.
        var note = await gitlab.PostNoteAsync(parameters.Project, parameters.IssueIid, parameters.Body, token, ct);
        return new CommentOnIssueOutput(note.Id);
    }
}

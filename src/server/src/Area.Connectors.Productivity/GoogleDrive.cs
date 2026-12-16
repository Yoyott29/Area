using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record NewFileParams(
    [property: Description("Identifiant du dossier à surveiller (tous les fichiers accessibles si vide)")] string? FolderId = null);

public sealed record DriveFileOutput(
    [property: Description("Identifiant du fichier")] string Id,
    [property: Description("Nom du fichier")] string Name,
    [property: Description("Type MIME du fichier")] string MimeType,
    [property: Description("Adresse web du fichier")] string Url,
    [property: Description("Date de création, au format ISO 8601")] string CreatedAt);

public sealed record CreateTextFileParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        StringLength(255, MinimumLength = 1, ErrorMessage = ValidationMessages.Length), Display(Prompt = "notes.txt"),
        Description("Nom du fichier")] string Name,
    [property: DataType(DataType.MultilineText), Description("Contenu du fichier texte")] string? Content = null,
    [property: Description("Identifiant du dossier de destination (la racine de Drive si vide)")] string? FolderId = null);

internal static class DriveApi
{
    public const string Fields = "id,name,mimeType,webViewLink,createdTime";

    public static DriveFileOutput ToOutput(JsonElement f) => new(f.Str("id"), f.Str("name"), f.Str("mimeType"), f.Str("webViewLink"), f.Str("createdTime"));
}

public sealed class NewFileTrigger(IHttpClientFactory f) : ProdTrigger<NewFileParams, DriveFileOutput>(f)
{
    public override string Type => "google_drive.new_file";
    public override string Description => "Se déclenche quand un fichier est ajouté dans Google Drive (ou dans un dossier). Seuls les fichiers créés par AREA sont visibles avec l'autorisation actuelle.";

    protected override async Task<PollResult> PollAsync(NewFileParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var query = "trashed=false" + (string.IsNullOrWhiteSpace(p.FolderId) ? "" : $" and '{p.FolderId.Trim().Replace("'", "")}' in parents");
        var url = $"https://www.googleapis.com/drive/v3/files?q={Prod.Q(query)}&orderBy=createdTime%20desc&pageSize=10&fields={Prod.Q($"files({DriveApi.Fields})")}";
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, ConnectorHttp.Bearer(token), "Google Drive");
        return NewItems(ctx, Prod.Items(json.Prop("files")).Select(x => Ev("file:" + x.Str("id"), DriveApi.ToOutput(x))));
    }
}

public sealed class CreateTextFileReaction(IHttpClientFactory f) : ProdReaction<CreateTextFileParams, DriveFileOutput>(f)
{
    public override string Type => "google_drive.create_text_file";
    public override string Description => "Crée un fichier texte dans Google Drive.";

    protected override async Task<DriveFileOutput> ExecuteAsync(CreateTextFileParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var metadata = new Dictionary<string, object> { ["name"] = p.Name, ["mimeType"] = "text/plain" };
        if (!string.IsNullOrWhiteSpace(p.FolderId))
        {
            metadata["parents"] = new[] { p.FolderId.Trim() };
        }
        using var content = new MultipartContent("related");
        content.Add(JsonContent.Create(metadata));
        content.Add(new StringContent(p.Content ?? "", System.Text.Encoding.UTF8, "text/plain"));
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart&fields={DriveApi.Fields}") { Content = content };
        ConnectorHttp.Bearer(token)(request);
        return DriveApi.ToOutput(await ConnectorHttp.SendJsonAsync(Http, request, ct, "Google Drive"));
    }
}

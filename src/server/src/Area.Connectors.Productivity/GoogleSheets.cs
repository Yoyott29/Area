using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record AppendRowParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant du classeur (la longue chaîne dans l'adresse du Google Sheet)")] string SpreadsheetId,
    [property: Required(ErrorMessage = ValidationMessages.Required), DefaultValue("Sheet1"), Display(Prompt = "Feuille 1"),
        Description("Nom de la feuille (onglet)")] string SheetName,
    [property: Required(ErrorMessage = ValidationMessages.Required), Display(Prompt = "Alice, 42, oui"),
        Description("Valeurs de la ligne, séparées par des virgules, ou un tableau JSON")] string Values);

public sealed record AppendRowOutput(
    [property: Description("Plage mise à jour, par exemple Sheet1!A5:C5")] string UpdatedRange,
    [property: Description("Nombre de lignes ajoutées")] int UpdatedRows);

public sealed record NewRowParams(
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Identifiant du classeur (la longue chaîne dans l'adresse du Google Sheet)")] string SpreadsheetId,
    [property: Required(ErrorMessage = ValidationMessages.Required), DefaultValue("Sheet1"),
        Description("Nom de la feuille (onglet)")] string SheetName,
    [property: DefaultValue(true), Description("La première ligne contient les titres des colonnes (elle est ignorée)")] bool HasHeader = true);

public sealed record NewRowOutput(
    [property: Description("Numéro de la ligne dans la feuille")] int Row,
    [property: Description("Toutes les valeurs de la ligne, séparées par des virgules")] string Values,
    [property: Description("Valeur de la colonne A")] string ColumnA,
    [property: Description("Valeur de la colonne B")] string ColumnB,
    [property: Description("Valeur de la colonne C")] string ColumnC,
    [property: Description("Valeur de la colonne D")] string ColumnD);

internal static class SheetsApi
{
    public static string Range(string spreadsheetId, string sheet) =>
        $"https://sheets.googleapis.com/v4/spreadsheets/{Prod.Q(spreadsheetId.Trim())}/values/{Prod.Q("'" + sheet.Trim().Replace("'", "''") + "'")}";
}

public sealed class AppendRowReaction(IHttpClientFactory f) : ProdReaction<AppendRowParams, AppendRowOutput>(f)
{
    public override string Type => "google_sheets.append_row";
    public override string Description => "Ajoute une ligne à la fin d'une feuille Google Sheets.";

    protected override async Task<AppendRowOutput> ExecuteAsync(AppendRowParams p, ReactionContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var url = SheetsApi.Range(p.SpreadsheetId, p.SheetName) + ":append?valueInputOption=USER_ENTERED&insertDataOption=INSERT_ROWS";
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, url, new { values = new[] { Prod.Values(p.Values) } },
            ct, ConnectorHttp.Bearer(token), "Google Sheets");
        var updates = json.Prop("updates");
        return new AppendRowOutput(updates.Str("updatedRange"), (int)updates.Num("updatedRows"));
    }
}

public sealed class NewRowTrigger(IHttpClientFactory f) : ProdTrigger<NewRowParams, NewRowOutput>(f)
{
    public override string Type => "google_sheets.new_row";
    public override string Description => "Se déclenche quand une ligne est ajoutée à une feuille Google Sheets.";

    protected override async Task<PollResult> PollAsync(NewRowParams p, TriggerContext ctx, CancellationToken ct)
    {
        var token = await Prod.GoogleTokenAsync(ctx.Connection, ct);
        var json = await ConnectorHttp.GetJsonAsync(Http, SheetsApi.Range(p.SpreadsheetId, p.SheetName) + "?majorDimension=ROWS",
            ct, ConnectorHttp.Bearer(token), "Google Sheets");
        var rows = Prod.Items(json.Prop("values")).Select((r, i) => (Row: i + 1, Cells: Prod.Items(r).Select(c => c.ValueKind == JsonValueKind.String ? c.GetString()! : c.GetRawText()).ToList()))
            .Where(r => r.Cells.Any(c => c != "") && !(p.HasHeader && r.Row == 1));
        var newest = rows.OrderByDescending(r => r.Row).Take(10).Select(r =>
        {
            string Col(int i) => i < r.Cells.Count ? r.Cells[i] : "";
            return Ev("row:" + r.Row, new NewRowOutput(r.Row, string.Join(", ", r.Cells), Col(0), Col(1), Col(2), Col(3)));
        });
        return NewItems(ctx, newest);
    }
}

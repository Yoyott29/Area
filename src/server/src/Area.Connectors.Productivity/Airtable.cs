using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Productivity;

public sealed record CreateRecordParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Display(Prompt = "appXXXXXXXXXXXXXX"),
        Description("Identifiant de la base Airtable (commence par app)")] string BaseId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Nom ou identifiant de la table")] string Table,
    [property: Required(ErrorMessage = ValidationMessages.Required), DataType(DataType.MultilineText), Display(Prompt = "{\"Nom\": \"Alice\", \"Age\": 42}"),
        Description("Champs de l'enregistrement, sous forme d'objet JSON")] string Fields);

public sealed record NewRecordParams(
    [property: Required(ErrorMessage = ValidationMessages.Required), Display(Prompt = "appXXXXXXXXXXXXXX"),
        Description("Identifiant de la base Airtable (commence par app)")] string BaseId,
    [property: Required(ErrorMessage = ValidationMessages.Required),
        Description("Nom ou identifiant de la table")] string Table);

public sealed record RecordOutput(
    [property: Description("Identifiant de l'enregistrement")] string Id,
    [property: Description("Date de création, au format ISO 8601")] string CreatedTime,
    [property: Description("Champs de l'enregistrement, au format JSON")] string Fields);

internal static class AirtableApi
{
    public static string Table(string baseId, string table) =>
        $"https://api.airtable.com/v0/{Prod.Q(baseId.Trim())}/{Prod.Q(table.Trim())}";

    public static async Task<Action<HttpRequestMessage>> AuthAsync(IConnectionAccessor c, CancellationToken ct) =>
        ConnectorHttp.Bearer(await Credentials.ReadAsync(c, "token", ct));

    public static RecordOutput ToOutput(JsonElement r) => new(r.Str("id"), r.Str("createdTime"), r.Prop("fields").ValueKind == JsonValueKind.Object ? r.GetProperty("fields").GetRawText() : "{}");
}

public sealed class CreateRecordReaction(IHttpClientFactory f) : ProdReaction<CreateRecordParams, RecordOutput>(f)
{
    public override string Type => "airtable.create_record";
    public override string Description => "Crée un enregistrement dans une table Airtable.";

    protected override async Task<RecordOutput> ExecuteAsync(CreateRecordParams p, ReactionContext ctx, CancellationToken ct)
    {
        JsonElement fields;
        try
        {
            fields = JsonDocument.Parse(p.Fields).RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new PermanentNodeException("invalid_params", "fields: expected a JSON object.");
        }
        if (fields.ValueKind != JsonValueKind.Object)
        {
            throw new PermanentNodeException("invalid_params", "fields: expected a JSON object.");
        }
        var json = await ConnectorHttp.SendJsonAsync(Http, HttpMethod.Post, AirtableApi.Table(p.BaseId, p.Table),
            new { fields, typecast = true }, ct, await AirtableApi.AuthAsync(ctx.Connection, ct), "Airtable");
        return AirtableApi.ToOutput(json);
    }
}

public sealed class NewRecordTrigger(IHttpClientFactory f) : ProdTrigger<NewRecordParams, RecordOutput>(f)
{
    public override string Type => "airtable.new_record";
    public override string Description => "Se déclenche quand un enregistrement est créé dans une table Airtable.";

    protected override async Task<PollResult> PollAsync(NewRecordParams p, TriggerContext ctx, CancellationToken ct)
    {
        // Records have no sort on their creation time: keep the last 7 days (formula) and sort here.
        var url = AirtableApi.Table(p.BaseId, p.Table) + "?pageSize=100"
            + (ctx.Manual ? "" : "&filterByFormula=" + Prod.Q("IS_AFTER(CREATED_TIME(), DATEADD(NOW(), -7, 'days'))"));
        var json = await ConnectorHttp.GetJsonAsync(Http, url, ct, await AirtableApi.AuthAsync(ctx.Connection, ct), "Airtable");
        var newest = Prod.Items(json.Prop("records")).OrderByDescending(r => r.Str("createdTime"), StringComparer.Ordinal).Take(10);
        return NewItems(ctx, newest.Select(r => Ev("record:" + r.Str("id"), AirtableApi.ToOutput(r))));
    }
}

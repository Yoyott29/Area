using System.Text.Json;
using System.Text.Json.Nodes;

namespace Area.Engine.Tests;

/// <summary>
/// The demo workflows of explorations/area-format, copied next to the tests at build time. A test
/// that needs a variant edits a copy rather than writing new JSON by hand.
/// </summary>
public static class Fixtures
{
    public const string Mvp = "mvp-bug-triage.json";
    public const string Final = "final-bug-triage-4-reactions.json";
    public const string Schema = "workflow.schema.json";

    public static JsonElement Load(string name) => Load(name, _ => { });

    /// <summary>The fixture after <paramref name="edit"/> has changed its JSON tree.</summary>
    public static JsonElement Load(string name, Action<JsonObject> edit)
    {
        var tree = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", name)))!.AsObject();
        edit(tree);
        return JsonSerializer.SerializeToElement(tree);
    }

    public static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    public static JsonNode Node(string text) => JsonNode.Parse(text)!;
}

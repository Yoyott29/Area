using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

// src/server/openapi/area.json is the contract the web and mobile clients are written against. These
// tests fail when the code produces another document, so a route change cannot reach a client
// without the file changing in the same pull request.
public class OpenApiContractTests(WebApplicationFactory<Program> factory) : IClassFixture<WebApplicationFactory<Program>>
{
    private const string Contract = "src/server/openapi/area.json";

    // Set to 1 to rewrite the committed file from the running app instead of comparing with it.
    private const string UpdateVariable = "AREA_UPDATE_OPENAPI";

    private const string Regenerate =
        UpdateVariable + "=1 dotnet test src/server/tests/Area.Api.Tests --filter FullyQualifiedName~OpenApiContractTests";

    // One serializer for both sides: indented, "\n" only, and no < escapes so a diff stays readable.
    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    [Fact]
    public async Task The_committed_openapi_file_is_not_empty_and_still_declares_openapi_and_paths()
    {
        await GeneratedAsync();
        var path = CommittedPath();
        if (!File.Exists(path)) Assert.Fail(Missing());

        var text = await File.ReadAllTextAsync(path);
        Assert.False(string.IsNullOrWhiteSpace(text), $"{Contract} is empty. Regenerate it with: {Regenerate}");
        var committed = JsonNode.Parse(text)!.AsObject();
        Assert.True(committed["openapi"] is JsonValue, $"{Contract} has no \"openapi\" version. Regenerate it with: {Regenerate}");
        Assert.True(committed["paths"] is JsonObject { Count: > 0 }, $"{Contract} has no \"paths\". Regenerate it with: {Regenerate}");
    }

    [Fact]
    public async Task The_openapi_document_the_app_serves_is_the_committed_one()
    {
        var generated = await GeneratedAsync();
        var path = CommittedPath();
        if (!File.Exists(path)) Assert.Fail(Missing());

        var text = (await File.ReadAllTextAsync(path)).Replace("\r\n", "\n");
        var difference = FirstDifference(JsonNode.Parse(text), JsonNode.Parse(generated), "");
        if (difference is not null)
        {
            Assert.Fail($"The OpenAPI document served by the app no longer matches {Contract}.\n"
                + $"First difference at {difference}\n"
                + $"If the change is intended (or a floating OpenApi package moved), regenerate the file and commit it: {Regenerate}");
        }

        Assert.True(text == generated,
            $"{Contract} holds the same document but not in the canonical format (key order, indentation or trailing newline). "
            + $"Regenerate it with: {Regenerate}");
    }

    [Theory]
    [InlineData("AreaSummary")]
    [InlineData("AreaResponse")]
    public async Task The_committed_contract_gives_an_automation_a_nullable_last_run_status_and_date(string schema)
    {
        var path = CommittedPath();
        if (!File.Exists(path)) Assert.Fail(Missing());
        var properties = JsonNode.Parse(await File.ReadAllTextAsync(path))!["components"]!["schemas"]![schema]!["properties"]!.AsObject();

        // The names are camelCase, and a client has to be told that null is a possible value.
        Assert.Equal(["null", "string"], properties["lastRunStatus"]!["type"]!.AsArray().Select(t => (string?)t).Order(StringComparer.Ordinal));
        Assert.Equal(["null", "string"], properties["lastRunAt"]!["type"]!.AsArray().Select(t => (string?)t).Order(StringComparer.Ordinal));
        Assert.Equal("date-time", (string?)properties["lastRunAt"]!["format"]);
    }

    // The document as the app serves it, in the canonical text form the file is committed in.
    private async Task<string> GeneratedAsync()
    {
        var served = JsonNode.Parse(await factory.CreateClient().GetStringAsync("/openapi.json"))!.AsObject();

        // The generator copies the request host into "servers", so it is the test server's address
        // and would change with the port of a real run. The contract is about routes, not hosts.
        served.Remove("servers");

        var text = Sorted(served)!.ToJsonString(Format) + "\n";
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var path = CommittedPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, text);
        }

        return text;
    }

    // Object keys in ordinal order, so the file does not depend on the order routes are registered in.
    // Arrays keep their order: parameters and tags mean something by position.
    private static JsonNode? Sorted(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => KeyValuePair.Create(pair.Key, Sorted(pair.Value)))),
        JsonArray a => new JsonArray(a.Select(Sorted).ToArray()),
        _ => node?.DeepClone(),
    };

    // A JSON pointer (RFC 6901) to the first place the two documents differ, with what each side holds there.
    private static string? FirstDifference(JsonNode? committed, JsonNode? generated, string pointer)
    {
        switch (committed, generated)
        {
            case (JsonObject c, JsonObject g):
                foreach (var key in c.Select(pair => pair.Key).Union(g.Select(pair => pair.Key)).Order(StringComparer.Ordinal))
                {
                    var at = $"{pointer}/{key.Replace("~", "~0").Replace("/", "~1")}";
                    var inCommitted = c.TryGetPropertyValue(key, out var cv);
                    var inGenerated = g.TryGetPropertyValue(key, out var gv);
                    if (!inGenerated) return $"{at}: only the committed file has it";
                    if (!inCommitted) return $"{at}: only the generated document has it";
                    if (FirstDifference(cv, gv, at) is { } deeper) return deeper;
                }

                return null;
            case (JsonArray c, JsonArray g):
                for (var i = 0; i < Math.Max(c.Count, g.Count); i++)
                {
                    if (i >= g.Count) return $"{pointer}/{i}: only the committed file has it";
                    if (i >= c.Count) return $"{pointer}/{i}: only the generated document has it";
                    if (FirstDifference(c[i], g[i], $"{pointer}/{i}") is { } deeper) return deeper;
                }

                return null;
            default:
                var (was, now) = (Show(committed), Show(generated));
                return was == now ? null : $"{(pointer == "" ? "(root)" : pointer)}: committed {was}, generated {now}";
        }
    }

    private static string Show(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static string Missing() =>
        $"{Contract} does not exist: the OpenAPI contract has never been committed. Generate it with: {Regenerate}";

    // src/server/openapi/area.json, found from the test binaries so it works from any working directory.
    private static string CommittedPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Area.sln")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("Area.sln not found above the test binaries"),
            "openapi", "area.json");
    }
}

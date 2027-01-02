using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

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

    // The rules below read the document the app serves, not the file, so removing a line of the code that
    // writes it fails here by name and not only as "the file differs".

    // The operations behind RequireAuthorization(), and the ones anyone can call.
    private static readonly string[] BearerOperations =
    [
        "CreateArea", "DeleteArea", "DeleteMe", "DisconnectService", "GetArea", "GetAreaRun", "GetMe",
        "GetStats", "ListAreaDeadLetters", "ListAreaRuns", "ListAreas", "ListConnections", "ListRuns",
        "ReplayAreaRun", "StartConnection", "StoreServiceKey", "TriggerAreaRun", "UpdateArea",
    ];

    private static readonly string[] PublicOperations =
    [
        "CompleteConnection", "CompleteLogin", "ConfirmEmail", "GetAbout", "GetHealth", "ListLoginProviders",
        "Login", "LoginToken", "ReceiveHook", "Register", "ResendConfirmation", "StartLogin",
    ];

    private static readonly string[] ListOperations =
        ["ListAreaDeadLetters", "ListAreaRuns", "ListAreas", "ListConnections", "ListLoginProviders", "ListRuns"];

    [Fact]
    public async Task Every_operation_has_a_description()
    {
        var operations = Operations(await ServedAsync());

        AssertNone("operations without a description (add .WithDescription)",
            operations.Where(o => IsBlank(o.Value["description"])).Select(o => o.Key));
    }

    [Fact]
    public async Task Every_schema_has_a_description()
    {
        var schemas = (await ServedAsync())["components"]!["schemas"]!.AsObject();

        Assert.NotEmpty(schemas);
        AssertNone("schemas without a description (add a <summary> to the record)",
            schemas.Where(s => IsBlank(s.Value!["description"])).Select(s => s.Key));
    }

    [Fact]
    public async Task Every_operation_declares_its_security_and_only_the_protected_ones_ask_for_a_bearer_token()
    {
        var operations = Operations(await ServedAsync());

        AssertNone("operations without a \"security\" key (add .WithoutBearer or .RequireAuthorization)",
            operations.Where(o => o.Value["security"] is not JsonArray).Select(o => o.Key));
        Assert.Equal(BearerOperations, Ids(operations.Where(o => NeedsBearer(o.Value))));
        Assert.Equal(PublicOperations, Ids(operations.Where(o => o.Value["security"]!.AsArray().Count == 0)));
    }

    // Read from the endpoints themselves: the list above could be edited along with a wrong document.
    [Fact]
    public async Task The_document_asks_for_a_bearer_token_exactly_where_the_endpoint_requires_a_user()
    {
        var operations = Operations(await ServedAsync());
        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .Where(e => e.Metadata.GetMetadata<IEndpointNameMetadata>() is not null)
            .ToDictionary(e => e.Metadata.GetMetadata<IEndpointNameMetadata>()!.EndpointName);

        AssertNone("documented operations with no endpoint of that name", operations.Keys.Except(endpoints.Keys));
        AssertNone("operations whose documented security is not what the endpoint requires",
            operations.Where(o => NeedsBearer(o.Value) != RequiresUser(endpoints[o.Key])).Select(o => o.Key));
    }

    [Fact]
    public async Task Every_operation_documents_a_4xx_answer()
    {
        var operations = Operations(await ServedAsync());

        AssertNone("operations without a 4xx response",
            operations.Where(o => !o.Value["responses"]!.AsObject().Any(r => r.Key.StartsWith('4'))).Select(o => o.Key));
    }

    // These paths always answer a GET, so the routing itself refuses another method. A path that serves
    // nothing else owes the 405 as its only 4xx; /auth/confirm answers a 400 of its own, the text of a link
    // that is unknown, already used or expired.
    [Theory]
    [InlineData("/about.json", "405")]
    [InlineData("/auth/confirm", "400,405")]
    [InlineData("/auth/oidc/providers", "405")]
    [InlineData("/health", "405")]
    public async Task A_path_that_only_serves_get_answers_405_as_documented(string path, string documentedFourXx)
    {
        var answer = await factory.CreateClient().PostAsync(path, content: null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, answer.StatusCode);
        Assert.Equal(["GET"], answer.Content.Headers.Allow);
        Assert.Empty(await answer.Content.ReadAsByteArrayAsync());

        var responses = (await ServedAsync())["paths"]![path]!["get"]!["responses"]!.AsObject();
        Assert.Equal(documentedFourXx.Split(','), responses.Select(r => r.Key).Where(status => status.StartsWith('4')));
        Assert.Equal(["Allow"], responses["405"]!["headers"]!.AsObject().Select(h => h.Key));
        Assert.Null(responses["405"]!["content"]);
    }

    [Fact]
    public async Task Every_request_body_has_an_example()
    {
        var bodies = Operations(await ServedAsync()).Where(o => o.Value["requestBody"] is not null).ToList();

        Assert.NotEmpty(bodies);
        AssertNone("operations whose request body has no example (add it to OpenApiExamples)",
            bodies.Where(o => !HasExample(o.Value["requestBody"])).Select(o => o.Key));
    }

    [Fact]
    public async Task Every_list_operation_has_an_example_of_its_200()
    {
        var operations = Operations(await ServedAsync());

        // A new list route has to join the list, so it cannot be forgotten here.
        Assert.Equal(ListOperations, Ids(operations.Where(o => o.Key.StartsWith("List", StringComparison.Ordinal))));
        AssertNone("list operations whose 200 has no example (add it to OpenApiExamples)",
            ListOperations.Where(id => !HasExample(operations[id]["responses"]!["200"])));
    }

    // The examples no route test posts or reads back: nothing may be lost or renamed by the real type.
    [Theory]
    [InlineData(OpenApiExamples.LoginTokenBody, typeof(LoginTokenRequest))]
    [InlineData(OpenApiExamples.LoginProvidersAnswer, typeof(LoginProvidersResponse))]
    [InlineData(OpenApiExamples.ConnectionListAnswer, typeof(ConnectionStatusResponse[]))]
    public void A_sign_in_or_connection_example_is_what_its_type_writes(string example, Type type)
    {
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var written = JsonSerializer.Serialize(JsonSerializer.Deserialize(example, type, web), type, web);

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(example), JsonNode.Parse(written)),
            $"The example does not round-trip through {type.Name}.\nExample: {example}\nWritten: {written}");
    }

    [Fact]
    public async Task The_document_says_what_the_api_covers()
    {
        AssertInfoDescription("The served document", await ServedAsync());

        // The clients read the file, so it has to say it too.
        var path = CommittedPath();
        if (!File.Exists(path)) Assert.Fail(Missing());
        AssertInfoDescription($"{Contract} (regenerate it with: {Regenerate})", JsonNode.Parse(await File.ReadAllTextAsync(path))!);
    }

    private static void AssertInfoDescription(string where, JsonNode document)
    {
        var description = (string?)document["info"]!["description"] ?? "";
        Assert.True(description.Length >= 200, $"{where}: info.description has {description.Length} characters, 200 expected at least.");
        var sentences = Regex.Count(description, @"[.!?](\s|$)");
        Assert.True(sentences is >= 3 and <= 5, $"{where}: info.description has {sentences} sentences, 3 to 5 expected.");
    }

    private async Task<JsonNode> ServedAsync() => JsonNode.Parse(await GeneratedAsync())!;

    // Every operation of the document by its id.
    private static Dictionary<string, JsonNode> Operations(JsonNode document)
    {
        var operations = document["paths"]!.AsObject()
            .SelectMany(path => path.Value!.AsObject())
            .ToDictionary(operation => (string)operation.Value!["operationId"]!, operation => operation.Value!);
        Assert.NotEmpty(operations);
        return operations;
    }

    private static IEnumerable<string> Ids(IEnumerable<KeyValuePair<string, JsonNode>> operations) =>
        operations.Select(o => o.Key).Order(StringComparer.Ordinal);

    private static bool NeedsBearer(JsonNode operation) =>
        operation["security"] is JsonArray security && security.Any(requirement => requirement!.AsObject().ContainsKey("Bearer"));

    private static bool RequiresUser(Endpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null && endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null;

    // Every media type of a request body or a response has at least one example.
    private static bool HasExample(JsonNode? bodyOrResponse) =>
        bodyOrResponse?["content"] is JsonObject { Count: > 0 } content
        && content.All(media => media.Value!["example"] is not null || media.Value["examples"] is JsonObject { Count: > 0 });

    private static bool IsBlank(JsonNode? text) => string.IsNullOrWhiteSpace((string?)text);

    private static void AssertNone(string what, IEnumerable<string> names)
    {
        var found = names.Order(StringComparer.Ordinal).ToList();
        Assert.True(found.Count == 0, $"{found.Count} {what}: {string.Join(", ", found)}");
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

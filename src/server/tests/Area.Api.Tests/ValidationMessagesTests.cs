using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Area.Abstractions;
using Area.Api.Endpoints;
using Area.Core.Registry;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// The 400 bodies of the API: French messages under "errors", stable codes under "codes", the values of
/// each message under "params", the same keys in all three. Needs Docker (the routes need a logged-in user, so a real database).
/// </summary>
[Trait("Category", "Integration")]
public sealed class ValidationMessagesTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    // English words that must not reach a user. Whole words, so "invalides" or "caractères" are not hits.
    private static readonly string[] EnglishWords = ["required", "must", "invalid", "unknown", "not allowed", "characters"];

    private const string ValidWorkflow = """
        {
          "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [ { "id": "ping", "type": "discord.send_webhook_message", "params": { "content": "tick" } } ]
        }
        """;

    // One request per family the API can answer with a 400 on POST /areas: what to change in the valid
    // workflow, the key the error must sit under, its code and its exact French message.
    public static TheoryData<string, string, string, string, string> AreaCases => new()
    {
        {
            "\"timer.every_x_minutes\"", "\"gmail.archive\"",
            "definition.trigger.type", "unknown_node_type",
            "Le type de nœud 'gmail.archive' n'existe pas : choisissez un type publié dans about.json."
        },
        {
            "\"type\": \"timer.every_x_minutes\", \"params\": { \"minutes\": 5 }",
            "\"type\": \"github.new_issue\", \"params\": { \"repo\": \"area\" }",
            "definition.trigger.params.owner", "missing_field",
            "Le champ owner est obligatoire."
        },
        {
            "\"minutes\": 5", "\"minutes\": 5000",
            "definition.trigger.params.minutes", "out_of_range",
            "Le champ minutes doit être un nombre compris entre 1 et 1440."
        },
        {
            "\"type\": \"timer.every_x_minutes\", \"params\": { \"minutes\": 5 }",
            "\"type\": \"github.new_issue\", \"params\": { \"owner\": \"-nope\", \"repo\": \"area\" }",
            "definition.trigger.params.owner", "bad_format",
            "Le champ owner doit être un nom d'utilisateur ou d'organisation GitHub : lettres, chiffres et tirets, "
                + "39 caractères au plus, sans tiret au début."
        },
        {
            "\"content\": \"tick\"", "\"content\": \"\"",
            "definition.steps[0].params.content", "empty_value",
            "Le champ content ne peut pas être vide : saisissez une valeur."
        },
        {
            "\"minutes\": 5", "\"minutes\": \"5\"",
            "definition.trigger.params.minutes", "invalid_json",
            ValidationMessages.WrongJsonType
        },
        {
            "\"schemaVersion\": 1", "\"schemaVersion\": 2",
            "definition.schemaVersion", "unsupported_schema_version",
            "La version de schéma doit valoir 1, la seule que ce serveur sait lire."
        },
        {
            "\"id\": \"ping\"", "\"id\": \"trigger\"",
            "definition.steps[0].id", "duplicate_node_id",
            "L'identifiant 'trigger' est déjà utilisé par un autre nœud : choisissez-en un autre."
        },
        {
            "\"type\": \"discord.send_webhook_message\"", "\"type\": \"timer.every_x_minutes\"",
            "definition.steps[0].type", "not_allowed",
            "'timer.every_x_minutes' n'est pas une réaction : ce type ne peut pas être utilisé à cet endroit."
        },
        {
            "\"params\": { \"content\": \"tick\" }", "\"params\": \"tick\"",
            "definition.steps[0].params", "invalid_params",
            "Le champ params doit être un objet (il peut être vide : {})."
        },
        {
            "\"steps\": [ { \"id\": \"ping\", \"type\": \"discord.send_webhook_message\", \"params\": { \"content\": \"tick\" } } ]",
            "\"steps\": [], \"condition\": { \"id\": \"c\", \"type\": \"core.condition\", \"params\": { \"left\": \"title\", \"operator\": \"is_empty\" } }, \"then\": [], \"else\": []",
            "definition.condition.params.left", "invalid_reference",
            "Le champ left doit être une référence, par exemple '{{ trigger.title }}'."
        },
        {
            "\"content\": \"tick\"", "\"content\": \"tick {{ trigger }}\"",
            "definition.steps[0].params.content", "invalid_reference",
            "La référence '{{ trigger }}' est mal écrite : indiquez l'identifiant d'un nœud puis une clé, par exemple '{{ trigger.title }}'."
        },
        {
            "\"content\": \"tick\"", "\"content\": \"tick {{ trigger.cle_inconnue }}\"",
            "definition.steps[0].params.content", "unknown_reference",
            "La référence '{{ trigger.cle_inconnue }}' lit 'trigger.cle_inconnue', que le nœud 'trigger' ne produit pas. "
                + "Références acceptées ici : trigger.fired_at."
        },
    };

    [Theory]
    [MemberData(nameof(AreaCases))]
    public async Task Each_family_gets_its_french_message_and_its_code_under_the_exact_path(
        string oldText, string newText, string path, string code, string message)
    {
        var client = await api.LoggedInClientAsync();
        Assert.Contains(oldText, ValidWorkflow);

        var body = await PostAreaAsync(client, "Valid name", ValidWorkflow.Replace(oldText, newText));

        Assert.Contains(path, Keys(body["errors"]));
        Assert.Equal(message, Assert.Single(Strings(body["errors"]![path])));
        Assert.Equal(code, Assert.Single(Strings(body["codes"]![path])));
    }

    [Fact]
    public async Task A_name_too_long_gets_name_length()
    {
        var client = await api.LoggedInClientAsync();

        var body = await PostAreaAsync(client, new string('a', 101), ValidWorkflow);

        Assert.Equal(["name"], Keys(body["errors"]));
        Assert.Equal("Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés).",
            Assert.Single(Strings(body["errors"]!["name"])));
        Assert.Equal(["name_length"], Strings(body["codes"]!["name"]));
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    public async Task A_limit_that_is_not_a_number_gets_invalid_limit(string limit)
    {
        var client = await api.LoggedInClientAsync();

        var response = await client.GetAsync($"/areas/{Guid.NewGuid()}/runs?limit={limit}");

        var body = await ProblemAsync(response);
        Assert.Equal(["limit"], Keys(body["errors"]));
        Assert.Equal("Le paramètre limit doit être un nombre entier, entre 1 et 50.", Assert.Single(Strings(body["errors"]!["limit"])));
        Assert.Equal(["invalid_limit"], Strings(body["codes"]!["limit"]));
    }

    [Fact]
    public async Task A_body_that_is_not_json_gets_invalid_json_in_french()
    {
        var client = await api.LoggedInClientAsync();

        var response = await client.PostAsync("/areas", new StringContent("{ \"name\": ", Encoding.UTF8, "application/json"));

        var body = await ProblemAsync(response);
        var path = Assert.Single(Keys(body["errors"]));
        Assert.Equal(ValidationProblems.UnreadableJson, Assert.Single(Strings(body["errors"]![path])));
        Assert.Equal(["invalid_json"], Strings(body["codes"]![path]));
    }

    [Fact]
    public async Task A_body_field_of_the_wrong_json_type_points_at_that_field()
    {
        var client = await api.LoggedInClientAsync();

        var response = await client.PostAsync("/areas",
            new StringContent($$"""{ "name": 42, "definition": {{ValidWorkflow}} }""", Encoding.UTF8, "application/json"));

        var body = await ProblemAsync(response);
        Assert.Equal(["name"], Keys(body["errors"]));
        Assert.Equal(["invalid_json"], Strings(body["codes"]!["name"]));
    }

    [Fact]
    public async Task Register_errors_are_french_with_codes()
    {
        var response = await api.Client().PostAsJsonAsync("/auth/register", new RegisterRequest("not-an-address", "short"));

        var body = await ProblemAsync(response);
        Assert.Equal(["email", "password"], Keys(body["errors"]).Order());
        Assert.Equal(["bad_format"], Strings(body["codes"]!["email"]));
        Assert.Equal(["password_length"], Strings(body["codes"]!["password"]));
        Assert.Equal("Le mot de passe doit contenir entre 8 et 128 caractères.", Assert.Single(Strings(body["errors"]!["password"])));
        Assert.Equal("email", (string?)body["params"]!["email"]![0]!["field"]);
        Assert.Equal(("8", "128"), ((string?)body["params"]!["password"]![0]!["min"], (string?)body["params"]!["password"]![0]!["max"]));
    }

    // What the clients write their own sentence from: the code and these values, never the French text.
    [Fact]
    public async Task A_node_parameter_error_carries_the_field_and_the_bounds()
    {
        var client = await api.LoggedInClientAsync();

        var body = await PostAreaAsync(client, "Valid name", ValidWorkflow.Replace("\"minutes\": 5", "\"minutes\": 5000"));

        var parameters = Assert.Single(body["params"]!["definition.trigger.params.minutes"]!.AsArray())!.AsObject();
        Assert.Equal(["field", "unit", "min", "max"], parameters.Select(p => p.Key));
        Assert.Equal(["minutes", "number", "1", "1440"], parameters.Select(p => (string)p.Value!));
    }

    [Fact]
    public async Task A_body_that_is_not_json_has_no_field_param()
    {
        var client = await api.LoggedInClientAsync();

        var response = await client.PostAsync("/areas", new StringContent("{", Encoding.UTF8, "application/json"));

        var body = await ProblemAsync(response);
        var path = Assert.Single(Keys(body["params"]));
        Assert.Empty(Assert.Single(body["params"]![path]!.AsArray())!.AsObject());
    }

    // The shape the web client already reads: "errors" is still path -> [messages], untouched, and
    // "codes" sits next to it with exactly the same keys and as many entries per key, in the same order.
    [Fact]
    public async Task Errors_keep_their_shape_and_codes_have_the_same_keys_in_the_same_order()
    {
        var client = await api.LoggedInClientAsync();
        var workflow = ValidWorkflow
            .Replace("\"schemaVersion\": 1", "\"schemaVersion\": 7")
            .Replace("\"minutes\": 5", "\"minutes\": 0")
            .Replace("\"id\": \"ping\"", "\"id\": \"trigger\"");

        var body = await PostAreaAsync(client, "", workflow);

        Assert.Equal(400, (int?)body["status"]);
        Assert.Equal("Requête invalide", (string?)body["title"]);
        var errors = Assert.IsType<JsonObject>(body["errors"]);
        var codes = Assert.IsType<JsonObject>(body["codes"]);
        var parameters = Assert.IsType<JsonObject>(body["params"]);
        Assert.Equal(
            ["definition.schemaVersion", "definition.trigger.params.minutes", "definition.steps[0].id", "name"],
            Keys(errors));
        Assert.Equal(Keys(errors), Keys(codes));
        Assert.Equal(Keys(errors), Keys(parameters));
        foreach (var (key, messages) in errors)
        {
            Assert.All(Assert.IsType<JsonArray>(messages), m => Assert.Equal(JsonValueKind.String, m!.GetValueKind()));
            Assert.Equal(Strings(messages).Length, Strings(codes[key]).Length);
            Assert.All(Strings(codes[key]), c => Assert.Contains(c, ValidationCodes.All));
            Assert.Equal(Strings(messages).Length, Assert.IsType<JsonArray>(parameters[key]).Count);
            Assert.All(parameters[key]!.AsArray(), p => Assert.IsType<JsonObject>(p));
        }
        Assert.Equal(["unsupported_schema_version"], Strings(codes["definition.schemaVersion"]));
        Assert.Equal(["out_of_range"], Strings(codes["definition.trigger.params.minutes"]));
        Assert.Equal(["duplicate_node_id"], Strings(codes["definition.steps[0].id"]));
        Assert.Equal(["name_length"], Strings(codes["name"]));
        Assert.Equal("1", (string?)parameters["definition.schemaVersion"]![0]!["supported"]);
        Assert.Equal("trigger", (string?)parameters["definition.steps[0].id"]![0]!["id"]);
        Assert.Equal("100", (string?)parameters["name"]![0]!["max"]);
    }

    // Every message a 400 can carry, gathered from the requests above plus, for each parameter of each
    // registered node, the sentence each of its validation attributes would produce. A connector that
    // forgets an ErrorMessage falls back to the framework's English text, and this is where it shows.
    [Fact]
    public async Task No_message_the_api_returns_contains_an_english_word()
    {
        var client = await api.LoggedInClientAsync();
        var messages = new List<string>();

        foreach (var row in AreaCases)
        {
            var body = await PostAreaAsync(client, "Valid name", ValidWorkflow.Replace((string)row[0], (string)row[1]));
            messages.AddRange(AllMessages(body));
        }
        messages.AddRange(AllMessages(await PostAreaAsync(client, new string('a', 101), ValidWorkflow)));
        messages.AddRange(AllMessages(await ProblemAsync(await client.GetAsync($"/areas/{Guid.NewGuid()}/runs?limit=x"))));
        messages.AddRange(AllMessages(await ProblemAsync(
            await client.PostAsync("/areas", new StringContent("{", Encoding.UTF8, "application/json")))));
        messages.AddRange(AllMessages(await ProblemAsync(
            await api.Client().PostAsJsonAsync("/auth/register", new RegisterRequest("x", "y")))));

        var registry = api.Factory.Services.GetRequiredService<INodeRegistry>();
        foreach (var node in registry.Nodes)
        {
            foreach (var property in node.ParametersType.GetProperties())
            {
                var key = NodeJson.ToKey(property.Name);
                foreach (var attribute in property.GetCustomAttributes(typeof(ValidationAttribute), inherit: true).Cast<ValidationAttribute>())
                {
                    Assert.False(string.IsNullOrEmpty(attribute.ErrorMessage),
                        $"{node.Type}.{key}: [{attribute.GetType().Name}] has no explicit ErrorMessage.");
                    messages.Add(attribute.FormatErrorMessage(key));
                }
            }
        }

        Assert.NotEmpty(messages);
        Assert.All(messages, message =>
        {
            foreach (var word in EnglishWords)
            {
                Assert.False(Regex.IsMatch(message, $@"\b{word}\b", RegexOptions.IgnoreCase),
                    $"The message \"{message}\" contains the English word \"{word}\".");
            }
        });
    }

    // The committed contract describes the extensions next to the unchanged "errors".
    [Fact]
    public async Task The_published_400_schema_describes_errors_unchanged_and_codes()
    {
        var document = JsonNode.Parse(await api.Client().GetStringAsync("/openapi.json"))!;

        var schema = document["components"]!["schemas"]!["HttpValidationProblemDetails"]!["properties"]!;
        var errors = schema["errors"]!;
        Assert.Equal("object", (string?)errors["type"]);
        Assert.Equal("array", (string?)errors["additionalProperties"]!["type"]);
        Assert.Equal("string", (string?)errors["additionalProperties"]!["items"]!["type"]);
        var codes = schema["codes"]!;
        Assert.Equal("object", (string?)codes["type"]);
        Assert.Equal("array", (string?)codes["additionalProperties"]!["type"]);
        Assert.Equal("string", (string?)codes["additionalProperties"]!["items"]!["type"]);
        var parameters = schema["params"]!;
        Assert.Equal("object", (string?)parameters["type"]);
        Assert.Equal("array", (string?)parameters["additionalProperties"]!["type"]);
        Assert.Equal("object", (string?)parameters["additionalProperties"]!["items"]!["type"]);
        Assert.Equal("string", (string?)parameters["additionalProperties"]!["items"]!["additionalProperties"]!["type"]);
    }

    private static async Task<JsonObject> PostAreaAsync(HttpClient client, string name, string workflow)
    {
        var response = await client.PostAsJsonAsync("/areas", new CreateAreaRequest(name, JsonDocument.Parse(workflow).RootElement));
        return await ProblemAsync(response);
    }

    private static async Task<JsonObject> ProblemAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"Expected 400, got {(int)response.StatusCode}: {text}");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        return JsonNode.Parse(text)!.AsObject();
    }

    private static string[] Keys(JsonNode? node) => [.. node!.AsObject().Select(pair => pair.Key)];

    private static string[] Strings(JsonNode? node) => [.. node!.AsArray().Select(value => (string)value!)];

    private static IEnumerable<string> AllMessages(JsonObject body) =>
        body["errors"]!.AsObject().SelectMany(pair => Strings(pair.Value));
}

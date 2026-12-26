using System.Text.Json.Nodes;
using Area.Abstractions;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api;

// The examples of /openapi.json: enough for a client to build a valid request from the document alone.
// Each body is written once, here; a test posts the request examples to a real server and compares the
// 400 examples with its answers, so an example that stops being true fails the build.
public static class OpenApiExamples
{
    private const string Json = "application/json";
    private const string ProblemJson = "application/problem+json";

    public const string Email = "alice@example.com";
    public const string Password = "correct-horse-battery";
    public const string AreaName = "Notification toutes les 5 minutes";

    private const string AreaId = "0b7f1c52-6a1e-4a4f-9d0e-3f4c2a9b8e10";
    private const string RunId = "5c1d8e47-92b3-4d6a-8f1e-7a2b9c3d4e50";

    public const string RegisterBody = $$"""{ "email": "{{Email}}", "password": "{{Password}}" }""";

    public const string LoginBody = RegisterBody;

    // Resend takes the address alone: the answer is the same for an address the server does not know.
    public const string ResendConfirmationBody = $$"""{ "email": "{{Email}}" }""";

    public const string UserAnswer = $$"""{ "id": "7e2a4b90-3c1d-4f58-a6b7-1d9e0c8f2a34", "email": "{{Email}}", "locale": "fr" }""";

    // A placeholder in the shape of a JWT: the real one is signed by the server.
    public const string LoginAnswer = """
        {
          "accessToken": "eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiI3ZTJhNGI5MC0uLi4ifQ.c2lnbmF0dXJl",
          "expiresAt": "2026-12-13T10:30:00+00:00"
        }
        """;

    // Placeholders in the shape the server issues (32 random bytes in base64url): a real code comes from the
    // callback of a finished sign-in, lives one minute and works once, so these two answer 401.
    public const string LoginTokenBody = """
        {
          "code": "Zk3vQ1xW8sT5nB7yLr2JmA9cPd4HgE6uVf0iKoXtSbM",
          "state": "p7RwN4hYcU2eD9qKz6GjXa1TmVb8LsF3oQi5WnEyHrA"
        }
        """;

    public const string LoginProvidersAnswer = """{ "providers": [ "google" ] }""";

    public const string ConnectionListAnswer = """
        [
          {
            "serviceId": "github",
            "connectable": true,
            "status": "connected",
            "externalAccount": "alice",
            "credential": "user_grant"
          },
          {
            "serviceId": "gmail",
            "connectable": true,
            "status": "not_connected",
            "externalAccount": null,
            "credential": "none"
          }
        ]
        """;

    // The shared node of the two workflows below: the reaction that sends a push notification.
    private const string NotifyStep = """
        { "id": "notify", "type": "ntfy.send_notification",
          "params": { "topic": "area-demo", "title": "Tick", "message": "Il est {{ trigger.fired_at }}" } }
        """;

    /// <summary>A trigger and one reaction: the smallest useful workflow. The trigger id is always "trigger".</summary>
    public const string CreateAreaBody = $$"""
        {
          "name": "{{AreaName}}",
          "definition": {
            "schemaVersion": 1,
            "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
            "steps": [ {{NotifyStep}} ]
          }
        }
        """;

    /// <summary>
    /// With a condition: left, operator and right live in params, left is a {{ reference }}, and the operator
    /// is spelled equals, not_equals, contains... The steps list is required even when empty.
    /// </summary>
    public const string CreateAreaWithConditionBody = """
        {
          "name": "Prévenir quand alice ouvre une issue",
          "definition": {
            "schemaVersion": 1,
            "trigger": { "id": "trigger", "type": "github.new_issue", "params": { "owner": "area-team", "repo": "area" } },
            "steps": [],
            "condition": {
              "id": "is_alice",
              "type": "core.condition",
              "params": { "left": "{{ trigger.author }}", "operator": "equals", "right": "alice" }
            },
            "then": [
              { "id": "notify_alice", "type": "ntfy.send_notification",
                "params": { "topic": "area-demo", "message": "Alice a ouvert {{ trigger.title }}" } }
            ],
            "else": [
              { "id": "notify_other", "type": "ntfy.send_notification",
                "params": { "topic": "area-demo", "message": "Nouvelle issue : {{ trigger.title }}" } }
            ]
          }
        }
        """;

    public const string UpdateAreaBody = """{ "enabled": false }""";

    private const string AreaDefinition = $$"""
        { "schemaVersion": 1,
          "trigger": { "id": "trigger", "type": "timer.every_x_minutes", "params": { "minutes": 5 } },
          "steps": [ {{NotifyStep}} ] }
        """;

    public const string AreaAnswer = $$"""
        {
          "id": "{{AreaId}}",
          "name": "{{AreaName}}",
          "enabled": true,
          "definition": {{AreaDefinition}},
          "createdAt": "2026-12-13T08:00:00+00:00",
          "updatedAt": "2026-12-13T08:00:00+00:00",
          "lastRunStatus": null,
          "lastRunAt": null
        }
        """;

    // Not enabled any more: what PATCH answers to UpdateAreaBody, read back with its last run.
    public const string DisabledAreaAnswer = $$"""
        {
          "id": "{{AreaId}}",
          "name": "{{AreaName}}",
          "enabled": false,
          "definition": {{AreaDefinition}},
          "createdAt": "2026-12-13T08:00:00+00:00",
          "updatedAt": "2026-12-13T09:15:00+00:00",
          "lastRunStatus": "succeeded",
          "lastRunAt": "2026-12-13T09:10:00+00:00"
        }
        """;

    public const string AreaListAnswer = $$"""
        [
          {
            "id": "{{AreaId}}",
            "name": "{{AreaName}}",
            "enabled": true,
            "triggerType": "timer.every_x_minutes",
            "updatedAt": "2026-12-13T08:00:00+00:00",
            "lastRunStatus": "succeeded",
            "lastRunAt": "2026-12-13T09:10:00+00:00"
          },
          {
            "id": "c4a9e3d2-18b7-4f60-b5a1-92d7e6f03b18",
            "name": "Prévenir quand alice ouvre une issue",
            "enabled": true,
            "triggerType": "github.new_issue",
            "updatedAt": "2026-12-12T17:42:00+00:00",
            "lastRunStatus": null,
            "lastRunAt": null
          }
        ]
        """;

    /// <summary>The newest run failed on its reaction; the one before it succeeded. Error fields are null unless something failed.</summary>
    public const string RunListAnswer = $$"""
        [
          {
            "id": "{{RunId}}",
            "status": "failed",
            "eventKey": "1781341800",
            "createdAt": "2026-12-13T09:10:00+00:00",
            "nextAttemptAt": null,
            "finishedAt": "2026-12-13T09:10:01+00:00",
            "errorCode": "notification_rejected",
            "steps": [
              { "nodeId": "trigger", "nodeType": "timer.every_x_minutes", "status": "succeeded", "attempts": 1,
                "errorCode": null, "errorMessage": null },
              { "nodeId": "notify", "nodeType": "ntfy.send_notification", "status": "failed", "attempts": 1,
                "errorCode": "notification_rejected", "errorMessage": "ntfy refused the notification (403)." }
            ]
          },
          {
            "id": "e8f0a1b2-47c3-4d95-8a6e-0b1c2d3e4f56",
            "status": "succeeded",
            "eventKey": "1781341500",
            "createdAt": "2026-12-13T09:05:00+00:00",
            "nextAttemptAt": null,
            "finishedAt": "2026-12-13T09:05:01+00:00",
            "errorCode": null,
            "steps": [
              { "nodeId": "trigger", "nodeType": "timer.every_x_minutes", "status": "succeeded", "attempts": 1,
                "errorCode": null, "errorMessage": null },
              { "nodeId": "notify", "nodeType": "ntfy.send_notification", "status": "succeeded", "attempts": 1,
                "errorCode": null, "errorMessage": null }
            ]
          }
        ]
        """;

    /// <summary>A poll that failed on its four attempts: the trigger step holds the last error.</summary>
    public const string DeadLetterListAnswer = """
        [
          {
            "id": "9a3b5c7d-1e2f-4a6b-8c0d-2e4f6a8b0c1d",
            "status": "dead_letter",
            "eventKey": "poll:2026-12-13T09:15:00.0000000+00:00",
            "createdAt": "2026-12-13T09:15:00+00:00",
            "nextAttemptAt": null,
            "finishedAt": "2026-12-13T09:16:05+00:00",
            "errorCode": "transient_error",
            "steps": [
              { "nodeId": "trigger", "nodeType": "github.new_issue", "status": "failed", "attempts": 4,
                "errorCode": "transient_error", "errorMessage": "GitHub is unreachable: Connection refused." }
            ]
          }
        ]
        """;

    // The French texts of the errors an example shows, as the server writes them.
    public const string NameLengthMessage =
        "Le nom doit contenir entre 1 et 100 caractères (espaces de début et de fin non comptés).";

    public const string UnknownNodeTypeMessage =
        "Le type de nœud 'gmail.archive' n'existe pas : choisissez un type publié dans about.json.";

    public const string BadEmailMessage = "Saisissez une adresse e-mail, par exemple alice@example.com.";

    public const string PasswordLengthMessage = "Le mot de passe doit contenir entre 8 et 128 caractères.";

    public const string InvalidLimitMessage = "Le paramètre limit doit être un nombre entier, entre 1 et 50.";

    /// <summary>The 400 of POST /areas: "errors", "codes" and "params" have the same keys, in the same order.</summary>
    public static readonly ValidationError[] CreateAreaErrors =
    [
        new("definition.trigger.type", ValidationCodes.UnknownNodeType, UnknownNodeTypeMessage,
            ValidationParams.Of((ValidationParams.Type, "gmail.archive"))),
        new("name", ValidationCodes.NameLength, NameLengthMessage,
            ValidationParams.Of((ValidationParams.Min, 1), (ValidationParams.Max, 100))),
    ];

    public static readonly ValidationError[] RegisterErrors =
    [
        new("email", ValidationCodes.BadFormat, BadEmailMessage, ValidationParams.Of((ValidationParams.Field, "email"))),
        new("password", ValidationCodes.PasswordLength, PasswordLengthMessage,
            ValidationParams.Of((ValidationParams.Min, 8), (ValidationParams.Max, 128))),
    ];

    public static readonly ValidationError[] ListRunsErrors =
    [
        new("limit", ValidationCodes.InvalidLimit, InvalidLimitMessage,
            ValidationParams.Of((ValidationParams.Min, 1), (ValidationParams.Max, 50))),
    ];

    /// <summary>The body of a 400 for these errors, as ValidationProblems.From writes it.</summary>
    public static JsonObject Problem(IEnumerable<ValidationError> errors)
    {
        var byPath = errors.GroupBy(e => e.Path).ToList();
        return new JsonObject
        {
            ["type"] = "https://tools.ietf.org/html/rfc9110#section-15.5.1",
            ["title"] = ValidationProblems.Title,
            ["status"] = 400,
            ["errors"] = new JsonObject(byPath.Select(g =>
                KeyValuePair.Create<string, JsonNode?>(g.Key, new JsonArray(g.Select(e => (JsonNode)e.Message).ToArray())))),
            [ValidationProblems.CodesExtension] = new JsonObject(byPath.Select(g =>
                KeyValuePair.Create<string, JsonNode?>(g.Key, new JsonArray(g.Select(e => (JsonNode)e.Code).ToArray())))),
            [ValidationProblems.ParamsExtension] = new JsonObject(byPath.Select(g =>
                KeyValuePair.Create<string, JsonNode?>(g.Key, new JsonArray(g.Select(e => (JsonNode)ParamsNode(e)).ToArray())))),
        };
    }

    private static JsonObject ParamsNode(ValidationError error)
    {
        var values = error.Params ?? new Dictionary<string, string>();
        return new JsonObject(values.Select(p => KeyValuePair.Create<string, JsonNode?>(p.Key, p.Value)));
    }

    /// <summary>Puts the examples into the generated document, found by operation id.</summary>
    public static OpenApiOptions AddExamplesDocument(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            Request(document, "Register", ("Un compte", RegisterBody));
            Response(document, "Register", "201", Json, ("Le compte créé", UserAnswer));
            Response(document, "Register", "400", ProblemJson, ("Email et mot de passe refusés", Problem(RegisterErrors)));

            Request(document, "Login", ("Les mêmes identifiants que register", LoginBody));
            Response(document, "Login", "200", Json, ("Le jeton à envoyer en Authorization: Bearer", LoginAnswer));

            Request(document, "ResendConfirmation", ("L'adresse à confirmer", ResendConfirmationBody));

            Request(document, "LoginToken", ("Le code à usage unique et le state de la connexion", LoginTokenBody));
            Response(document, "ListLoginProviders", "200", Json, ("La connexion avec Google est proposée", LoginProvidersAnswer));

            Request(document, "CreateArea",
                ("Un déclencheur timer et une réaction ntfy", CreateAreaBody),
                ("Avec une condition, then et else", CreateAreaWithConditionBody));
            Response(document, "CreateArea", "201", Json, ("L'automatisation créée", AreaAnswer));
            Response(document, "CreateArea", "400", ProblemJson, ("errors, codes et params, clé par clé", Problem(CreateAreaErrors)));

            Request(document, "UpdateArea", ("Désactiver", UpdateAreaBody));
            Response(document, "UpdateArea", "200", Json, ("L'automatisation désactivée", DisabledAreaAnswer));

            Response(document, "ListAreas", "200", Json, ("Une automatisation avec son dernier run, une sans", AreaListAnswer));
            Response(document, "ListAreaRuns", "200", Json, ("Un run en échec, un run réussi", RunListAnswer));
            Response(document, "ListAreaRuns", "400", ProblemJson, ("limit n'est pas un entier", Problem(ListRunsErrors)));
            Response(document, "ListAreaDeadLetters", "200", Json, ("Un poll en échec après ses quatre tentatives", DeadLetterListAnswer));

            Response(document, "ListConnections", "200", Json, ("Un service connecté, un autre à connecter", ConnectionListAnswer));
            return Task.CompletedTask;
        });
        return options;
    }

    private static void Request(OpenApiDocument document, string operationId, params (string Summary, object Value)[] examples)
    {
        var media = Operation(document, operationId).RequestBody?.Content?[Json]
            ?? throw new InvalidOperationException($"{operationId} has no JSON request body to give an example to.");
        Attach(media, examples);
    }

    private static void Response(
        OpenApiDocument document, string operationId, string status, string mediaType, params (string Summary, object Value)[] examples)
    {
        var media = Operation(document, operationId).Responses?[status].Content?[mediaType]
            ?? throw new InvalidOperationException($"{operationId} has no {status} {mediaType} response to give an example to.");
        Attach(media, examples);
    }

    // A fresh node per example: a JsonNode can sit under one parent only.
    private static void Attach(OpenApiMediaType media, (string Summary, object Value)[] examples)
    {
        media.Examples = examples.Select((e, i) => (Key: $"example{i + 1}", Example: new OpenApiExample
        {
            Summary = e.Summary,
            Value = e.Value is JsonNode node ? node.DeepClone() : JsonNode.Parse((string)e.Value),
        })).ToDictionary(e => e.Key, e => (IOpenApiExample)e.Example);
    }

    private static OpenApiOperation Operation(OpenApiDocument document, string operationId) =>
        document.Paths.Values
            .SelectMany(path => path.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            .SingleOrDefault(operation => operation.OperationId == operationId)
        ?? throw new InvalidOperationException($"No operation named {operationId} in the document.");
}

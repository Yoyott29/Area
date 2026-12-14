using System.Text.Json.Nodes;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api.Health;

public static class HealthOpenApi
{
    public const string OperationId = "GetHealth";
    public const string Tag = "Health";
    public const string Summary = "Server and per-dependency status.";
    public const string Description =
        "Reports the server and every dependency with its own status and duration in milliseconds. "
        + "The probes run together and the whole answer takes under one second. Only GET is served: any other method answers 405.";

    // The contract owns the vocabulary: the implementation reports these values, it does not invent them.
    public const string Healthy = "healthy";
    public const string Degraded = "degraded";
    public const string Unhealthy = "unhealthy";

    public const string NotConfigured = "not_configured";
    public const string Pending = "pending";
    public const string Up = "up";
    public const string Down = "down";

    // One spelling per dependency, so the probe registration, the response writer and this document
    // cannot end up describing three different dependencies. A test enforces the link.
    public const string Database = "database";
    public const string Oidc = "oidc";
    public const string Scheduler = "scheduler";

    public static readonly string[] StatusNames = [Healthy, Degraded, Unhealthy];
    public static readonly string[] DependencyNames = [Database, Oidc, Scheduler];
    public static readonly string[] DependencyStatuses = [NotConfigured, Pending, Up, Degraded, Down];

    // MapHealthChecks carries no operation metadata the generator can read, so describe /health by hand.
    public static OpenApiOptions AddHealthDocument(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Tags ??= new HashSet<OpenApiTag>();
            if (!document.Tags.Any(tag => tag.Name == Tag))
            {
                document.Tags.Add(new OpenApiTag { Name = Tag, Description = "Server status." });
            }

            var duration = new OpenApiSchema { Type = JsonSchemaType.Integer, Format = "int64", Minimum = "0" };
            var dependency = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string> { "status", "durationMs" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["status"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Enum = [.. DependencyStatuses.Select(value => (JsonNode)JsonValue.Create(value)!)],
                    },
                    ["durationMs"] = duration,
                },
            };
            var dependencies = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string>(DependencyNames),
                Properties = DependencyNames.ToDictionary(name => name, _ => (IOpenApiSchema)dependency),

                // Closed on purpose: the writer only emits the names above, and a probe registered
                // under another name fails the contract test instead of vanishing from the body.
                AdditionalPropertiesAllowed = false,
            };
            var schema = new OpenApiSchema
            {
                Type = JsonSchemaType.Object,
                Required = new HashSet<string> { "status", "durationMs", "dependencies" },
                Properties = new Dictionary<string, IOpenApiSchema>
                {
                    ["status"] = new OpenApiSchema
                    {
                        Type = JsonSchemaType.String,
                        Enum = [.. StatusNames.Select(value => (JsonNode)JsonValue.Create(value)!)],
                    },
                    ["durationMs"] = duration,
                    ["dependencies"] = dependencies,
                },
            };

            var operation = new OpenApiOperation
            {
                OperationId = OperationId,
                Summary = Summary,
                Description = Description,
                Tags = new HashSet<OpenApiTagReference> { new(Tag, document) },
                Responses = new OpenApiResponses
                {
                    ["200"] = new OpenApiResponse
                    {
                        Description = "The server answers and no dependency is down. A dependency can still be degraded or not configured.",
                        Content = new Dictionary<string, OpenApiMediaType>
                        {
                            ["application/json"] = new OpenApiMediaType
                            {
                                Schema = schema,
                                Example = JsonNode.Parse(
                                    """{"status":"healthy","durationMs":4,"dependencies":{"database":{"status":"up","durationMs":4},"oidc":{"status":"up","durationMs":0},"scheduler":{"status":"up","durationMs":0}}}"""),
                            },
                        },
                    },
                    ["503"] = new OpenApiResponse
                    {
                        Description = "A dependency is down, so the server is not ready. Its value is always down in this answer.",
                        Content = new Dictionary<string, OpenApiMediaType>
                        {
                            ["application/json"] = new OpenApiMediaType
                            {
                                Schema = schema,
                                Example = JsonNode.Parse(
                                    """{"status":"unhealthy","durationMs":703,"dependencies":{"database":{"status":"down","durationMs":703},"oidc":{"status":"not_configured","durationMs":0},"scheduler":{"status":"up","durationMs":0}}}"""),
                            },
                        },
                    },
                },
            };

            document.Paths ??= new OpenApiPaths();
            document.Paths["/health"] = new OpenApiPathItem
            {
                Operations = new Dictionary<HttpMethod, OpenApiOperation> { [HttpMethod.Get] = operation },
            };
            return Task.CompletedTask;
        });
        return options;
    }
}

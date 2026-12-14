using System.Text.Json;
using Area.Abstractions;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Area.Api.Endpoints;

// Every 400 of the API has one shape: "errors" (path -> French messages), unchanged from before, and
// "codes" (path -> stable codes, same keys, same order). Clients react to and translate from the codes.
public static class ValidationProblems
{
    public const string Title = "Requête invalide";

    public const string CodesExtension = "codes";

    // The key used when the request body cannot be read at all (no JSON path to point at).
    public const string BodyPath = "body";

    public const string UnreadableJson =
        "Le corps de la requête n'est pas un JSON lisible à cet endroit : vérifiez les guillemets, les virgules, "
        + "les accolades et le type de la valeur.";

    public static ValidationProblem From(IEnumerable<ValidationError> errors)
    {
        var byPath = errors.GroupBy(e => e.Path).ToList();
        var messages = byPath.ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray());
        var codes = byPath.ToDictionary(g => g.Key, g => g.Select(e => e.Code).ToArray());
        return TypedResults.ValidationProblem(
            messages,
            title: Title,
            extensions: new Dictionary<string, object?> { [CodesExtension] = codes });
    }

    public static ValidationProblem From(string path, string code, string message) =>
        From([new ValidationError(path, code, message)]);

    // The binder turns a body it cannot parse into a BadHttpRequestException (RouteHandlerOptions.ThrowOnBadRequest
    // is on, see Program.cs); this answers it with the same 400 as every other validation error instead of
    // System.Text.Json's English text or an empty body. Any other bad request keeps its status and an empty body.
    public static IApplicationBuilder UseValidationProblems(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            try
            {
                await next(context);
            }
            catch (BadHttpRequestException e) when (!context.Response.HasStarted)
            {
                if (e.InnerException is JsonException json)
                {
                    await From(PathOf(json), ValidationCodes.InvalidJson, UnreadableJson).ExecuteAsync(context);
                }
                else
                {
                    context.Response.StatusCode = e.StatusCode;
                }
            }
        });

    // "$.definition.trigger" -> "definition.trigger", the spelling the other errors use; "$" -> "body".
    private static string PathOf(JsonException e)
    {
        var path = e.Path?.TrimStart('$').TrimStart('.') ?? "";
        return path == "" ? BodyPath : path;
    }

    // The generator describes ValidationProblem from the framework type, which knows nothing of the extension.
    public static OpenApiOptions AddValidationCodesDocument(this OpenApiOptions options)
    {
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonTypeInfo.Type == typeof(HttpValidationProblemDetails))
            {
                schema.Properties ??= new Dictionary<string, IOpenApiSchema>();
                schema.Properties[CodesExtension] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Object,
                    Description = "Same keys as errors, same order: the stable code of each message "
                        + "(unknown_node_type, missing_field, out_of_range, ...). Never translated.",
                    AdditionalProperties = new OpenApiSchema
                    {
                        Type = JsonSchemaType.Array,
                        Items = new OpenApiSchema { Type = JsonSchemaType.String },
                    },
                };
            }
            return Task.CompletedTask;
        });
        return options;
    }
}

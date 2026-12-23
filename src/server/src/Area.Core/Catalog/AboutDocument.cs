using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Area.Core.Catalog;

// Shape of /about.json, documented in docs/architecture/area.md section 8.
// Names are explicit so the OpenAPI document shows the real (snake_case) keys, and the summaries
// are the schema descriptions of that document.

/// <summary>The body of GET /about.json: who is asking, and what this server offers.</summary>
public sealed record AboutDocument(
    [property: JsonPropertyName("client")] ClientInfo Client,
    [property: JsonPropertyName("server")] ServerInfo Server);

/// <summary>The client that sent the request, as the server sees it: host is its IP address, null when unknown.</summary>
public sealed record ClientInfo(
    [property: JsonPropertyName("host")] string? Host);

/// <summary>
/// The server's side of about.json: its clock in Unix seconds, the version of the document's shape and the
/// catalogue of services.
/// </summary>
public sealed record ServerInfo(
    [property: JsonPropertyName("current_time")] long CurrentTime,
    [property: JsonPropertyName("about_version")] int AboutVersion,
    [property: JsonPropertyName("services")] IReadOnlyList<ServiceDoc> Services);

/// <summary>
/// One service of the catalogue, with its actions (triggers) and its reactions. auth says how the service is
/// reached: none, oauth2 or webhook_url.
/// </summary>
public sealed record ServiceDoc(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("auth")] string Auth,
    [property: JsonPropertyName("actions")] IReadOnlyList<NodeDoc> Actions,
    [property: JsonPropertyName("reactions")] IReadOnlyList<NodeDoc> Reactions);

/// <summary>
/// One action or reaction. type is the id to write in a workflow document, params the JSON Schema of its
/// parameters and outputs the values it publishes. default_poll_interval_seconds is only sent for an action.
/// </summary>
public sealed record NodeDoc(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("default_poll_interval_seconds"),
               JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DefaultPollIntervalSeconds,
    [property: JsonPropertyName("params")] JsonNode Params,
    [property: JsonPropertyName("outputs")] IReadOnlyList<OutputDoc> Outputs);

/// <summary>One value a node publishes. Later nodes read it by its key, as {{ node_id.key }}.</summary>
public sealed record OutputDoc(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string? Description);

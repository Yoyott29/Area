using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Area.Core.Catalog;

// Shape of /about.json, documented in docs/architecture/area.md section 8.
// Names are explicit so the OpenAPI document shows the real (snake_case) keys.

public sealed record AboutDocument(
    [property: JsonPropertyName("client")] ClientInfo Client,
    [property: JsonPropertyName("server")] ServerInfo Server);

public sealed record ClientInfo(
    [property: JsonPropertyName("host")] string? Host);

public sealed record ServerInfo(
    [property: JsonPropertyName("current_time")] long CurrentTime,
    [property: JsonPropertyName("about_version")] int AboutVersion,
    [property: JsonPropertyName("services")] IReadOnlyList<ServiceDoc> Services,
    [property: JsonPropertyName("conditions")] ConditionsDoc Conditions);

public sealed record ConditionsDoc(
    [property: JsonPropertyName("operators")] IReadOnlyList<string> Operators,
    [property: JsonPropertyName("modes")] IReadOnlyList<string> Modes);

public sealed record CredentialFieldDoc(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("secret")] bool Secret,
    [property: JsonPropertyName("placeholder")] string? Placeholder);

public sealed record ServiceDoc(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("display_name")] string DisplayName,
    [property: JsonPropertyName("auth")] string Auth,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("color")] string? Color,
    [property: JsonPropertyName("icon")] string? Icon,
    [property: JsonPropertyName("description")] string? Description,
    [property: JsonPropertyName("auth_help")] string? AuthHelp,
    [property: JsonPropertyName("auth_help_url")] string? AuthHelpUrl,
    [property: JsonPropertyName("credential_fields")] IReadOnlyList<CredentialFieldDoc> CredentialFields,
    [property: JsonPropertyName("connection_service")] string ConnectionService,
    [property: JsonPropertyName("actions")] IReadOnlyList<NodeDoc> Actions,
    [property: JsonPropertyName("reactions")] IReadOnlyList<NodeDoc> Reactions)
{
    /// <summary>Whether a user can connect this service on this server (OAuth provider configured, etc.).</summary>
    [JsonPropertyName("connectable")]
    public bool Connectable { get; init; }
}

public sealed record NodeDoc(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("default_poll_interval_seconds"),
               JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? DefaultPollIntervalSeconds,
    [property: JsonPropertyName("params")] JsonNode Params,
    [property: JsonPropertyName("outputs")] IReadOnlyList<OutputDoc> Outputs);

public sealed record OutputDoc(
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("description")] string? Description);

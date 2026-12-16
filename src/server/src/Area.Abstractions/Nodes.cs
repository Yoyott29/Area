using System.Text.Json;
using System.Text.Json.Nodes;

namespace Area.Abstractions;

public enum NodeKind { Trigger, Reaction }

/// <summary>
/// How a user connects a service. ApiKey and WebhookUrl are pasted by the user on the Services page
/// (PUT /connections/{serviceId}) and stored encrypted like OAuth tokens.
/// </summary>
public enum AuthKind { None, OAuth2, WebhookUrl, ApiKey }

/// <summary>
/// A service (GitHub, Discord, Timer...). Its id prefixes every node type of the service.
/// The init-only properties are catalogue metadata published in about.json for the clients.
/// </summary>
public sealed record ServiceInfo(string Id, string DisplayName, AuthKind Auth)
{
    /// <summary>One of <see cref="ServiceCategories"/>.</summary>
    public string Category { get; init; } = ServiceCategories.Utility;

    /// <summary>Brand colour, "#RRGGBB".</summary>
    public string? Color { get; init; }

    /// <summary>Simple Icons slug (https://simpleicons.org), for example "github".</summary>
    public string? Icon { get; init; }

    /// <summary>One English sentence: what the service is.</summary>
    public string? Description { get; init; }

    /// <summary>For ApiKey / WebhookUrl services: how the user gets the credential (English).</summary>
    public string? AuthHelp { get; init; }

    /// <summary>Page where the user creates the credential.</summary>
    public string? AuthHelpUrl { get; init; }

    /// <summary>
    /// For ApiKey / WebhookUrl services: the values the user pastes. One field: the stored secret is the raw
    /// value. Several fields: the stored secret is a JSON object, read with <see cref="Credentials.Read"/>.
    /// Empty for an ApiKey service means a single "token" field; for WebhookUrl a single "webhook_url" field.
    /// </summary>
    public IReadOnlyList<CredentialField> CredentialFields { get; init; } = [];

    /// <summary>
    /// Id of the service whose stored connection this service's nodes use. Null: its own. The Google
    /// family (google_calendar, google_sheets...) uses the "gmail" connection, the single Google grant.
    /// </summary>
    public string? ConnectionServiceId { get; init; }
}

/// <summary>One value the user pastes to connect an ApiKey / WebhookUrl service.</summary>
/// <param name="Key">snake_case key, for example "api_key".</param>
/// <param name="Label">English label shown in the form.</param>
/// <param name="Secret">Masked input.</param>
public sealed record CredentialField(string Key, string Label, bool Secret = true, string? Placeholder = null);

/// <summary>The fixed list of catalogue categories.</summary>
public static class ServiceCategories
{
    public const string Time = "time";
    public const string Developer = "developer";
    public const string Communication = "communication";
    public const string Productivity = "productivity";
    public const string Social = "social";
    public const string Media = "media";
    public const string Data = "data";
    public const string Finance = "finance";
    public const string Utility = "utility";
    public const string Logic = "logic";
    public const string Google = "google";

    public static readonly string[] All = [Time, Developer, Communication, Productivity, Social, Media, Data, Finance, Utility, Logic, Google];
}

/// <summary>
/// A save-time validation error. Path is the snake_case parameter name ("" for the whole object).
/// Code is one of <see cref="ValidationCodes"/>: stable, never translated, the part a client reacts to.
/// Message is the French sentence shown to the user.
/// </summary>
public sealed record ValidationError(string Path, string Code, string Message);

/// <summary>Common contract of every action and reaction: description and validation. Engine-agnostic.</summary>
public interface INodeType
{
    /// <summary>"service.name", stable, never renamed (stored in workflows).</summary>
    string Type { get; }

    /// <summary>Prefix of <see cref="Type"/>; must match a registered <see cref="ServiceInfo"/>.</summary>
    string ServiceId { get; }

    NodeKind Kind { get; }

    string Description { get; }

    /// <summary>Record describing the parameters; its JSON Schema is published in about.json.</summary>
    Type ParametersType { get; }

    /// <summary>Record describing the published keys (usable as {{ references }}).</summary>
    Type OutputType { get; }

    IReadOnlyList<ValidationError> Validate(JsonElement parameters);
}

/// <summary>An action: polled by the hook scheduler, returns the new events.</summary>
public interface ITriggerNode : INodeType
{
    TimeSpan DefaultPollInterval { get; }

    Task<PollResult> PollAsync(TriggerContext ctx, CancellationToken ct);
}

/// <summary>A reaction: executed by the run worker, returns its output.</summary>
public interface IReactionNode : INodeType
{
    Task<JsonObject> ExecuteAsync(ReactionContext ctx, CancellationToken ct);
}

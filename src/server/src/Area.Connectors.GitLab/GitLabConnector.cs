using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitLab;

/// <summary>
/// The GitLab instance the nodes call. It is the same instance the OAuth provider authorises against, so
/// one setting (GITLAB_BASE_URL) feeds both in docker-compose.yml: a token is never sent to another host.
/// </summary>
public sealed class GitLabOptions
{
    public const string DefaultBaseUrl = "https://gitlab.com";

    /// <param name="baseUrl">Root of the instance, with its path if it has one ("https://git.example.com/gitlab"). Empty or null means <see cref="DefaultBaseUrl"/>.</param>
    public GitLabOptions(string? baseUrl)
    {
        var text = string.IsNullOrWhiteSpace(baseUrl) ? DefaultBaseUrl : baseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https")
            || uri.UserInfo.Length > 0
            || uri.Query.Length > 0
            || uri.Fragment.Length > 0)
        {
            // The value is deliberately not echoed: a misconfigured URL may carry credentials.
            throw new InvalidOperationException("GITLAB_BASE_URL must be an absolute http(s) URL without credentials, query or fragment.");
        }
        BaseUrl = text;
    }

    public string BaseUrl { get; }

    internal string ApiRoot => BaseUrl + "/api/v4";
}

public static class GitLabConnector
{
    /// <summary>Name of the HttpClient the nodes ask the factory for; tests replace its handler.</summary>
    public const string HttpClientName = "gitlab";

    public static IServiceCollection AddGitLabConnector(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton(new GitLabOptions(configuration["GITLAB_BASE_URL"]));
        services.AddHttpClient(HttpClientName);

        // The connection comes from the OAuth layer. Reading issues needs the read_api scope and posting a note
        // needs api, but a connection is one grant per service: the operator picks the scopes of the provider
        // (GITLAB_OAUTH_SCOPES), and a grant without api still serves the trigger. There is no deployment-wide
        // token to fall back on.
        services.AddService(new ServiceInfo("gitlab", "GitLab", AuthKind.OAuth2));
        services.AddNode<NewIssueTrigger>();
        services.AddNode<CommentOnIssueReaction>();
        return services;
    }
}

/// <summary>What a GitLab project reference looks like, as the parameters of both nodes accept it.</summary>
internal static class GitLabProjects
{
    // A numeric project id, or a full path: a namespace, any number of subgroups, then the project. A segment
    // starts with a letter, a digit or '_' (GitLab refuses '-' and '.' there), which also rules out "." and "..".
    public const string Pattern = @"^(\d{1,18}|[A-Za-z0-9_][A-Za-z0-9_.-]*(/[A-Za-z0-9_][A-Za-z0-9_.-]*)+)$";

    public const string Message =
        "Le champ {0} doit être l'identifiant numérique d'un projet GitLab ou son chemin complet, par exemple groupe/projet "
        + "ou groupe/sous-groupe/projet.";
}

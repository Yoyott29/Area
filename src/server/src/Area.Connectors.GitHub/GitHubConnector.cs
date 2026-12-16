using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub;

/// <summary>Token the server uses to call the GitHub API. Null: calls are unauthenticated (60 per hour).</summary>
public sealed record GitHubOptions(string? Token);

public static class GitHubConnector
{
    /// <summary>Name of the HttpClient the nodes ask the factory for; tests replace its handler.</summary>
    public const string HttpClientName = "github";

    public static IServiceCollection AddGitHubConnector(this IServiceCollection services, IConfiguration configuration)
    {
        var token = configuration["GITHUB_TOKEN"];
        services.AddSingleton(new GitHubOptions(string.IsNullOrWhiteSpace(token) ? null : token.Trim()));
        services.AddHttpClient(HttpClientName);
        services.AddService(new ServiceInfo("github", "GitHub", AuthKind.ApiKey)
        {
            Category = ServiceCategories.Developer,
            Color = "#181717",
            Icon = "github",
            Description = "Hébergement de code et gestion de projets : issues, pull requests, versions et étoiles de vos dépôts.",
            AuthHelp = "Sur GitHub : Settings > Developer settings > Personal access tokens, créez un token (classic avec le scope repo, ou fine-grained avec accès en lecture/écriture aux issues), puis collez-le ici.",
            AuthHelpUrl = "https://github.com/settings/tokens",
            CredentialFields = [new CredentialField("token", "Personal access token", true, "ghp_...")],
        });
        services.AddNode<NewIssueTrigger>();
        services.AddNode<NewPullRequestTrigger>();
        services.AddNode<NewReleaseTrigger>();
        services.AddNode<NewStarTrigger>();
        services.AddNode<NewCommitTrigger>();
        services.AddNode<NewForkTrigger>();
        services.AddNode<CommentIssueReaction>();
        services.AddNode<CreateIssueReaction>();
        services.AddNode<AddLabelReaction>();
        services.AddNode<CloseIssueReaction>();
        return services;
    }
}

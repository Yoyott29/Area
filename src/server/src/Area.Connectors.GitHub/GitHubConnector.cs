using Area.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Connectors.GitHub;

/// <summary>GITHUB_TOKEN, the deployment's token, used for a user who has not connected GitHub. Null: those calls
/// are unauthenticated (60 per hour).</summary>
public sealed record GitHubOptions(string? Token);

public static class GitHubConnector
{
    /// <summary>Name of the HttpClient the nodes ask the factory for; tests replace its handler.</summary>
    public const string HttpClientName = "github";

    public static IServiceCollection AddGitHubConnector(this IServiceCollection services, IConfiguration configuration)
    {
        var token = configuration["GITHUB_TOKEN"];
        var options = new GitHubOptions(string.IsNullOrWhiteSpace(token) ? null : token.Trim());
        services.AddSingleton(options);
        services.AddHttpClient(HttpClientName);
        services.AddService(new ServiceInfo("github", "GitHub", AuthKind.OAuth2));
        if (options.Token is not null)
        {
            services.AddDeploymentCredential("github");
        }
        services.AddNode<NewIssueTrigger>();
        services.AddNode<NewPullRequestTrigger>();
        services.AddNode<CommentIssueReaction>();
        return services;
    }
}

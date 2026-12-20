using System.Net.Http.Headers;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

internal enum GitHubCredentialSource { UserGrant, DeploymentToken, Anonymous }

/// <summary>The token a GitHub call carries and where it came from. Only the source ever reaches a message.</summary>
internal sealed record GitHubCredential(string? Token, GitHubCredentialSource Source)
{
    /// <summary>
    /// The account the user connected on the Services page first. GITHUB_TOKEN, or no token at all, only
    /// when the user has no GitHub grant: a grant that exists but cannot be used (to reconnect, refused,
    /// provider down) stops the step instead of calling GitHub under another identity.
    /// </summary>
    public static async Task<GitHubCredential> ResolveAsync(
        IConnectionAccessor? connection, GitHubOptions options, CancellationToken ct)
    {
        if (connection is not null)
        {
            try
            {
                var token = await connection.GetAccessTokenAsync(ct);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    return new GitHubCredential(token, GitHubCredentialSource.UserGrant);
                }
            }
            catch (PermanentNodeException e) when (e.Code == "not_connected")
            {
                // No grant: the deployment's path, as before per-user connections existed.
            }
        }
        return options.Token is { } deployment
            ? new GitHubCredential(deployment, GitHubCredentialSource.DeploymentToken)
            : new GitHubCredential(null, GitHubCredentialSource.Anonymous);
    }

    public void Authorize(HttpRequestMessage request)
    {
        if (Token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        }
    }

    /// <summary>The refusal of this token, worded for the run history, with the path that was used.</summary>
    public PermanentNodeException Unauthorized() => new("github_unauthorized", Source switch
    {
        GitHubCredentialSource.UserGrant =>
            "GitHub a refusé le jeton de votre compte GitHub connecté : reconnectez GitHub depuis la page Services.",
        GitHubCredentialSource.DeploymentToken =>
            "GitHub a refusé le jeton du déploiement (GITHUB_TOKEN) : connectez votre compte GitHub ou remplacez ce jeton.",
        _ => "GitHub exige un jeton : connectez votre compte GitHub depuis la page Services.",
    });
}

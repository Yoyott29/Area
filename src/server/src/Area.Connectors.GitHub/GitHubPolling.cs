using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.GitHub;

/// <summary>What the GitHub triggers share: the list request, its error mapping and the id cursor.</summary>
internal static class GitHubPolling
{
    /// <summary>GETs a list from the repository's REST API with the server token.</summary>
    /// <param name="what">Plural name of the items, for the error messages ("issues").</param>
    public static async Task<List<T>> FetchAsync<T>(
        IHttpClientFactory httpClients, GitHubOptions options, string owner, string repo, string pathAndQuery, string what, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(repo)}/{pathAndQuery}";
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        request.Headers.UserAgent.ParseAdd("area-server");
        if (options.Token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Token);
        }

        try
        {
            using var response = await httpClients.CreateClient(GitHubConnector.HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Failure(response, owner, repo);
            }

            return await response.Content.ReadFromJsonAsync<List<T>>(GitHubJson.Options, ct) ?? [];
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"GitHub is unreachable: {e.Message}");
        }
        catch (JsonException)
        {
            throw new TransientNodeException($"GitHub answered with a body that is not the expected list of {what}.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException("GitHub did not answer in time.");
        }
    }

    /// <summary>
    /// The items to fire for, oldest first, and the cursor to store. The cursor is the highest id seen.
    /// GitHub ids only grow, so "id above the cursor" means "created since the last poll", and a restart
    /// does not replay old items. The first poll (no cursor) only stores where the repository stands:
    /// an item created before the workflow existed was not asked about, so nothing fires for it. An
    /// empty repository stores 0, and every item created from then on fires exactly once.
    /// </summary>
    public static (List<T> Fresh, JsonElement Cursor) Advance<T>(List<T> items, Func<T, long> id, JsonElement? stored)
    {
        long? cursor = stored is { ValueKind: JsonValueKind.Number } number && number.TryGetInt64(out var seen) ? seen : null;
        var fresh = items.OrderBy(id).Where(i => id(i) > (cursor ?? 0)).ToList();

        if (cursor is null)
        {
            fresh = [];
            cursor = items.Count > 0 ? items.Max(id) : 0;
        }
        else if (fresh.Count > 0)
        {
            cursor = id(fresh[^1]);
        }

        return (fresh, JsonSerializer.SerializeToElement(cursor.Value));
    }

    private static Exception Failure(HttpResponseMessage response, string owner, string repo)
    {
        var status = (int)response.StatusCode;
        var rateLimited = response.StatusCode == HttpStatusCode.TooManyRequests
            || response.Headers.RetryAfter is not null
            || response.Headers.TryGetValues("X-RateLimit-Remaining", out var left) && left.Contains("0");
        if (rateLimited)
        {
            return new TransientNodeException($"GitHub asked to slow down (HTTP {status}).", response.Headers.RetryAfter?.Delta);
        }

        // A repository that is missing, moved away or private for this token never gets better on retry.
        return response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden or HttpStatusCode.Gone
            ? new PermanentNodeException("repository_unavailable", $"GitHub repository {owner}/{repo} does not exist or is private (HTTP {status}).")
            : new TransientNodeException($"GitHub answered HTTP {status}.");
    }
}

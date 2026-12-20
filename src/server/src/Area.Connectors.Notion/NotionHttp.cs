using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Area.Abstractions;

namespace Area.Connectors.Notion;

/// <summary>
/// The Notion REST calls both nodes share: the token, the request itself, and the mapping of every
/// failure to <see cref="PermanentNodeException"/> or <see cref="TransientNodeException"/>, because the
/// engine retries only the transient ones.
/// </summary>
internal sealed class NotionHttp(IHttpClientFactory httpFactory)
{
    private const string BaseUrl = "https://api.notion.com/v1/";

    private const string ApiVersion = "2022-06-28";

    // Notion answers and expects snake_case, like the node parameters, but is read leniently.
    private static readonly JsonSerializerOptions NotionJson = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>
    /// The user's stored Notion connection. Its own failures pass through untouched: not_connected and
    /// reconnect_required are permanent, a provider that is down is transient, and the engine already
    /// tells them apart.
    /// </summary>
    public static async Task<string> ResolveTokenAsync(IConnectionAccessor connection, CancellationToken ct)
    {
        var token = await connection.GetAccessTokenAsync(ct);
        return string.IsNullOrWhiteSpace(token)
            ? throw new PermanentNodeException("not_connected", "No Notion account is connected.")
            : token;
    }

    /// <summary>The newest-edited pages of a database; one call, at most <paramref name="pageSize"/> pages.</summary>
    public Task<NotionList> QueryDatabaseAsync(string databaseId, int pageSize, string token, CancellationToken ct) =>
        SendAsync<NotionList>(
            $"databases/{Uri.EscapeDataString(databaseId)}/query",
            new
            {
                sorts = new[] { new { timestamp = "last_edited_time", order = "descending" } },
                page_size = pageSize,
            },
            $"database {databaseId}",
            token,
            list => list.Results is not null,
            ct);

    /// <param name="subject">What a 404 is about, worded for the message: "database ..." or "page ...".</param>
    public Task<NotionPage> CreatePageAsync(object body, string subject, string token, CancellationToken ct) =>
        SendAsync<NotionPage>("pages", body, subject, token, page => !string.IsNullOrEmpty(page.Id), ct);

    private async Task<T> SendAsync<T>(
        string path, object body, string subject, string token, Func<T, bool> wellFormed, CancellationToken ct)
        where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BaseUrl + path)
        {
            Content = JsonContent.Create(body, options: NotionJson),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Add("Notion-Version", ApiVersion);
        try
        {
            using var response = await httpFactory.CreateClient(NotionConnector.HttpClientName).SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                throw Classify(response, text, subject);
            }

            T? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<T>(text, NotionJson);
            }
            catch (JsonException)
            {
                parsed = null;
            }
            return parsed is not null && wellFormed(parsed)
                ? parsed
                : throw new TransientNodeException($"Notion answered something that is not the expected JSON: {Shorten(text)}");
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"Notion could not be reached: {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient's own timeout, not the engine stopping us: worth another try.
            throw new TransientNodeException("Notion did not answer in time.");
        }
    }

    private static Exception Classify(HttpResponseMessage response, string body, string subject)
    {
        var status = (int)response.StatusCode;
        var error = ReadError(body);
        var detail = $"Notion answered {status}{(error.Code is null ? "" : " " + error.Code)}: {error.Message ?? Shorten(body)}";

        // The user must act on these three, and retrying changes nothing. A 401 is Notion refusing the stored
        // token, and Notion issues no refresh token, so connecting Notion again is the only way out.
        return status switch
        {
            401 => new PermanentNodeException(
                "notion_unauthorized", $"{detail} Connect Notion again from the Services page."),
            403 => new PermanentNodeException(
                "notion_forbidden", $"{detail} The connected account has no access to this content."),
            404 => new PermanentNodeException(
                "notion_not_found", $"Notion does not know the {subject}, or it is not shared with the connected account. {detail}"),
            429 => new TransientNodeException(detail, RetryAfter(response)),
            // A conflict means the write collided with another one, so the same request can succeed later.
            408 or 409 => new TransientNodeException(detail),
            >= 500 => new TransientNodeException(detail),
            >= 400 => new PermanentNodeException("notion_rejected", detail),
            _ => new TransientNodeException(detail),
        };
    }

    // {"object":"error","status":...,"code":"...","message":"..."}; anything else is shown as received.
    private static (string? Code, string? Message) ReadError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }
            return (Text(document.RootElement, "code"), Text(document.RootElement, "message"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimeSpan? RetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } when date > DateTimeOffset.UtcNow => date - DateTimeOffset.UtcNow,
            _ => null,
        };

    // Notion error bodies are small JSON documents; the cap only keeps a broken proxy page out of the history.
    private static string Shorten(string body) => body.Length <= 300 ? body : body[..300] + "...";
}

internal sealed record NotionList(IReadOnlyList<NotionPage>? Results);

internal sealed record NotionPage(
    string? Id,
    string? Url,
    string? LastEditedTime,
    bool Archived,
    NotionParent? Parent,
    IReadOnlyDictionary<string, NotionProperty>? Properties);

internal sealed record NotionParent(string? DatabaseId);

internal sealed record NotionProperty(string? Type, IReadOnlyList<NotionRichText>? Title);

internal sealed record NotionRichText(string? PlainText);

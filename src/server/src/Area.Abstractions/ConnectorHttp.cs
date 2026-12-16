using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Area.Abstractions;

/// <summary>
/// Shared HTTP plumbing for connectors: one call, the usual error mapping (5xx / 429 / network / timeout
/// are transient, other 4xx are permanent), JSON in and out. Error messages never carry the URL, which
/// may hold a token.
/// </summary>
public static class ConnectorHttp
{
    /// <summary>The User-Agent sent by every connector (Reddit, GitHub and others refuse requests without one).</summary>
    public const string UserAgent = "AREA-automation/1.0 (+https://github.com/area)";

    public static async Task<JsonElement> GetJsonAsync(HttpClient http, string url, CancellationToken ct,
        Action<HttpRequestMessage>? configure = null, string service = "The service")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        configure?.Invoke(request);
        return await SendJsonAsync(http, request, ct, service);
    }

    public static async Task<string> GetStringAsync(HttpClient http, string url, CancellationToken ct,
        Action<HttpRequestMessage>? configure = null, string service = "The service")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        configure?.Invoke(request);
        using var response = await SendAsync(http, request, ct, service);
        return await ReadTextAsync(response, ct);
    }

    /// <summary>Sends a JSON body (any object, serialized as-is with web defaults) and returns the JSON answer (or an empty object).</summary>
    public static async Task<JsonElement> SendJsonAsync(HttpClient http, HttpMethod method, string url, object? body,
        CancellationToken ct, Action<HttpRequestMessage>? configure = null, string service = "The service")
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
        {
            request.Content = new StringContent(
                body is JsonElement element ? element.GetRawText() : JsonSerializer.Serialize(body, WebJson),
                System.Text.Encoding.UTF8, "application/json");
        }
        configure?.Invoke(request);
        return await SendJsonAsync(http, request, ct, service);
    }

    public static async Task<JsonElement> SendJsonAsync(HttpClient http, HttpRequestMessage request, CancellationToken ct, string service = "The service")
    {
        using var response = await SendAsync(http, request, ct, service);
        var text = await ReadTextAsync(response, ct);
        if (string.IsNullOrWhiteSpace(text))
        {
            return EmptyObject;
        }
        try
        {
            return JsonDocument.Parse(text).RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new TransientNodeException($"{service} answered something that is not JSON.");
        }
    }

    /// <summary>Sends the request and returns a successful response; throws the right node exception otherwise.</summary>
    public static async Task<HttpResponseMessage> SendAsync(HttpClient http, HttpRequestMessage request, CancellationToken ct, string service = "The service")
    {
        if (!request.Headers.UserAgent.Any())
        {
            request.Headers.UserAgent.ParseAdd(UserAgent);
        }
        if (request.Headers.Accept.Count == 0)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*", 0.8));
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (HttpRequestException e)
        {
            throw new TransientNodeException($"{service} is unreachable: {e.Message}");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TransientNodeException($"{service} did not answer in time.");
        }

        if (response.IsSuccessStatusCode)
        {
            return response;
        }

        var status = (int)response.StatusCode;
        string detail;
        try
        {
            detail = await response.Content.ReadAsStringAsync(ct);
            if (detail.Length > 300)
            {
                detail = detail[..300] + "…";
            }
        }
        catch
        {
            detail = "";
        }
        var retryAfter = response.Headers.RetryAfter?.Delta;
        response.Dispose();

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            throw new TransientNodeException($"{service} asked to slow down (HTTP 429).", retryAfter);
        }
        if (status >= 500)
        {
            throw new TransientNodeException($"{service} answered HTTP {status}.");
        }
        // GitHub (and others) answer 403 when a rate limit is spent: that one is worth retrying.
        var rateLimited = response.StatusCode == HttpStatusCode.Forbidden
            && ((response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.FirstOrDefault() == "0")
                || retryAfter is not null
                || detail.Contains("rate limit", StringComparison.OrdinalIgnoreCase));
        if (rateLimited)
        {
            throw new TransientNodeException($"{service} rate limit reached (HTTP 403).", retryAfter);
        }
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new PermanentNodeException("access_denied", $"{service} refused the credentials (HTTP {status}): reconnect the service. {detail}".Trim());
        }
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            throw new PermanentNodeException("not_found", $"{service} found nothing at this address (HTTP 404): check the parameters. {detail}".Trim());
        }
        throw new PermanentNodeException("request_rejected", $"{service} rejected the request (HTTP {status}). {detail}".Trim());
    }

    /// <summary>Body as UTF-8 text, ignoring a bogus charset header (some APIs send one .NET refuses).</summary>
    public static async Task<string> ReadTextAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (InvalidOperationException)
        {
            return System.Text.Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(ct));
        }
    }

    /// <summary>Adds "Authorization: Bearer token".</summary>
    public static Action<HttpRequestMessage> Bearer(string token) =>
        r => r.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

    public static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public static JsonElement EmptyObject { get; } = JsonDocument.Parse("{}").RootElement.Clone();

    /// <summary>Optional string property of a JSON object ("" when absent or null).</summary>
    public static string Str(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString() ?? "",
                JsonValueKind.Null or JsonValueKind.Undefined => "",
                _ => v.GetRawText(),
            }
            : "";

    /// <summary>Optional number property (0 when absent or not a number).</summary>
    public static double Num(this JsonElement e, string name) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v)
            ? v.ValueKind == JsonValueKind.Number ? v.GetDouble()
                : v.ValueKind == JsonValueKind.String && double.TryParse(v.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0
            : 0;
}

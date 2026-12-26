using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Area.Api.Tests;

/// <summary>
/// The limit on the authentication endpoints, through the real pipeline on a real database: it trips after
/// the configured number of requests, per address and per endpoint, answers with the usual problem body and
/// a Retry-After, and leaves every other route alone. Each test builds its own host, so none inherits the
/// counters of another. The test server has no client address: without X-Forwarded-For every request here
/// comes from the same one.
/// </summary>
[Trait("Category", "Integration")]
public sealed class AuthRateLimitTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const int Limit = 3;

    private const string Login = """{"email":"nobody@example.com","password":"correct-horse"}""";

    private const string BadRegistration = """{"email":"not-an-email","password":"short"}""";

    private WebApplicationFactory<Program> Host(bool trustForwardedFor = false, int windowSeconds = 60) =>
        api.Factory.WithWebHostBuilder(host => host
            .UseSetting(AuthRateLimiting.PermitLimitKey, Limit.ToString(CultureInfo.InvariantCulture))
            .UseSetting(AuthRateLimiting.WindowSecondsKey, windowSeconds.ToString(CultureInfo.InvariantCulture))
            .UseSetting(AuthRateLimiting.TrustForwardedForKey, trustForwardedFor ? "true" : "false"));

    // Requests the handlers answer with a 4xx after at most one read: nothing is created.
    private static Task<HttpResponseMessage> Send(
        HttpClient client, string method, string path, string? body = null, string? forwardedFor = null)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        if (forwardedFor is not null)
        {
            request.Headers.Add("X-Forwarded-For", forwardedFor);
        }
        return client.SendAsync(request);
    }

    private static Task<HttpResponseMessage> TryLogin(HttpClient client, string? forwardedFor = null) =>
        Send(client, "POST", "/auth/login", Login, forwardedFor);

    [Theory]
    [InlineData("POST", "/auth/login", Login)]
    [InlineData("POST", "/auth/register", BadRegistration)]
    // Public and it sends a mail on every call, so the same budget as register applies to it.
    [InlineData("POST", "/auth/confirm/resend", """{"email":"nobody@example.com"}""")]
    [InlineData("POST", "/auth/oidc/token", """{"code":"unknown","state":"unknown"}""")]
    [InlineData("GET", "/auth/oidc/nope/start", null)]
    [InlineData("GET", "/auth/oidc/callback?error=access_denied", null)]
    public async Task Each_authentication_endpoint_is_refused_after_the_configured_number_of_requests(
        string method, string path, string? body)
    {
        using var host = Host();
        var client = host.CreateClient();

        for (var attempt = 1; attempt <= Limit; attempt++)
        {
            var allowed = await Send(client, method, path, body);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }
        var refused = await Send(client, method, path, body);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
    }

    [Fact]
    public async Task A_refused_request_carries_the_problem_body_the_code_and_a_retry_after()
    {
        using var host = Host(windowSeconds: 60);
        var client = host.CreateClient();
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await TryLogin(client);
        }

        var refused = await TryLogin(client);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("application/problem+json", refused.Content.Headers.ContentType?.MediaType);
        var body = JsonNode.Parse(await refused.Content.ReadAsStringAsync())!;
        // "code" is the extension the other rejections of the service use (login_provider_unknown, ...).
        Assert.Equal("rate_limited", (string?)body["code"]);
        Assert.Equal(429, (int?)body["status"]);
        Assert.True(refused.Headers.TryGetValues("Retry-After", out var values), "Retry-After is missing");
        var seconds = int.Parse(Assert.Single(values), CultureInfo.InvariantCulture);
        Assert.InRange(seconds, 1, 60);
        // The text tells the same number of seconds the header does.
        Assert.Contains($"{seconds} seconds", (string?)body["detail"]);
    }

    [Fact]
    public async Task The_web_client_can_read_the_refusal_and_its_retry_after_across_origins()
    {
        const string origin = "http://localhost:8081";
        using var host = Host().WithWebHostBuilder(h => h.UseSetting(Cors.AllowedOriginsKey, origin));
        var client = host.CreateClient();
        async Task<HttpResponseMessage> LoginFromTheWebClient()
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
            {
                Content = new StringContent(Login, Encoding.UTF8, "application/json"),
            };
            request.Headers.Add("Origin", origin);
            return await client.SendAsync(request);
        }
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await LoginFromTheWebClient();
        }

        var refused = await LoginFromTheWebClient();

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(origin, Assert.Single(refused.Headers.GetValues("Access-Control-Allow-Origin")));
        Assert.Contains("Retry-After", Assert.Single(refused.Headers.GetValues("Access-Control-Expose-Headers")));
    }

    [Fact]
    public async Task Another_client_address_is_not_affected_when_the_proxy_header_is_trusted()
    {
        using var host = Host(trustForwardedFor: true);
        var client = host.CreateClient();
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await TryLogin(client, forwardedFor: "203.0.113.10");
        }

        var first = await TryLogin(client, forwardedFor: "203.0.113.10");
        var other = await TryLogin(client, forwardedFor: "203.0.113.11");

        Assert.Equal(HttpStatusCode.TooManyRequests, first.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, other.StatusCode);
    }

    [Fact]
    public async Task By_default_a_client_cannot_escape_the_limit_by_writing_its_own_forwarded_address()
    {
        using var host = Host(trustForwardedFor: false);
        var client = host.CreateClient();
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await TryLogin(client, forwardedFor: $"198.51.100.{attempt}");
        }

        var spoofed = await TryLogin(client, forwardedFor: "198.51.100.200");

        Assert.Equal(HttpStatusCode.TooManyRequests, spoofed.StatusCode);
    }

    [Fact]
    public async Task With_the_proxy_header_trusted_only_the_entry_the_proxy_appended_counts()
    {
        using var host = Host(trustForwardedFor: true);
        var client = host.CreateClient();
        // The client writes the left-hand entries; the proxy appends the address it saw, last.
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await TryLogin(client, forwardedFor: $"192.0.2.{attempt}, 203.0.113.50");
        }

        var sameClient = await TryLogin(client, forwardedFor: "192.0.2.99, 203.0.113.50");
        var otherClient = await TryLogin(client, forwardedFor: "192.0.2.99, 203.0.113.51");

        Assert.Equal(HttpStatusCode.TooManyRequests, sameClient.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, otherClient.StatusCode);
    }

    [Fact]
    public async Task Each_endpoint_has_its_own_budget()
    {
        using var host = Host();
        var client = host.CreateClient();
        for (var attempt = 0; attempt <= Limit; attempt++)
        {
            await TryLogin(client);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await TryLogin(client)).StatusCode);

        var register = await Send(client, "POST", "/auth/register", BadRegistration);

        Assert.Equal(HttpStatusCode.BadRequest, register.StatusCode);
    }

    [Fact]
    public async Task The_other_routes_are_never_limited()
    {
        using var host = Host();
        var client = host.CreateClient();
        for (var attempt = 0; attempt <= Limit; attempt++)
        {
            await TryLogin(client);
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await TryLogin(client)).StatusCode);

        // Well past the limit of the authentication endpoints, from the same address.
        for (var attempt = 0; attempt < Limit * 4; attempt++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/about.json")).StatusCode);
            Assert.NotEqual(HttpStatusCode.TooManyRequests, (await client.GetAsync("/health")).StatusCode);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/areas")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/auth/oidc/providers")).StatusCode);
        }
    }

    [Fact]
    public async Task The_budget_comes_back_when_the_window_ends()
    {
        const int window = 2;
        using var host = Host(trustForwardedFor: true, windowSeconds: window);
        var client = host.CreateClient();
        // The first login pays for JIT and the first database connection: spend that on another address, so
        // the window of the address under test does not end while a request is still being answered.
        await TryLogin(client, forwardedFor: "192.0.2.1");
        for (var attempt = 0; attempt < Limit; attempt++)
        {
            await TryLogin(client, forwardedFor: "192.0.2.2");
        }
        Assert.Equal(HttpStatusCode.TooManyRequests, (await TryLogin(client, forwardedFor: "192.0.2.2")).StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(window + 0.5));

        Assert.Equal(HttpStatusCode.Unauthorized, (await TryLogin(client, forwardedFor: "192.0.2.2")).StatusCode);
    }

    [Fact]
    public async Task Blank_settings_give_ten_requests_per_minute_which_is_what_docker_compose_passes_by_default()
    {
        using var host = api.Factory.WithWebHostBuilder(h => h
            .UseSetting(AuthRateLimiting.PermitLimitKey, "")
            .UseSetting(AuthRateLimiting.WindowSecondsKey, ""));
        var client = host.CreateClient();

        for (var attempt = 1; attempt <= 10; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await TryLogin(client)).StatusCode);
        }
        var refused = await TryLogin(client);

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.True(refused.Headers.Contains("Retry-After"));
    }

    [Fact]
    public void A_limit_that_cannot_be_used_stops_the_start_and_names_the_setting()
    {
        using var host = api.Factory.WithWebHostBuilder(h => h.UseSetting(AuthRateLimiting.PermitLimitKey, "0"));

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains(AuthRateLimiting.PermitLimitKey, Messages(error));
    }

    // The start fails inside the host builder, which can wrap the cause: read the whole chain.
    internal static string Messages(Exception error)
    {
        var all = new List<string>();
        var pending = new Stack<Exception>();
        pending.Push(error);
        while (pending.TryPop(out var next))
        {
            all.Add(next.Message);
            if (next is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions)
                {
                    pending.Push(inner);
                }
            }
            else if (next.InnerException is { } cause)
            {
                pending.Push(cause);
            }
        }
        return string.Join(" | ", all);
    }
}

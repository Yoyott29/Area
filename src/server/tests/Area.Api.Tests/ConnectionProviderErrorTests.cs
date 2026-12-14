using System.Net;
using System.Text;

namespace Area.Api.Tests;

/// <summary>What /connections/callback does when the provider fails: clean errors, nothing stored.</summary>
[Trait("Category", "Integration")]
public sealed class ConnectionProviderErrorTests(ApiDatabaseFixture api)
    : IClassFixture<ApiDatabaseFixture>, IAsyncLifetime
{
    private readonly OAuthTestHost _host = new(api);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync() => await _host.Factory.DisposeAsync();

    [Theory]
    [InlineData(400, """{"error":"invalid_grant"}""", HttpStatusCode.BadRequest, "invalid_grant")]
    [InlineData(200, """{"error":"invalid_grant"}""", HttpStatusCode.BadRequest, "invalid_grant")]
    [InlineData(401, """{"error":"invalid_client"}""", HttpStatusCode.BadGateway, "provider_rejected")]
    [InlineData(400, "not json at all", HttpStatusCode.BadGateway, "provider_rejected")]
    [InlineData(200, """{"token_type":"bearer"}""", HttpStatusCode.BadGateway, "provider_rejected")]
    [InlineData(200, """{"access_token":"","refresh_token":"x"}""", HttpStatusCode.BadGateway, "provider_rejected")]
    [InlineData(500, """{"error":"invalid_grant"}""", HttpStatusCode.ServiceUnavailable, "provider_unavailable")]
    [InlineData(429, "", HttpStatusCode.ServiceUnavailable, "provider_unavailable")]
    public async Task A_provider_failure_gives_a_clean_error_and_never_stores_an_empty_token(
        int providerStatus, string providerBody, HttpStatusCode status, string code)
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");
        _host.Provider.OnToken = _ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)providerStatus)
        {
            Content = new StringContent(providerBody, Encoding.UTF8, "application/json"),
        });

        var response = await _host.CallbackAsync($"code=c&state={state}");

        await OAuthTestHost.AssertProblem(response, status, code);
        await _host.AssertNothingStoredAsync(userId, state);
    }

    [Fact]
    public async Task An_unreachable_provider_is_a_transient_503()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");
        _host.Provider.OnToken = _ => throw new HttpRequestException("connection refused");

        var response = await _host.CallbackAsync($"code=c&state={state}");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.ServiceUnavailable, "provider_unavailable");
        await _host.AssertNothingStoredAsync(userId, state);
    }

    [Fact]
    public async Task A_failing_userinfo_stores_nothing_either()
    {
        var (client, userId) = await _host.LoggedInAsync();
        var (state, _) = await OAuthTestHost.StartAsync(client, "fake");
        _host.Provider.OnUserInfo = _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway));

        var response = await _host.CallbackAsync($"code=c&state={state}");

        await OAuthTestHost.AssertProblem(response, HttpStatusCode.ServiceUnavailable, "provider_unavailable");
        await _host.AssertNothingStoredAsync(userId, state);
    }
}

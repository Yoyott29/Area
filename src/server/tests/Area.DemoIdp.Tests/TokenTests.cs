using System.Net;
using System.Text.Json;

namespace Area.DemoIdp.Tests;

/// <summary>POST /token and GET /userinfo: the API half of the flow, the part OAuthTokenClient talks to.</summary>
public sealed class TokenTests : IDisposable
{
    private readonly IdpHost _idp = new();

    public void Dispose() => _idp.Dispose();

    [Fact]
    public async Task A_code_with_the_right_verifier_is_traded_for_the_shape_the_client_reads()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        var response = await _idp.ExchangeAsync(code, verifier);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await IdpHost.JsonAsync(response);
        // access_token and refresh_token are JSON strings, expires_in a number: OAuthTokenClient rejects less.
        Assert.Equal(JsonValueKind.String, body["access_token"]!.GetValueKind());
        Assert.Equal(JsonValueKind.String, body["refresh_token"]!.GetValueKind());
        Assert.Equal(JsonValueKind.Number, body["expires_in"]!.GetValueKind());
        Assert.Equal(3600, (int)body["expires_in"]!);
        Assert.Equal("Bearer", (string?)body["token_type"]);
        Assert.Equal("demo.read", (string?)body["scope"]);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
    }

    [Fact]
    public async Task A_wrong_verifier_is_invalid_grant_and_burns_the_code()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        var wrong = await _idp.ExchangeAsync(code, IdpHost.NewVerifier());
        var right = await _idp.ExchangeAsync(code, verifier);

        await AssertErrorAsync(wrong, "invalid_grant");
        await AssertErrorAsync(right, "invalid_grant");
    }

    [Fact]
    public async Task A_verifier_that_is_not_a_valid_pkce_verifier_is_invalid_grant()
    {
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf("short"));

        await AssertErrorAsync(await _idp.ExchangeAsync(code, "short"), "invalid_grant");
    }

    [Fact]
    public async Task A_replayed_code_is_invalid_grant()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        Assert.Equal(HttpStatusCode.OK, (await _idp.ExchangeAsync(code, verifier)).StatusCode);
        var replay = await _idp.ExchangeAsync(code, verifier);

        await AssertErrorAsync(replay, "invalid_grant");
    }

    [Fact]
    public async Task Two_exchanges_racing_on_one_code_give_exactly_one_token()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => _idp.ExchangeAsync(code, verifier)));

        Assert.Single(answers, a => a.StatusCode == HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_code_expires_after_sixty_seconds()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));
        _idp.Clock.Advance(TimeSpan.FromSeconds(61));

        await AssertErrorAsync(await _idp.ExchangeAsync(code, verifier), "invalid_grant");
    }

    [Fact]
    public async Task A_code_is_still_good_just_before_sixty_seconds()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));
        _idp.Clock.Advance(TimeSpan.FromSeconds(59));

        Assert.Equal(HttpStatusCode.OK, (await _idp.ExchangeAsync(code, verifier)).StatusCode);
    }

    [Fact]
    public async Task A_code_is_bound_to_its_redirect_uri()
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        var response = await _idp.ExchangeAsync(code, verifier, redirectUri: IdpHost.OtherRedirectUri);

        await AssertErrorAsync(response, "invalid_grant");
    }

    [Fact]
    public async Task A_code_that_was_never_issued_is_invalid_grant()
    {
        await AssertErrorAsync(await _idp.ExchangeAsync("never-issued", IdpHost.NewVerifier()), "invalid_grant");
    }

    [Theory]
    [InlineData("someone-else", IdpHost.ClientSecret)]
    [InlineData(IdpHost.ClientId, "wrong-secret")]
    [InlineData(IdpHost.ClientId, "")]
    public async Task Wrong_client_credentials_are_invalid_client_and_leave_the_code_usable(
        string clientId, string clientSecret)
    {
        var verifier = IdpHost.NewVerifier();
        var code = await _idp.ApprovedCodeAsync(IdpHost.ChallengeOf(verifier));

        var refused = await _idp.ExchangeAsync(code, verifier, clientId: clientId, clientSecret: clientSecret);
        var accepted = await _idp.ExchangeAsync(code, verifier);

        await AssertErrorAsync(refused, "invalid_client");
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    [Fact]
    public async Task An_unknown_grant_type_is_refused()
    {
        var response = await _idp.TokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = IdpHost.ClientId,
            ["client_secret"] = IdpHost.ClientSecret,
        });

        await AssertErrorAsync(response, "unsupported_grant_type");
    }

    [Fact]
    public async Task Userinfo_names_the_demo_account_for_a_token_this_process_issued()
    {
        var tokens = await _idp.TokensAsync();

        var response = await _idp.UserInfoAsync((string?)tokens["access_token"]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await IdpHost.JsonAsync(response);
        Assert.Equal("demo.user@example.test", (string?)body["email"]);
        Assert.Equal("Demo User", (string?)body["name"]);
        Assert.False(string.IsNullOrEmpty((string?)body["sub"]));
    }

    [Theory]
    [InlineData("never-issued")]
    [InlineData(null)]
    public async Task Userinfo_refuses_a_token_that_was_never_issued_and_a_missing_one(string? token)
    {
        var response = await _idp.UserInfoAsync(token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("invalid_token", (string?)(await IdpHost.JsonAsync(response))["error"]);
    }

    [Fact]
    public async Task Userinfo_refuses_an_expired_access_token()
    {
        var tokens = await _idp.TokensAsync();
        _idp.Clock.Advance(TimeSpan.FromSeconds(3601));

        var response = await _idp.UserInfoAsync((string?)tokens["access_token"]);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_refresh_token_gives_a_new_access_token_for_the_same_account()
    {
        var tokens = await _idp.TokensAsync();

        var response = await _idp.RefreshAsync((string)tokens["refresh_token"]!);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await IdpHost.JsonAsync(response);
        var access = (string)refreshed["access_token"]!;
        Assert.NotEqual((string?)tokens["access_token"], access);
        Assert.Equal(JsonValueKind.Number, refreshed["expires_in"]!.GetValueKind());
        var info = await IdpHost.JsonAsync(await _idp.UserInfoAsync(access));
        Assert.Equal("demo.user@example.test", (string?)info["email"]);
    }

    [Fact]
    public async Task A_refresh_token_that_was_never_issued_or_with_a_wrong_secret_is_refused()
    {
        var tokens = await _idp.TokensAsync();

        await AssertErrorAsync(await _idp.RefreshAsync("never-issued"), "invalid_grant");
        await AssertErrorAsync(await _idp.RefreshAsync((string)tokens["refresh_token"]!, "wrong-secret"), "invalid_client");
    }

    private static async Task AssertErrorAsync(HttpResponseMessage response, string error)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal($"{{\"error\":\"{error}\"}}", body);
    }
}

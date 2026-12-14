using System.Net;
using System.Text.Json.Nodes;
using System.Web;

namespace Area.DemoIdp.Tests;

/// <summary>GET /authorize and POST /authorize/consent: the browser half of the flow.</summary>
public sealed class AuthorizeTests : IDisposable
{
    private readonly IdpHost _idp = new();

    public void Dispose() => _idp.Dispose();

    [Fact]
    public async Task Authorize_renders_a_consent_page_that_names_the_application_and_its_scopes()
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(IdpHost.ChallengeOf(IdpHost.NewVerifier()), scope: "demo.read demo.write"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.StartsWith("text/html", response.Content.Headers.ContentType!.ToString());
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("AREA", html);
        Assert.Contains("<li>demo.read</li>", html);
        Assert.Contains("<li>demo.write</li>", html);
        Assert.Contains(">Autoriser</button>", html);
        Assert.Contains(">Refuser</button>", html);
        Assert.Contains("action=\"/authorize/consent\"", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("http://", html.Replace(IdpHost.RedirectUri, ""));
        Assert.DoesNotContain(IdpHost.ClientSecret, html);
    }

    [Fact]
    public async Task The_page_submits_the_five_fields_the_consent_endpoint_checks()
    {
        var challenge = IdpHost.ChallengeOf(IdpHost.NewVerifier());

        var fields = await _idp.ConsentFormAsync(challenge, "state-5");

        Assert.Equal(IdpHost.ClientId, fields["client_id"]);
        Assert.Equal("state-5", fields["state"]);
        Assert.Equal(IdpHost.RedirectUri, fields["redirect_uri"]);
        Assert.Equal(challenge, fields["code_challenge"]);
        Assert.Equal("S256", fields["code_challenge_method"]);
        Assert.Equal(5, fields.Count);
    }

    [Fact]
    public async Task A_hostile_state_and_scope_cannot_inject_markup_into_the_page()
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(
            IdpHost.ChallengeOf(IdpHost.NewVerifier()), state: "\"><script>x()</script>", scope: "<b>demo</b>"));

        var html = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&lt;b&gt;demo&lt;/b&gt;", html);
    }

    [Fact]
    public async Task An_unknown_client_is_a_400_problem_and_never_echoes_the_secret()
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(
            IdpHost.ChallengeOf(IdpHost.NewVerifier()), clientId: "someone-else"));

        await AssertProblemAsync(response, "unknown_client");
    }

    [Fact]
    public async Task A_redirect_uri_outside_the_allow_list_is_refused_not_redirected_to()
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(
            IdpHost.ChallengeOf(IdpHost.NewVerifier()), redirectUri: "http://evil.example/callback"));

        await AssertProblemAsync(response, "unknown_redirect_uri");
        Assert.Null(response.Headers.Location);
    }

    [Fact]
    public async Task A_second_redirect_uri_of_the_comma_separated_list_is_accepted()
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(
            IdpHost.ChallengeOf(IdpHost.NewVerifier()), redirectUri: IdpHost.OtherRedirectUri));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("token", "S256", "state-1", "unsupported_flow")]
    [InlineData("code", "plain", "state-1", "unsupported_flow")]
    [InlineData("code", "S256", "", "unsupported_flow")]
    public async Task A_request_outside_the_supported_flow_is_a_400_problem(
        string responseType, string method, string state, string code)
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(
            IdpHost.ChallengeOf(IdpHost.NewVerifier()), state: state, responseType: responseType, method: method));

        await AssertProblemAsync(response, code);
    }

    [Theory]
    [InlineData("")]
    [InlineData("too-short")]
    public async Task A_missing_or_malformed_challenge_is_a_400_problem(string challenge)
    {
        var response = await _idp.Http.GetAsync(IdpHost.AuthorizePath(challenge));

        await AssertProblemAsync(response, "missing_challenge");
    }

    [Fact]
    public async Task Approval_redirects_to_the_redirect_uri_with_a_code_and_the_state()
    {
        var fields = await _idp.ConsentFormAsync(IdpHost.ChallengeOf(IdpHost.NewVerifier()), "state-7");

        var response = await _idp.ConsentAsync(fields);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal(IdpHost.RedirectUri, location.GetLeftPart(UriPartial.Path));
        var query = HttpUtility.ParseQueryString(location.Query);
        Assert.False(string.IsNullOrEmpty(query["code"]));
        Assert.Equal("state-7", query["state"]);
        Assert.Null(query["error"]);
    }

    [Fact]
    public async Task Refusal_redirects_with_access_denied_and_the_state_and_no_code()
    {
        var fields = await _idp.ConsentFormAsync(IdpHost.ChallengeOf(IdpHost.NewVerifier()), "state-8");

        var response = await _idp.ConsentAsync(fields, decision: "deny");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var query = HttpUtility.ParseQueryString(response.Headers.Location!.Query);
        Assert.Equal("access_denied", query["error"]);
        Assert.Equal("state-8", query["state"]);
        Assert.Null(query["code"]);
    }

    [Theory]
    [InlineData("client_id", "someone-else")]
    [InlineData("redirect_uri", IdpHost.OtherRedirectUri)]
    [InlineData("state", "another-state")]
    [InlineData("code_challenge", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")]
    public async Task A_consent_that_does_not_match_the_authorize_request_is_refused_with_400(string field, string value)
    {
        var fields = await _idp.ConsentFormAsync(IdpHost.ChallengeOf(IdpHost.NewVerifier()), "state-9");
        fields[field] = value;

        var response = await _idp.ConsentAsync(fields);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        var code = (string?)(await IdpHost.JsonAsync(response))["code"];
        Assert.Contains(code, new[] { "consent_mismatch", "unknown_authorization" });
    }

    [Fact]
    public async Task A_consent_cannot_be_submitted_twice()
    {
        var fields = await _idp.ConsentFormAsync(IdpHost.ChallengeOf(IdpHost.NewVerifier()), "state-10");

        Assert.Equal(HttpStatusCode.Found, (await _idp.ConsentAsync(fields)).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await _idp.ConsentAsync(fields)).StatusCode);
    }

    [Fact]
    public async Task A_consent_with_no_matching_authorize_request_is_refused()
    {
        var fields = new Dictionary<string, string>
        {
            ["client_id"] = IdpHost.ClientId,
            ["state"] = "never-asked",
            ["redirect_uri"] = IdpHost.RedirectUri,
            ["code_challenge"] = IdpHost.ChallengeOf(IdpHost.NewVerifier()),
            ["code_challenge_method"] = "S256",
        };

        var response = await _idp.ConsentAsync(fields);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Health_answers_ok_in_plain_text()
    {
        var response = await _idp.Http.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());
        Assert.StartsWith("text/plain", response.Content.Headers.ContentType!.ToString());
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, string code)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(code, (string?)JsonNode.Parse(body)!["code"]);
        Assert.DoesNotContain(IdpHost.ClientSecret, body);
    }
}

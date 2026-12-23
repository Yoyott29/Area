using System.Net;
using System.Net.Http.Json;
using System.Web;
using Area.Api.Endpoints;
using Area.Infrastructure.OAuth;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>
/// The web pages the browser may be sent back to after an identity provider: what is accepted, what stops the
/// start, and that the old single setting keeps working. No database, no network.
/// </summary>
public sealed class LoginCallbackAllowListTests
{
    private const string Single = "Area:Web:LoginCallbackUrl";

    private const string List = "Area:Web:LoginCallbackUrls";

    private static LoginProviders From(params (string Key, string Value)[] settings) =>
        LoginProviders.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>(settings.Select(s => KeyValuePair.Create(s.Key, (string?)s.Value)))
            {
                ["Area:Login:fake:ClientId"] = "id",
                ["Area:Login:fake:ClientSecret"] = "secret",
                ["Area:Login:fake:RedirectUri"] = "http://localhost:8080/auth/oidc/callback",
                ["Area:Login:fake:AuthorizationEndpoint"] = "https://idp.test/authorize",
                ["Area:Login:fake:TokenEndpoint"] = "https://idp.test/token",
                ["Area:Login:fake:UserInfoEndpoint"] = "https://idp.test/userinfo",
            })
            .Build());

    [Fact]
    public void The_single_setting_alone_still_works_and_is_the_only_entry()
    {
        var providers = From((Single, "http://localhost:8081/login/callback"));

        Assert.Equal("http://localhost:8081/login/callback", providers.WebCallbackUrl);
        Assert.Equal(["http://localhost:8081/login/callback"], providers.WebCallbackUrls);
    }

    [Fact]
    public void A_list_of_two_valid_urls_is_accepted_and_the_single_setting_stays_the_target()
    {
        var providers = From(
            (Single, "https://app.example.com/login/callback"),
            (List, "http://localhost:8081/login/callback, http://127.0.0.1:5173/login/callback"));

        Assert.Equal("https://app.example.com/login/callback", providers.WebCallbackUrl);
        Assert.Equal(
            ["https://app.example.com/login/callback", "http://localhost:8081/login/callback", "http://127.0.0.1:5173/login/callback"],
            providers.WebCallbackUrls);
    }

    [Fact]
    public void The_list_alone_is_enough_and_its_first_entry_is_the_target()
    {
        var providers = From((List, "https://a.example.com/cb,https://b.example.com/cb"));

        Assert.Equal("https://a.example.com/cb", providers.WebCallbackUrl);
        Assert.Equal(["https://a.example.com/cb", "https://b.example.com/cb"], providers.WebCallbackUrls);
    }

    [Fact]
    public void A_list_written_as_indexed_entries_is_read_like_a_comma_separated_one()
    {
        var providers = From(
            (List + ":0", "https://a.example.com/cb"),
            (List + ":1", "https://b.example.com/cb"));

        Assert.Equal(["https://a.example.com/cb", "https://b.example.com/cb"], providers.WebCallbackUrls);
    }

    [Fact]
    public void Duplicates_are_collapsed_whatever_the_case_of_the_scheme_and_host()
    {
        var providers = From(
            (Single, "https://app.example.com/login/callback"),
            (List, "HTTPS://APP.EXAMPLE.COM/login/callback,https://app.example.com:443/login/callback,https://app.example.com/Login/callback"));

        // The path is case-sensitive, so a different path is a different page.
        Assert.Equal(
            ["https://app.example.com/login/callback", "https://app.example.com/Login/callback"],
            providers.WebCallbackUrls);
    }

    [Theory]
    [InlineData("https://app.example.com/login/callback")]
    [InlineData("http://localhost:8081/login/callback")]
    [InlineData("http://127.0.0.1:8081/login/callback")]
    [InlineData("HTTP://LOCALHOST/login")]
    public void An_https_url_or_a_local_http_one_is_accepted(string url)
    {
        Assert.Equal(url, From((Single, url)).WebCallbackUrl);
    }

    [Theory]
    [InlineData("not a url")]
    [InlineData("https://")]
    [InlineData("/login/callback")]
    [InlineData("localhost:8081/login/callback")]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://app.example.com/login/callback")]
    [InlineData("http://app.example.com/login/callback")]
    [InlineData("http://192.168.1.20:8081/login/callback")]
    [InlineData("http://localhost.example.com/login/callback")]
    [InlineData("http://127.0.0.1.example.com/login/callback")]
    // A userinfo part that makes the address look local: only the host is looked at, never the text before it.
    [InlineData("http://localhost@evil.example/login/callback")]
    public void A_bad_entry_stops_the_start_with_a_message_naming_the_provider_the_setting_and_the_value(string url)
    {
        var inList = Assert.Throws<InvalidOperationException>(() => From(
            (Single, "https://app.example.com/login/callback"), (List, $"https://ok.example.com/cb,{url}")));
        var inSingle = Assert.Throws<InvalidOperationException>(() => From((Single, url)));

        Assert.Contains("provider 'fake'", inList.Message);
        Assert.Contains($"'{url}'", inList.Message);
        Assert.Contains($"({List})", inList.Message);
        Assert.Contains("provider 'fake'", inSingle.Message);
        Assert.Contains($"'{url}'", inSingle.Message);
        Assert.Contains($"({Single})", inSingle.Message);
    }

    [Theory]
    [InlineData("not a url", "is not an absolute URL")]
    [InlineData("https://", "is not an absolute URL")]
    [InlineData("http://app.example.com/login/callback", "must use https, or http on localhost or 127.0.0.1")]
    [InlineData("ftp://app.example.com/login/callback", "must use https, or http on localhost or 127.0.0.1")]
    public void The_message_says_what_is_wrong_with_the_value(string url, string reason)
    {
        var error = Assert.Throws<InvalidOperationException>(() => From((Single, url)));

        Assert.EndsWith($"{reason}.", error.Message);
    }

    [Fact]
    public void The_message_names_every_provider_the_value_is_for()
    {
        var error = Assert.Throws<InvalidOperationException>(() => LoginProviders.FromConfiguration(
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                [Single] = "http://app.example.com/cb",
                ["Area:Login:one:ClientId"] = "id",
                ["Area:Login:one:ClientSecret"] = "secret",
                ["Area:Login:one:RedirectUri"] = "http://localhost:8080/auth/oidc/callback",
                ["Area:Login:one:AuthorizationEndpoint"] = "https://one.test/authorize",
                ["Area:Login:one:TokenEndpoint"] = "https://one.test/token",
                ["Area:Login:one:UserInfoEndpoint"] = "https://one.test/userinfo",
                ["Area:Login:two:ClientId"] = "id",
                ["Area:Login:two:ClientSecret"] = "secret",
                ["Area:Login:two:RedirectUri"] = "http://localhost:8080/auth/oidc/callback",
                ["Area:Login:two:AuthorizationEndpoint"] = "https://two.test/authorize",
                ["Area:Login:two:TokenEndpoint"] = "https://two.test/token",
                ["Area:Login:two:UserInfoEndpoint"] = "https://two.test/userinfo",
            }).Build()));

        Assert.Contains("'one', 'two'", error.Message);
        Assert.Contains("'http://app.example.com/cb'", error.Message);
    }

    [Fact]
    public void Nothing_configured_with_a_provider_on_still_asks_for_the_setting()
    {
        var error = Assert.Throws<InvalidOperationException>(() => From());

        Assert.Contains(Single, error.Message);
    }

    [Fact]
    public void With_no_provider_on_the_value_is_not_checked_so_a_stack_that_never_signs_in_keeps_starting()
    {
        var providers = LoginProviders.FromConfiguration(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [Single] = "http://192.168.1.20:8081/login/callback" })
            .Build());

        Assert.Empty(providers.Ids);
        Assert.Null(providers.WebCallbackUrl);
        Assert.Empty(providers.WebCallbackUrls);
    }
}

/// <summary>
/// The sign-in callback on a real host: a bad allow list refuses the start, a valid one of two entries starts,
/// and the browser is only ever sent to the configured page, whatever the request asks for.
/// </summary>
[Trait("Category", "Integration")]
public sealed class LoginCallbackRedirectTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string Primary = "http://localhost:8081/login/callback";

    private const string Second = "https://app.example.com/login/callback";

    private readonly FakeOAuthServer _provider = new();

    private WebApplicationFactory<Program> Host(string callbackUrls) =>
        api.Factory.WithWebHostBuilder(host =>
        {
            host.UseSetting("Area:Login:fake:ClientId", "client-123")
                .UseSetting("Area:Login:fake:ClientSecret", "secret-xyz")
                .UseSetting("Area:Login:fake:RedirectUri", "http://localhost:8080/auth/oidc/callback")
                .UseSetting("Area:Login:fake:AuthorizationEndpoint", FakeOAuthServer.AuthorizeUrl)
                .UseSetting("Area:Login:fake:TokenEndpoint", FakeOAuthServer.TokenUrl)
                .UseSetting("Area:Login:fake:UserInfoEndpoint", FakeOAuthServer.UserInfoUrl)
                .UseSetting("Area:Login:fake:Scopes", "openid email")
                .UseSetting("Area:Web:LoginCallbackUrl", Primary)
                .UseSetting("Area:Web:LoginCallbackUrls", callbackUrls);
            host.ConfigureTestServices(services => services.AddSingleton(_provider.Client()));
        });

    private static async Task<string> StartAsync(HttpClient client)
    {
        var started = await client.GetFromJsonAsync<AuthorizationStartResponse>("/auth/oidc/fake/start");
        return HttpUtility.ParseQueryString(new Uri(started!.AuthorizationUrl).Query)["state"]!;
    }

    [Fact]
    public async Task A_valid_list_of_two_urls_starts_the_server()
    {
        using var host = Host(Second);

        var providers = host.Services.GetRequiredService<LoginProviders>();

        Assert.Equal([Primary, Second], providers.WebCallbackUrls);
        var response = await host.CreateClient().GetAsync("/auth/oidc/providers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public void A_malformed_list_refuses_the_start_with_a_message_that_names_the_provider_and_the_value()
    {
        using var host = Host($"{Second},http://app.example.com/login/callback");

        var error = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        var message = AuthRateLimitTests.Messages(error);
        Assert.Contains("'fake'", message);
        Assert.Contains("'http://app.example.com/login/callback'", message);
    }

    [Theory]
    [InlineData("return_to")]
    [InlineData("returnUrl")]
    [InlineData("redirect_uri")]
    [InlineData("next")]
    [InlineData("web_callback")]
    public async Task A_return_address_in_the_request_is_ignored_on_success(string name)
    {
        using var host = Host(Second);
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        _provider.OnUserInfo = _ => Task.FromResult(FakeOAuthServer.Json(HttpStatusCode.OK,
            new { sub = Guid.NewGuid().ToString("N"), email = ApiDatabaseFixture.NewEmail(), email_verified = true }));
        var state = await StartAsync(browser);

        var response = await browser.GetAsync(
            $"/auth/oidc/callback?code=abc&state={state}&{name}={Uri.EscapeDataString("https://evil.example/steal")}");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal(Primary, location.GetLeftPart(UriPartial.Path));
        Assert.Empty(location.Query);
        Assert.DoesNotContain("evil.example", location.OriginalString);
        Assert.Contains("code=", location.Fragment);
    }

    [Theory]
    [InlineData("return_to")]
    [InlineData("next")]
    public async Task A_return_address_in_the_request_is_ignored_on_an_error_too(string name)
    {
        using var host = Host(Second);
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var state = await StartAsync(browser);

        var response = await browser.GetAsync(
            $"/auth/oidc/callback?error=access_denied&state={state}&{name}={Uri.EscapeDataString("https://evil.example/steal")}");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        var location = response.Headers.Location!;
        Assert.Equal(Primary, location.GetLeftPart(UriPartial.Path));
        Assert.DoesNotContain("evil.example", location.OriginalString);
        Assert.Contains("error=access_denied", location.Fragment);
    }

    [Fact]
    public async Task A_return_address_in_the_start_request_changes_nothing_either()
    {
        using var host = Host(Second);
        var browser = host.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var started = await browser.GetFromJsonAsync<AuthorizationStartResponse>(
            $"/auth/oidc/fake/start?return_to={Uri.EscapeDataString(Second)}");
        var state = HttpUtility.ParseQueryString(new Uri(started!.AuthorizationUrl).Query)["state"]!;

        var response = await browser.GetAsync($"/auth/oidc/callback?error=access_denied&state={state}");

        // Even an address that is in the allow list is not selectable by a request: the target is the configured one.
        Assert.Equal(Primary, response.Headers.Location!.GetLeftPart(UriPartial.Path));
    }
}

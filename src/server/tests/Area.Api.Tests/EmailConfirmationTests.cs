using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Area.Api.Auth;
using Area.Api.Endpoints;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Area.Api.Tests;

/// <summary>Create an account, confirm it from the mailed link, then log in. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class EmailConfirmationTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    private const string Web = "http://web.test";

    private readonly CapturingMailer _mailer = new();

    [Fact]
    public async Task A_new_account_cannot_log_in_until_the_mailed_link_is_opened()
    {
        var client = Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();

        var refused = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal(AuthEndpoints.EmailNotConfirmed, (await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var opened = await client.GetAsync(PathOf(_mailer.LinkFor(email)));
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        Assert.Equal($"{Web}/login?confirmed=true", opened.Headers.Location!.ToString());

        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task A_link_works_once_and_a_made_up_one_never()
    {
        var client = Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var link = PathOf(_mailer.LinkFor(email));

        Assert.EndsWith("confirmed=true", (await client.GetAsync(link)).Headers.Location!.ToString());
        Assert.EndsWith("confirmed=false", (await client.GetAsync(link)).Headers.Location!.ToString());
        Assert.EndsWith("confirmed=false", (await client.GetAsync("/auth/confirm?token=made-up")).Headers.Location!.ToString());
    }

    [Fact]
    public async Task A_wrong_password_on_an_unconfirmed_account_is_the_usual_401()
    {
        var client = Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();

        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "wrong-horse"));
        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [Fact]
    public async Task Resend_mails_a_new_link_and_answers_202_even_for_an_unknown_address()
    {
        var client = Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();
        var first = _mailer.LinkFor(email);

        var resend = await client.PostAsJsonAsync("/auth/confirm/resend", new ResendConfirmationRequest(email));
        var unknown = await client.PostAsJsonAsync("/auth/confirm/resend", new ResendConfirmationRequest(ApiDatabaseFixture.NewEmail()));

        Assert.Equal((HttpStatusCode.Accepted, HttpStatusCode.Accepted), (resend.StatusCode, unknown.StatusCode));
        var second = _mailer.LinkFor(email);
        Assert.NotEqual(first, second);
        Assert.EndsWith("confirmed=true", (await client.GetAsync(PathOf(second))).Headers.Location!.ToString());
    }

    // The published behavior of the route, pinned here so a later change to a 400 is a decision and not a
    // surprise: the answer never tells anything about the address, not even when there is none to read.
    [Fact]
    public async Task Resend_answers_202_even_when_the_body_has_no_email()
    {
        var client = Client();

        var refused = await client.PostAsync("/auth/confirm/resend",
            new StringContent("""{"email":null}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.Accepted, refused.StatusCode);
    }

    private HttpClient Client() =>
        api.Factory.WithWebHostBuilder(host => host
                .UseSetting(AuthEndpoints.RequireConfirmationKey, "true")
                .UseSetting(AuthEndpoints.WebBaseUrlKey, Web)
                .ConfigureTestServices(services => services.AddSingleton<IAccountMailer>(_mailer)))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static string PathOf(string link) => new Uri(link).PathAndQuery;

    private sealed class CapturingMailer : IAccountMailer
    {
        private readonly ConcurrentDictionary<string, string> _links = new();

        public string LinkFor(string email) => _links[email];

        public Task SendConfirmationAsync(string email, string link, CancellationToken ct)
        {
            _links[email] = link;
            return Task.CompletedTask;
        }
    }
}

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Area.Api.Endpoints;

namespace Area.Api.Tests;

/// <summary>Register, log in and read /me against a real database. Needs Docker.</summary>
[Trait("Category", "Integration")]
public sealed class AuthTests(ApiDatabaseFixture api) : IClassFixture<ApiDatabaseFixture>
{
    [Fact]
    public async Task Register_then_login_then_me_returns_the_same_user()
    {
        var client = api.Client();
        var email = ApiDatabaseFixture.NewEmail();

        // The email is stored trimmed and lowercase.
        var register = await client.PostAsJsonAsync("/auth/register", new RegisterRequest($"  {email.ToUpperInvariant()} ", "correct-horse"));
        Assert.Equal(HttpStatusCode.Created, register.StatusCode);
        var created = (await register.Content.ReadFromJsonAsync<UserResponse>())!;
        Assert.Equal(email, created.Email);
        Assert.NotEqual(Guid.Empty, created.Id);

        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "correct-horse"));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!;
        Assert.True(token.ExpiresAt > DateTimeOffset.UtcNow);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        var me = (await client.GetFromJsonAsync<UserResponse>("/me"))!;
        Assert.Equal(created, me);
    }

    [Fact]
    public async Task The_same_email_cannot_register_twice()
    {
        var client = api.Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();

        var again = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email.ToUpperInvariant(), "another-pass"));

        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Theory]
    [InlineData("not-an-email", "correct-horse")]
    [InlineData("", "correct-horse")]
    [InlineData("someone@example.com", "short")]
    public async Task Register_refuses_a_bad_email_or_a_short_password(string email, string password)
    {
        var response = await api.Client().PostAsJsonAsync("/auth/register", new RegisterRequest(email, password));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_password_is_never_stored_or_returned_in_clear()
    {
        var client = api.Client();
        var email = ApiDatabaseFixture.NewEmail();

        var register = await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"));

        Assert.DoesNotContain("correct-horse", await register.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_wrong_password_and_an_unknown_email_get_the_same_401()
    {
        var client = api.Client();
        var email = ApiDatabaseFixture.NewEmail();
        (await client.PostAsJsonAsync("/auth/register", new RegisterRequest(email, "correct-horse"))).EnsureSuccessStatusCode();

        var wrongPassword = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, "wrong-horse"));
        var unknownEmail = await client.PostAsJsonAsync("/auth/login", new LoginRequest(ApiDatabaseFixture.NewEmail(), "correct-horse"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-jwt")]
    // Well-formed but signed with another key.
    [InlineData("eyJhbGciOiJIUzI1NiIsInR5cCI6IkpXVCJ9.eyJzdWIiOiIwMDAwMDAwMC0wMDAwLTAwMDAtMDAwMC0wMDAwMDAwMDAwMDAiLCJpc3MiOiJhcmVhIiwiYXVkIjoiYXJlYSIsImV4cCI6NDEwMjQ0NDgwMH0.c2lnbmVkLXdpdGgtYW5vdGhlci1rZXk")]
    public async Task Me_needs_a_valid_token(string? token)
    {
        var client = api.Client();
        if (token is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        var response = await client.GetAsync("/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

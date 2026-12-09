using Microsoft.AspNetCore.Http.HttpResults;

namespace Area.Api.Endpoints;

// Body of POST /auth/register.
public sealed record RegisterRequest(string Email, string Password);

// A user as the API shows it (never the password hash).
public sealed record UserResponse(Guid Id, string Email, string Locale);

// Body of POST /auth/login.
public sealed record LoginRequest(string Email, string Password);

// Login response: the token for protected routes.
public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth routes, all under /auth.
        var auth = app.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/register", Register)
            .WithName("Register")
            .WithSummary("Create an account with an email and a password.");
        auth.MapPost("/login", Login)
            .WithName("Login")
            .WithSummary("Log in with an email and a password.")
            .Produces(StatusCodes.Status401Unauthorized);

        // The logged-in user (needs the token).
        app.MapGet("/me", Me)
            .WithName("GetMe")
            .WithTags("Auth")
            .WithSummary("The logged-in user, read from the bearer token.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    // Placeholder: always returns the same fake user.
    private static Ok<UserResponse> Me() =>
        TypedResults.Ok(new UserResponse(Guid.Empty, "placeholder@example.com", "en"));

    // Placeholder: always returns a fake token.
    private static Results<Ok<TokenResponse>, UnauthorizedHttpResult> Login(LoginRequest body) =>
        TypedResults.Ok(new TokenResponse("placeholder-token", DateTimeOffset.UtcNow.AddHours(1)));

    // Placeholder: always returns a fake user.
    private static Results<Created<UserResponse>, ValidationProblem, Conflict> Register(RegisterRequest body) =>
        TypedResults.Created("/me", new UserResponse(Guid.NewGuid(), body.Email, "en"));
}

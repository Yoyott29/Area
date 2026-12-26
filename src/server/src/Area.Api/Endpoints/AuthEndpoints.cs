using System.Security.Claims;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Area.Api.Endpoints;

/// <summary>Body of POST /auth/register: the email address and the password of the new account.</summary>
public sealed record RegisterRequest(string Email, string Password);

/// <summary>A user account as the API shows it, never with its password.</summary>
public sealed record UserResponse(Guid Id, string Email, string Locale);

/// <summary>Body of POST /auth/login: the email address and the password of an existing account.</summary>
public sealed record LoginRequest(string Email, string Password);

/// <summary>The access token to send as a bearer token on the protected routes, and when it stops working.</summary>
public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

public static class AuthEndpoints
{
    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth routes, all under /auth.
        var auth = app.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/register", Register)
            .WithName("Register")
            .WithSummary("Create an account with an email and a password.")
            .WithDescription(
                "Creates an account from an email address and a password of 8 to 128 characters, and returns the new user. "
                + "It does not log in: call POST /auth/login next. An email that already has an account answers 409. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .RequireRateLimiting(AuthRateLimiting.PolicyName);
        auth.MapPost("/login", Login)
            .WithName("Login")
            .WithSummary("Log in with an email and a password.")
            .WithDescription(
                "Trades an email and a password for an access token, to send in the header Authorization: Bearer on the protected routes until expiresAt. "
                + "An unknown email and a wrong password both answer 401, so the answer never reveals which accounts exist. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .Produces(StatusCodes.Status401Unauthorized)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // The logged-in user (needs the token).
        app.MapGet("/me", Me)
            .RequireAuthorization()
            .WithName("GetMe")
            .WithTags("Auth")
            .WithSummary("The logged-in user, read from the bearer token.")
            .WithDescription(
                "Returns the account the bearer token belongs to: its id, email and locale. "
                + "Nothing to send but the token; a token whose account no longer exists answers 401.")
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    // Password length rule, same for web and mobile.
    private const int MinPasswordLength = 8;
    private const int MaxPasswordLength = 128;

    // PBKDF2 with a random salt per password (ASP.NET Core Identity).
    private static readonly PasswordHasher<User> Hasher = new();

    private static async Task<Results<Created<UserResponse>, ValidationProblem, Conflict>> Register(
        RegisterRequest body,
        [FromServices] AreaDb db,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(body.Email);
        var errors = new List<ValidationError>();
        if (email.Length is 0 or > 254 || !email.Contains('@'))
        {
            errors.Add(new ValidationError("email", ValidationCodes.BadFormat,
                "Saisissez une adresse e-mail, par exemple alice@example.com.",
                ValidationParams.Of((ValidationParams.Field, "email"))));
        }
        if (body.Password is null || body.Password.Length < MinPasswordLength || body.Password.Length > MaxPasswordLength)
        {
            errors.Add(new ValidationError("password", ValidationCodes.PasswordLength,
                $"Le mot de passe doit contenir entre {MinPasswordLength} et {MaxPasswordLength} caractères.",
                ValidationParams.Of((ValidationParams.Min, MinPasswordLength), (ValidationParams.Max, MaxPasswordLength))));
        }
        if (errors.Count > 0)
        {
            return ValidationProblems.From(errors);
        }

        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return TypedResults.Conflict();
        }

        var user = new User { Email = email };
        user.PasswordHash = Hasher.HashPassword(user, body.Password!);
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two sign-ups with the same email at once: the unique index decides.
            return TypedResults.Conflict();
        }

        return TypedResults.Created("/me", ToResponse(user));
    }

    private static async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult>> Login(
        LoginRequest body,
        [FromServices] AreaDb db,
        TokenService tokens,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(body.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);

        // Same 401 for unknown email and wrong password: do not reveal which emails exist.
        if (user?.PasswordHash is null || body.Password is null)
        {
            return TypedResults.Unauthorized();
        }

        var result = Hasher.VerifyHashedPassword(user, user.PasswordHash, body.Password);
        if (result == PasswordVerificationResult.Failed)
        {
            return TypedResults.Unauthorized();
        }
        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            // Old hash settings: store the hash again with the current ones.
            user.PasswordHash = Hasher.HashPassword(user, body.Password);
            await db.SaveChangesAsync(cancellationToken);
        }

        return TypedResults.Ok(tokens.Issue(user, DateTimeOffset.UtcNow));
    }

    private static async Task<Results<Ok<UserResponse>, UnauthorizedHttpResult>> Me(
        ClaimsPrincipal principal,
        [FromServices] AreaDb db,
        CancellationToken cancellationToken)
    {
        // Valid token, but the account may have been deleted since.
        var userId = principal.UserId();
        var user = userId is null ? null : await db.Users.FindAsync([userId.Value], cancellationToken);
        return user is null ? TypedResults.Unauthorized() : TypedResults.Ok(ToResponse(user));
    }

    // " Alice@Mail.com" and "alice@mail.com" are the same account.
    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    private static UserResponse ToResponse(User user) => new(user.Id, user.Email, user.Locale);
}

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

// Body of POST /auth/register.
public sealed record RegisterRequest(string Email, string Password);

// A user as the API shows it (never the password hash).
public sealed record UserResponse(Guid Id, string Email, string Locale);

// Body of POST /auth/login.
public sealed record LoginRequest(string Email, string Password);

// Login response: the token for protected routes.
public sealed record TokenResponse(string AccessToken, DateTimeOffset ExpiresAt);

// Body of POST /auth/confirm/resend.
public sealed record ResendConfirmationRequest(string Email);

public static class AuthEndpoints
{
    // Code of the 403 a password login gets while the account's e-mail is not confirmed.
    public const string EmailNotConfirmed = "email_not_confirmed";

    // Off only in tests that are not about confirmation; on everywhere else.
    public const string RequireConfirmationKey = "Area:Auth:RequireEmailConfirmation";

    // Where the confirmation link sends the browser once it has been opened.
    public const string WebBaseUrlKey = "Area:Web:BaseUrl";

    // The public address of the API, which the confirmation link points to. The request's own when empty.
    public const string ApiPublicUrlKey = "Area:Api:PublicUrl";

    public static IEndpointRouteBuilder MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        // Auth routes, all under /auth.
        var auth = app.MapGroup("/auth").WithTags("Auth");

        auth.MapPost("/register", Register)
            .WithName("Register")
            .WithSummary("Create an account with an email and a password.")
            .RequireRateLimiting(AuthRateLimiting.PolicyName);
        auth.MapPost("/login", Login)
            .WithName("Login")
            .WithSummary("Log in with an email and a password. 403 with code email_not_confirmed until the e-mail is confirmed.")
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // Opened from the mail, in a browser: no bearer token, the one-shot token is the proof.
        auth.MapGet("/confirm", Confirm)
            .WithName("ConfirmEmail")
            .WithSummary("The link of the confirmation mail: confirms the account, then sends the browser to the web client's login page with confirmed=true or confirmed=false.")
            .Produces(StatusCodes.Status302Found)
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .Produces<string>(StatusCodes.Status400BadRequest, "text/plain");
        // Public, and it sends a mail on every call: the same limit as register holds a script from
        // filling a mailbox.
        auth.MapPost("/confirm/resend", ResendConfirmation)
            .WithName("ResendConfirmation")
            .WithSummary("Send a new confirmation link. Always 202, so the answer never tells whether the address has an account.")
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // The logged-in user (needs the token).
        app.MapGet("/me", Me)
            .RequireAuthorization()
            .WithName("GetMe")
            .WithTags("Auth")
            .WithSummary("The logged-in user, read from the bearer token.")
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
        HttpRequest request,
        [FromServices] AreaDb db,
        [FromServices] EmailConfirmations confirmations,
        [FromServices] IConfiguration configuration,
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

        await confirmations.SendAsync(user, ApiBaseUrl(request, configuration), cancellationToken);
        return TypedResults.Created("/me", ToResponse(user));
    }

    private static async Task<Results<Ok<TokenResponse>, UnauthorizedHttpResult, ProblemHttpResult>> Login(
        LoginRequest body,
        [FromServices] AreaDb db,
        [FromServices] IConfiguration configuration,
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

        // Checked after the password, so an unconfirmed account is not revealed to someone without it.
        if (user.EmailConfirmedAt is null && configuration.GetValue(RequireConfirmationKey, true))
        {
            return TypedResults.Problem(
                detail: "Confirmez votre adresse e-mail avec le lien reçu par mail avant de vous connecter.",
                statusCode: StatusCodes.Status403Forbidden,
                extensions: new Dictionary<string, object?> { ["code"] = EmailNotConfirmed });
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

    private static async Task<Results<RedirectHttpResult, ContentHttpResult>> Confirm(
        [FromQuery] string? token,
        [FromServices] EmailConfirmations confirmations,
        [FromServices] IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var confirmed = await confirmations.ConfirmAsync(token, cancellationToken);
        var web = configuration[WebBaseUrlKey];
        if (!string.IsNullOrWhiteSpace(web))
        {
            return TypedResults.Redirect($"{web.TrimEnd('/')}/login?confirmed={(confirmed ? "true" : "false")}");
        }

        return confirmed
            ? TypedResults.Text("Your e-mail address is confirmed, you can log in. / Votre adresse est confirmée, vous pouvez vous connecter.")
            : TypedResults.Text("This link is invalid, used or expired. / Ce lien est invalide, déjà utilisé ou expiré.",
                statusCode: StatusCodes.Status400BadRequest);
    }

    private static async Task<Accepted> ResendConfirmation(
        ResendConfirmationRequest body,
        HttpRequest request,
        [FromServices] AreaDb db,
        [FromServices] EmailConfirmations confirmations,
        [FromServices] IConfiguration configuration,
        CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(body.Email);
        var user = await db.Users.SingleOrDefaultAsync(u => u.Email == email, cancellationToken);
        if (user is { EmailConfirmedAt: null })
        {
            await confirmations.SendAsync(user, ApiBaseUrl(request, configuration), cancellationToken);
        }
        return TypedResults.Accepted((string?)null);
    }

    private static string ApiBaseUrl(HttpRequest request, IConfiguration configuration) =>
        configuration[ApiPublicUrlKey] is { Length: > 0 } configured ? configured : $"{request.Scheme}://{request.Host}{request.PathBase}";

    // " Alice@Mail.com" and "alice@mail.com" are the same account.
    private static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    private static UserResponse ToResponse(User user) => new(user.Id, user.Email, user.Locale);
}

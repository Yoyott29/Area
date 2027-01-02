using System.Security.Claims;
using Area.Abstractions;
using Area.Api.Auth;
using Area.Infrastructure;
using Area.Infrastructure.Entities;
using Area.Infrastructure.OAuth;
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

/// <summary>Body of POST /auth/confirm/resend: the email address a new confirmation link is sent to.</summary>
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
            .WithDescription(
                "Creates an account from an email address and a password of 8 to 128 characters, and returns the new user. "
                + "It does not log in: call POST /auth/login next. An email that already has an account answers 409. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .RequireRateLimiting(AuthRateLimiting.PolicyName);
        auth.MapPost("/login", Login)
            .WithName("Login")
            .WithSummary("Log in with an email and a password. 403 with code email_not_confirmed until the e-mail is confirmed.")
            .WithDescription(
                "Trades an email and a password for an access token, to send in the header Authorization: Bearer on the protected routes until expiresAt. "
                + "An unknown email and a wrong password both answer 401, so the answer never reveals which accounts exist. "
                + "An account whose e-mail is not confirmed yet answers 403 with the code email_not_confirmed: open the link of the confirmation mail first. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .RequireRateLimiting(AuthRateLimiting.PolicyName);

        // Opened from the mail, in a browser: no bearer token, the one-shot token is the proof.
        auth.MapGet("/confirm", Confirm)
            .WithName("ConfirmEmail")
            .WithSummary("The link of the confirmation mail: confirms the account, then sends the browser to the web client's login page with confirmed=true or confirmed=false.")
            .WithDescription(
                "Opened in a browser from the link of the confirmation mail; nothing is sent but the token query parameter, which is the proof, so no bearer token is asked for. "
                + "It confirms the account the token belongs to: a token is valid once and for 24 hours, and the address of the page is kept, so a user can reload it. "
                + "The browser then lands on the login page with confirmed=true, or confirmed=false when the token is unknown, already used or expired. "
                + "A server with no web address configured answers the same news as plain text: 200 when the account is confirmed, 400 when the link is not. "
                + "The path only serves GET: another method answers 405 with an Allow header and an empty body.")
            .WithoutBearer()
            .Produces(StatusCodes.Status302Found)
            .Produces<string>(StatusCodes.Status200OK, "text/plain")
            .Produces<string>(StatusCodes.Status400BadRequest, "text/plain")
            .DocumentMethodNotAllowed();
        // Public, and it sends a mail on every call: the same limit as register holds a script from
        // filling a mailbox.
        auth.MapPost("/confirm/resend", ResendConfirmation)
            .WithName("ResendConfirmation")
            .WithSummary("Send a new confirmation link. Always 202, so the answer never tells whether the address has an account.")
            .WithDescription(
                "Sends a new confirmation link to an email address, for a user who lost the first mail: send the address and get 202, with an empty body. "
                + "The answer is the same for an address that has no account, or one already confirmed: in both cases no mail leaves the server, and the answer never reveals which accounts exist. "
                + "The link it sends replaces nothing: the older link still works until it is opened or expires. "
                + "The sign-in limit applies: ten requests a minute per client address, then 429 with a Retry-After header and the code rate_limited.")
            .WithoutBearer()
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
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

        // The account and everything under it: the database cascade takes the rest (see the description).
        app.MapDelete("/me", DeleteMe)
            .RequireAuthorization()
            .WithName("DeleteMe")
            .WithTags("Auth")
            .WithSummary("Delete the logged-in account, with its automations, its connections and its sessions.")
            .WithDescription(
                "Deletes the account the bearer token belongs to, for good: the cascade takes its identities, its encrypted service tokens, its confirmation links, its sessions, and its automations with their run history. "
                + "A provider that publishes a revocation endpoint is told before the rows go, so a deleted account leaves no usable grant behind; the others keep theirs until it expires. "
                + "Nothing is sent but the token, and the answer is 204 with an empty body. A token whose account is already gone answers 401, so a second delete is not a success.")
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

    private static async Task<Results<NoContent, UnauthorizedHttpResult>> DeleteMe(
        ClaimsPrincipal principal,
        [FromServices] AreaDb db,
        [FromServices] ConnectionRemovals removals,
        CancellationToken cancellationToken)
    {
        // Same rule as GET /me: a token outliving its account is not a success, it is 401.
        var userId = principal.UserId();
        var user = userId is null ? null : await db.Users.FindAsync([userId.Value], cancellationToken);
        if (user is null)
        {
            return TypedResults.Unauthorized();
        }

        // The providers are told first: once the cascade has taken user_services, no code can read the tokens back.
        await removals.RevokeGrantsAsync(user.Id, cancellationToken);
        db.Users.Remove(user);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.NoContent();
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

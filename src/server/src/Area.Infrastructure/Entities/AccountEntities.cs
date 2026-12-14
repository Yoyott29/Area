namespace Area.Infrastructure.Entities;

// Accounts: who the user is and how they log in. Four tables, see the database
// model page. Column names are derived from these property names (snake_case), so
// renaming a property renames a column and shows up in the next migration.

/// <summary>One person with an AREA account.</summary>
public sealed class User
{
    public Guid Id { get; set; }

    public string Email { get; set; } = "";

    /// <summary>Null when the account only logs in through OpenID Connect.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>Null until the confirmation link has been clicked.</summary>
    public DateTimeOffset? EmailConfirmedAt { get; set; }

    /// <summary>'en' or 'fr', checked by the database.</summary>
    public string Locale { get; set; } = "en";

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>An external identity (a Google account) linked to a user.</summary>
public sealed class UserIdentity
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Provider id, for example 'google'.</summary>
    public string Provider { get; set; } = "";

    /// <summary>The provider's own user id, from the OIDC 'sub' claim.</summary>
    public string Subject { get; set; } = "";
}

/// <summary>A pending "confirm your email" link. The token itself is never stored.</summary>
public sealed class EmailConfirmation
{
    /// <summary>Hash of the token sent by mail; the primary key on purpose.</summary>
    public string TokenHash { get; set; } = "";

    public Guid UserId { get; set; }

    public DateTimeOffset ExpiresAt { get; set; }

    public DateTimeOffset? UsedAt { get; set; }
}

/// <summary>A logged-in session, on the web or on the phone.</summary>
public sealed class RefreshToken
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    /// <summary>Hash of the refresh token, unique across the table.</summary>
    public string TokenHash { get; set; } = "";

    public DateTimeOffset ExpiresAt { get; set; }

    /// <summary>Null while the session is alive, set on logout.</summary>
    public DateTimeOffset? RevokedAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

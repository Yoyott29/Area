namespace Area.Connectors.GitHub;

/// <summary>The owner and repository rules shared by every GitHub node, with their French messages.</summary>
internal static class GitHubNames
{
    // GitHub logins: letters, digits and hyphens, 39 at most, not starting with a hyphen.
    public const string OwnerPattern = @"^[A-Za-z0-9][A-Za-z0-9-]{0,38}$";

    // Repository names: letters, digits, '.', '_' and '-', 100 at most, and neither "." nor "..".
    public const string RepoPattern = @"^(?!\.{1,2}$)[A-Za-z0-9._-]{1,100}$";

    public const string OwnerMessage =
        "Le champ {0} doit être un nom d'utilisateur ou d'organisation GitHub : lettres, chiffres et tirets, "
        + "39 caractères au plus, sans tiret au début.";

    public const string RepoMessage =
        "Le champ {0} doit être un nom de dépôt GitHub : lettres, chiffres, points, tirets et tirets bas, "
        + "100 caractères au plus.";
}

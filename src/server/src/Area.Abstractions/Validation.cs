using System.Globalization;

namespace Area.Abstractions;

/// <summary>
/// The stable codes of <see cref="ValidationError.Code"/>. Clients translate and react from these,
/// so a code is never translated and never renamed. One problem gives one code, whatever the node.
/// </summary>
public static class ValidationCodes
{
    /// <summary>The node type is not in the registry.</summary>
    public const string UnknownNodeType = "unknown_node_type";

    /// <summary>A field that must be present is absent or null.</summary>
    public const string MissingField = "missing_field";

    /// <summary>The field is present but empty (blank text, empty list).</summary>
    public const string EmptyValue = "empty_value";

    /// <summary>A number, or the length of a text, is outside the allowed range.</summary>
    public const string OutOfRange = "out_of_range";

    /// <summary>The value does not have the expected shape (pattern, object, list).</summary>
    public const string BadFormat = "bad_format";

    /// <summary>The value is well formed but not one this place accepts.</summary>
    public const string NotAllowed = "not_allowed";

    /// <summary>The value must be a {{ reference }} and is not one, or a {{ reference }} is badly written.</summary>
    public const string InvalidReference = "invalid_reference";

    /// <summary>A {{ reference }} reads a node that does not run before this one, or a key that node does not publish.</summary>
    public const string UnknownReference = "unknown_reference";

    /// <summary>Two nodes of the workflow share one id.</summary>
    public const string DuplicateNodeId = "duplicate_node_id";

    /// <summary>The workflow declares a schemaVersion this server does not read.</summary>
    public const string UnsupportedSchemaVersion = "unsupported_schema_version";

    /// <summary>The JSON cannot be read, or a value has the wrong JSON type.</summary>
    public const string InvalidJson = "invalid_json";

    /// <summary>The params of a node are not an object, or failed a rule with no finer code.</summary>
    public const string InvalidParams = "invalid_params";

    /// <summary>The automation name is empty or too long.</summary>
    public const string NameLength = "name_length";

    /// <summary>The limit query parameter is not a whole number.</summary>
    public const string InvalidLimit = "invalid_limit";

    /// <summary>The account password is too short or too long.</summary>
    public const string PasswordLength = "password_length";

    public static readonly string[] All =
    [
        UnknownNodeType, MissingField, EmptyValue, OutOfRange, BadFormat, NotAllowed, InvalidReference,
        UnknownReference, DuplicateNodeId, UnsupportedSchemaVersion, InvalidJson, InvalidParams, NameLength,
        InvalidLimit, PasswordLength,
    ];
}

/// <summary>
/// The keys of <see cref="ValidationError.Params"/>: the values a client needs to write the sentence of a
/// code in its own language. Like the codes, a key is never renamed; a client ignores the keys it does not know.
/// </summary>
public static class ValidationParams
{
    /// <summary>The name of the field at fault, as the request spells it ("minutes", "steps", "password").</summary>
    public const string Field = "field";

    /// <summary>The smallest accepted number or length.</summary>
    public const string Min = "min";

    /// <summary>The largest accepted number or length.</summary>
    public const string Max = "max";

    /// <summary>What <see cref="Min"/> and <see cref="Max"/> count: <see cref="Number"/> or <see cref="Characters"/>.</summary>
    public const string Unit = "unit";

    /// <summary>A node type, as written in the request.</summary>
    public const string Type = "type";

    /// <summary>A node id, as written in the request.</summary>
    public const string Id = "id";

    /// <summary>The refused value, as written in the request.</summary>
    public const string Value = "value";

    /// <summary>The accepted values, separated by ", ".</summary>
    public const string Allowed = "allowed";

    /// <summary>The schema version this server reads.</summary>
    public const string Supported = "supported";

    public const string Number = "number";

    public const string Characters = "characters";

    /// <summary>Builds the params of an error; numbers are written with the invariant culture.</summary>
    public static IReadOnlyDictionary<string, string> Of(params (string Key, object Value)[] values) =>
        values.ToDictionary(v => v.Key, v => Convert.ToString(v.Value, CultureInfo.InvariantCulture)!);
}

/// <summary>
/// French messages shared by the parameter records' DataAnnotations. {0} is the snake_case key;
/// for [Range] {1} and {2} are the bounds; for [StringLength] {1} is the maximum and {2} the minimum.
/// </summary>
public static class ValidationMessages
{
    public const string Required = "Le champ {0} est obligatoire.";

    public const string Range = "Le champ {0} doit être un nombre compris entre {1} et {2}.";

    public const string Length = "Le champ {0} doit contenir entre {2} et {1} caractères.";

    public const string MaxLength = "Le champ {0} ne doit pas dépasser {1} caractères.";

    public const string Email = "Le champ {0} doit être une adresse e-mail, par exemple alice@example.com.";

    /// <summary>A [Required] text that is present but blank.</summary>
    public const string Empty = "Le champ {0} ne peut pas être vide : saisissez une valeur.";

    /// <summary>A value whose JSON type is not the one the parameter expects.</summary>
    public const string WrongJsonType =
        "Cette valeur n'a pas le type attendu : vérifiez s'il faut un nombre, un texte, un booléen ou une liste.";

    /// <summary>The params are JSON null.</summary>
    public const string ParamsMissing = "Les paramètres du nœud sont obligatoires : indiquez un objet, même vide.";
}

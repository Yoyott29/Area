using System.Text.RegularExpressions;

namespace Area.Core.Workflows;

/// <summary>
/// The {{ node_id.key }} syntax of explorations/area-format/workflow.schema.json, shared by the save-time
/// check and the run-time substitution so both read a reference the same way.
/// </summary>
public static partial class ReferenceSyntax
{
    /// <summary>A node id, then at least one .key. A key made of digits indexes a list.</summary>
    [GeneratedRegex(@"\{\{\s*(?<node>[a-z][a-z0-9_]*)(?:\.(?<key>[A-Za-z0-9_]+))+\s*\}\}")]
    public static partial Regex Reference();

    /// <summary>True when the whole text is one reference, the form a condition's 'left' must have.</summary>
    public static bool IsSingle(string text)
    {
        var match = Reference().Match(text);
        return match.Success && match.Index == 0 && match.Length == text.Length;
    }
}

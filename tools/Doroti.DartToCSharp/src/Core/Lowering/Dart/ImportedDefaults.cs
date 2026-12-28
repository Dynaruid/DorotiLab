using System.Text.RegularExpressions;

namespace Doroti.DartToCSharp;

/// <summary>
/// What a parameter default means in the file that it is written in. A default is only text, and
/// only that file knows its import prefixes and what its names stand for, so the prefixes are taken
/// out and the names are looked up before the text leaves that file.
/// </summary>
internal static class ImportedDefaults
{
    /// <summary>
    /// The libraries behind each prefix of a file. Prefixes of `dart:` libraries stay in the text:
    /// the C# side has its own names for what these libraries declare.
    /// </summary>
    public static IReadOnlyDictionary<string, string[]> Prefixes(
        IEnumerable<MigrationIrLibraryImport>? imports
    ) =>
        (imports ?? [])
            .Where(item => !string.IsNullOrEmpty(item.Prefix))
            .GroupBy(item => item.Prefix!, item => item.Uri, StringComparer.Ordinal)
            .Where(group => !group.Any(uri => uri.StartsWith("dart:", StringComparison.Ordinal)))
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

    /// <summary>
    /// The default without prefixes. `p.Type.member` is left as it is: everything that reads it
    /// takes the type from it.
    /// </summary>
    public static string WithoutPrefixes(
        string value,
        IReadOnlyDictionary<string, string[]> prefixes
    )
    {
        if (
            prefixes.Count == 0
            || Regex.IsMatch(value, @"^\w+\.\w+\.\w+$", RegexOptions.CultureInvariant)
        )
        {
            return value;
        }
        // Strings match first, because a prefix in them is part of the text.
        return Regex.Replace(
            value,
            """'(?:[^'\\]|\\.)*'|"(?:[^"\\]|\\.)*"|(?<![\w$.])(?<prefix>[A-Za-z_$][\w$]*)\.(?<name>[A-Za-z_$][\w$]*)""",
            match =>
                prefixes.ContainsKey(match.Groups["prefix"].Value)
                    ? match.Groups["name"].Value
                    : match.Value,
            RegexOptions.CultureInvariant
        );
    }

    /// <summary>
    /// The element ids of the names that stand alone in a default, or after an import prefix. The
    /// text alone does not tell a static member of the class from a variable of some library.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Names(
        DartAstNode value,
        IReadOnlyDictionary<string, string[]> prefixes
    )
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        Collect(value);
        return names;

        void Collect(DartAstNode node)
        {
            switch (node.Kind)
            {
                case "SimpleIdentifier":
                    if (
                        node.ElementId is { } id
                        && node.StaticType != "Type"
                        && Name(node) is { } name
                    )
                    {
                        names.TryAdd(name, id);
                    }
                    break;
                case "Label":
                    break;
                case "PrefixedIdentifier" when node.Children.Length == 2:
                    Collect(
                        node.Children[
                            Name(node.Children[0]) is { } prefix && prefixes.ContainsKey(prefix)
                                ? 1
                                : 0
                        ]
                    );
                    break;
                case "PropertyAccess" when node.Children.Length > 0:
                    Collect(node.Children[0]);
                    break;
                default:
                    foreach (var child in node.Children)
                    {
                        Collect(child);
                    }
                    break;
            }
        }

        static string? Name(DartAstNode node) => node.Properties.GetValueOrDefault("name");
    }
}

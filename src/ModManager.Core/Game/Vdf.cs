using System.Text.RegularExpressions;

namespace ModManager.Core.Game;

/// <summary>
/// Just enough of Steam's KeyValues text format: every quoted "key" "value" pair, in order.
/// Nesting is ignored, which is all libraryfolders.vdf and appmanifest files need here.
/// </summary>
internal static partial class Vdf
{
    [GeneratedRegex("\"((?:[^\"\\\\]|\\\\.)*)\"\\s+\"((?:[^\"\\\\]|\\\\.)*)\"")]
    private static partial Regex Pair();

    public static IEnumerable<(string Key, string Value)> Pairs(string text)
    {
        foreach (Match m in Pair().Matches(text))
            yield return (Unescape(m.Groups[1].Value), Unescape(m.Groups[2].Value));
    }

    public static string? Value(string text, string key) =>
        Pairs(text).Where(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                   .Select(p => p.Value).FirstOrDefault();

    private static string Unescape(string s) => s.Replace("\\\\", "\\").Replace("\\\"", "\"");
}

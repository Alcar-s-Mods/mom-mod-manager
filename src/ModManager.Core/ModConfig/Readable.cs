using System.Text;

namespace ModManager.Core.ModConfig;

/// <summary>Code-style names as player text, the same way Mod Menu shows them.</summary>
public static class Readable
{
    /// <summary>
    /// Splits CamelCase, underscores and digits, keeps acronyms, sentence case
    /// ("RunOnUntestedGameVersion" becomes "Run on untested game version", "UIScale" becomes "UI scale").
    /// Text that already has spaces is returned unchanged.
    /// </summary>
    public static string Name(string name)
    {
        if (string.IsNullOrEmpty(name) || name.Contains(' '))
            return name;

        var words = new List<string>();
        var word = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c is '_' or '-' or '.')
            {
                Flush(words, word);
                continue;
            }
            if (word.Length > 0)
            {
                char prev = word[^1];
                bool nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                bool boundary =
                    char.IsUpper(c) && (char.IsLower(prev) || char.IsDigit(prev)) ||
                    char.IsUpper(c) && char.IsUpper(prev) && nextIsLower ||
                    char.IsDigit(c) && char.IsLetter(prev) ||
                    char.IsLetter(c) && char.IsDigit(prev);
                if (boundary)
                    Flush(words, word);
            }
            word.Append(c);
        }
        Flush(words, word);
        if (words.Count == 0)
            return name;

        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            if (w.Length > 1 && w.All(ch => !char.IsLower(ch)) && w.Any(char.IsLetter))
                continue;
            w = w.ToLowerInvariant();
            words[i] = i == 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w;
        }
        return string.Join(" ", words);
    }

    private static void Flush(List<string> words, StringBuilder word)
    {
        if (word.Length == 0)
            return;
        words.Add(word.ToString());
        word.Clear();
    }
}

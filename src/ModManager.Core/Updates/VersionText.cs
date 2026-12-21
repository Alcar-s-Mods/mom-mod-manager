namespace ModManager.Core.Updates;

/// <summary>Lenient version numbers, read the same way as Mod Menu: "1.2", "1.2.3" or "v1.2.3-beta".</summary>
public static class VersionText
{
    public static bool TryParse(string? text, out Version version)
    {
        version = new Version(0, 0, 0, 0);
        if (string.IsNullOrWhiteSpace(text))
            return false;
        text = text.Trim().TrimStart('v', 'V');
        int cut = text.IndexOfAny(['-', '+', ' ']);
        if (cut >= 0)
            text = text[..cut];
        if (!text.Contains('.'))
            text += ".0";
        if (!Version.TryParse(text, out Version? parsed))
            return false;
        version = new Version(parsed.Major, parsed.Minor, Math.Max(parsed.Build, 0), Math.Max(parsed.Revision, 0));
        return true;
    }

    /// <summary>True when <paramref name="candidate"/> is a newer version than <paramref name="installed"/>.</summary>
    public static bool IsNewer(string? candidate, string? installed) =>
        TryParse(candidate, out Version c) && (!TryParse(installed, out Version i) || c > i);

    public static string Display(Version v) => v.Revision > 0 ? v.ToString(4) : v.ToString(3);
}

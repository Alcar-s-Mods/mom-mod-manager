using System.Reflection;

namespace ModManager.App;

/// <summary>The manager's own version and public links, shown on the About tab.</summary>
public sealed class AppInfo
{
    /// <summary>Public pages. Null while a page doesn't exist yet.</summary>
    public static readonly string? GitHubUrl = "https://github.com/Alcar-s-Mods/mom-mod-manager";
    public static readonly string? NexusUrl = "https://www.nexusmods.com/mindovermagic/mods/12";
    public static readonly string? SubmitUrl = "https://github.com/Alcar-s-Mods/.github/issues/new?template=add-to-one-click-list.yml";

    /// <summary>Alcar's Mods on GitHub: every mod by the author.</summary>
    public const string LandingUrl = "https://github.com/Alcar-s-Mods";

    public string Version { get; } =
        Assembly.GetExecutingAssembly().GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "";

    public string VersionLine => $"Version {Version}  ·  By Alcar";

    public string LinkTip => GitHubUrl == null ? "Available once the manager is published." : "";
}

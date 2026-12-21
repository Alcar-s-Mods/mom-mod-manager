using ModManager.Core.Catalog;
using ModManager.Core.Updates;

namespace ModManager.Core.Profiles;

/// <summary>
/// Where a profile's missing mods can be downloaded from. Mods on the one-click list use the list's own source and name;
/// other mods use the GitHub page the profile names; mods without a plugin GUID or a GitHub page are installed by hand.
/// </summary>
public sealed record MissingMods(
    IReadOnlyList<(ProfileMod Mod, CatalogEntry Entry)> Listed,
    IReadOnlyList<(ProfileMod Mod, string GitHubUrl)> Unlisted,
    IReadOnlyList<ProfileMod> ByHand)
{
    public static MissingMods Sort(IEnumerable<ProfileMod> missing)
    {
        var listed = new List<(ProfileMod, CatalogEntry)>();
        var unlisted = new List<(ProfileMod, string)>();
        var byHand = new List<ProfileMod>();
        foreach (ProfileMod mod in missing)
        {
            if (mod.Key.StartsWith("file:", StringComparison.Ordinal))
                byHand.Add(mod);
            else if (ModCatalog.FindByGuid(mod.Key) is { } entry)
                listed.Add((mod, entry));
            else if (ReleaseSources.HttpsOrNull(mod.UpdateUrl) is { } url && ReleaseSources.IsGitHubRepo(url))
                unlisted.Add((mod, url.Trim()));
            else
                byHand.Add(mod);
        }
        return new MissingMods(listed, unlisted, byHand);
    }

    /// <summary>A GitHub address as shown to the player, starting with a warning when its owner looks like Alcar's but isn't.</summary>
    public static string AddressLine(string githubUrl)
    {
        bool lookalike = ReleaseSources.GitHubOwner(githubUrl) is { } owner && ReleaseSources.LooksLike(owner, "alcar") &&
                         !owner.Equals(ModCatalog.TrustedOwner, StringComparison.OrdinalIgnoreCase);
        return (lookalike ? "Not Alcar's official page: " : "") + githubUrl.Trim().Replace("https://", "");
    }
}

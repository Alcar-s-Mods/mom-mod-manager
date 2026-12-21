using Microsoft.Win32;

namespace ModManager.App;

/// <summary>Where Steam may be installed, from the registry and the usual default.</summary>
internal static class SteamPaths
{
    public static IEnumerable<string> Candidates()
    {
        var found = new List<string>();
        Add(found, Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string);
        Add(found, Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string);
        Add(found, Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string);
        Add(found, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
        return found;
    }

    private static void Add(List<string> list, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
            list.Add(path.Replace('/', '\\'));
    }
}

using ModManager.Core.Install;

namespace ModManager.Core.Updates;

/// <summary>Checks GitHub for a newer Mod Manager and swaps in the new exe.</summary>
public static class SelfUpdate
{
    public const string Guid = "com.alcar.mom.modmanager";
    public const string ExeName = "MindOverMagicModManager.exe";

    /// <summary>Where the replaced exe waits until the next start.</summary>
    public static string OldPath(string exePath) => exePath + ".old";

    /// <summary>The latest release when it is newer than <paramref name="currentVersion"/>, otherwise null.</summary>
    public static async Task<ReleaseInfo?> CheckAsync(HttpFetcher http, string repoUrl, string currentVersion, CancellationToken ct = default)
    {
        string json = await http.GetStringAsync(ReleaseSources.RequestUrl(repoUrl), ct).ConfigureAwait(false);
        ReleaseInfo? release = ReleaseSources.Parse(repoUrl, Guid, json);
        return release != null && VersionText.IsNewer(release.Version.ToString(), currentVersion) ? release : null;
    }

    /// <summary>Replaces <paramref name="exePath"/> with the exe inside the zip. The running exe is renamed, not deleted.</summary>
    public static void Apply(string zipPath, string exePath, string stagingRoot)
    {
        string staging = Path.Combine(stagingRoot, "self-" + System.Guid.NewGuid().ToString("N"));
        try
        {
            ZipInstaller.ExtractSafely(zipPath, staging);
            string newExe = Directory.EnumerateFiles(staging, ExeName, SearchOption.AllDirectories).FirstOrDefault()
                            ?? throw new InstallException($"The update zip has no {ExeName}.");
            string old = OldPath(exePath);
            if (File.Exists(old))
                File.Delete(old);
            File.Move(exePath, old);
            try
            {
                File.Copy(newExe, exePath);
            }
            catch
            {
                File.Move(old, exePath);
                throw;
            }
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    /// <summary>Deletes the exe left by the last update, if it is no longer running.</summary>
    public static void CleanUp(string exePath)
    {
        try
        {
            string old = OldPath(exePath);
            if (File.Exists(old))
                File.Delete(old);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

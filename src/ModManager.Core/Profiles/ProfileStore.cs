using ModManager.Core.Game;
using ModManager.Core.Install;
using ModManager.Core.Mods;

namespace ModManager.Core.Profiles;

/// <summary>Saved profiles (one JSON file each), and applying one to the game folder.</summary>
public sealed class ProfileStore
{
    private readonly string _folder;
    private readonly string _configBackups;

    public ProfileStore(AppPaths paths)
    {
        _folder = paths.Profiles;
        _configBackups = Path.Combine(paths.Backups, "settings");
    }

    public IReadOnlyList<Profile> All()
    {
        if (!Directory.Exists(_folder))
            return [];
        var list = new List<Profile>();
        foreach (string file in Directory.EnumerateFiles(_folder, "*.json"))
        {
            try { list.Add(Profile.FromJson(File.ReadAllText(file))); }
            catch (Exception e) when (e is IOException or InstallException) { }
        }
        return list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public void Save(Profile profile)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(PathOf(profile.Name), profile.ToJson());
    }

    public void Delete(string name)
    {
        string path = PathOf(name);
        if (File.Exists(path))
            File.Delete(path);
    }

    public bool Exists(string name) => File.Exists(PathOf(name));

    public static void Export(Profile profile, string path) => File.WriteAllText(path, profile.ToJson());

    /// <summary>Reads a shared profile file and saves it under its own name.</summary>
    public Profile Import(string path)
    {
        string json;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (stream.Length > Profile.MaxFileBytes)
                throw new InstallException("That file is too large to be a mod profile.");
            var buffer = new byte[Profile.MaxFileBytes + 1];
            int read = 0, n;
            while (read < buffer.Length && (n = stream.Read(buffer, read, buffer.Length - read)) > 0)
                read += n;
            if (read > Profile.MaxFileBytes)
                throw new InstallException("That file is too large to be a mod profile.");
            json = new System.Text.UTF8Encoding(false).GetString(buffer, 0, read).TrimStart('\uFEFF');
        }
        Profile profile = Profile.FromJson(json);
        Save(profile);
        return profile;
    }

    /// <summary>
    /// Turns mods on and off to match the profile. Installed mods the profile doesn't list are
    /// turned off. With <paramref name="applySettings"/>, the profile's settings files replace the
    /// current ones (each replaced file is backed up first).
    /// </summary>
    public ProfileApplyResult Apply(Profile profile, ModLibrary library, GameInstall game, bool applySettings)
    {
        var wanted = profile.Mods.ToDictionary(m => m.Key, StringComparer.OrdinalIgnoreCase);
        var enabled = new List<string>();
        var disabled = new List<string>();
        var present = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ModUnit unit in library.Refresh().Where(u => u.State != ModState.DevScript))
        {
            string key = Profile.KeyOf(unit);
            present.Add(key);
            bool on = wanted.TryGetValue(key, out ProfileMod? mod) && mod.Enabled;
            if (on && unit.State == ModState.Disabled)
            {
                library.Enable(unit);
                enabled.Add(unit.Name);
            }
            else if (!on && unit.State == ModState.Enabled)
            {
                library.Disable(unit);
                disabled.Add(unit.Name);
            }
        }

        var written = new List<string>();
        if (applySettings)
        {
            Directory.CreateDirectory(game.Config);
            string backup = Path.Combine(_configBackups, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
            foreach ((string name, string text) in profile.ConfigFiles)
            {
                if (!Profile.IsPlainCfgName(name))
                    continue;
                string target = Path.Combine(game.Config, name);
                if (File.Exists(target))
                {
                    if (File.ReadAllText(target) == text)
                        continue;
                    Directory.CreateDirectory(backup);
                    File.Copy(target, Path.Combine(backup, name), overwrite: true);
                }
                File.WriteAllText(target, text);
                written.Add(name);
            }
        }

        library.Refresh();
        List<ProfileMod> missing = profile.Mods.Where(m => m.Enabled && !present.Contains(m.Key)).ToList();
        return new ProfileApplyResult(enabled, disabled, missing, written);
    }

    private string PathOf(string name) => Path.Combine(_folder, FileOps.SafeName(name) + ".json");
}

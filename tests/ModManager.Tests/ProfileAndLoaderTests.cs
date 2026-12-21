using ModManager.Core;
using ModManager.Core.BepInEx;
using ModManager.Core.Install;
using ModManager.Core.Mods;
using ModManager.Core.Profiles;
using Xunit;

namespace ModManager.Tests;

public class ProfileAndLoaderTests
{
    private static void AddMod(Sandbox box, string folder, bool withPlugin = true)
    {
        string dir = Path.Combine(box.Game.Plugins, folder);
        Directory.CreateDirectory(dir);
        if (withPlugin) File.Copy(Sandbox.FakeDll, Path.Combine(dir, "FakePlugin.dll"));
        else File.WriteAllText(Path.Combine(dir, "Library.dll"), "not a plugin");
    }

    [Fact]
    public void Profile_round_trips_and_applies()
    {
        using var box = new Sandbox();
        AddMod(box, "FakeMod");
        AddMod(box, "Lib", withPlugin: false);
        Directory.CreateDirectory(box.Game.Config);
        File.WriteAllText(Path.Combine(box.Game.Config, "com.example.fake.cfg"), "A");

        var library = new ModLibrary(box.Game);
        var store = new ProfileStore(box.Paths);
        Profile all = Profile.Capture("Everything", library.Refresh(), box.Game.Config);
        Assert.Equal(2, all.Mods.Count);
        Assert.Equal("A", all.ConfigFiles["com.example.fake.cfg"]);
        store.Save(all);

        // A second profile with the library mod only.
        library.Disable(library.Units.Single(u => u.EntryName == "FakeMod"));
        store.Save(Profile.Capture("Lib only", library.Refresh()));
        Assert.Equal(["Everything", "Lib only"], store.All().Select(p => p.Name));

        File.WriteAllText(Path.Combine(box.Game.Config, "com.example.fake.cfg"), "B");
        ProfileApplyResult r = store.Apply(store.All().First(), library, box.Game, applySettings: true);
        Assert.Equal(["Fake Mod"], r.Enabled);
        Assert.Empty(r.Missing);
        Assert.Equal("A", File.ReadAllText(Path.Combine(box.Game.Config, "com.example.fake.cfg")));
        Assert.Single(Directory.GetFiles(Path.Combine(box.Paths.Backups, "settings"), "*.cfg", SearchOption.AllDirectories));
        Assert.All(library.Units, u => Assert.Equal(ModState.Enabled, u.State));
    }

    [Fact]
    public void Imported_profile_lists_missing_mods_and_ignores_unsafe_settings_names()
    {
        using var box = new Sandbox();
        string file = Path.Combine(box.Root, "shared.json");
        File.WriteAllText(file, """
        { "Format": 1, "Name": "Friend's list",
          "Mods": [ { "Key": "com.example.notinstalled", "Name": "Other", "Version": "1.0", "Enabled": true, "UpdateUrl": "https://github.com/o/r" } ],
          "ConfigFiles": { "../../evil.cfg": "x", "ok.cfg": "y" } }
        """);
        var store = new ProfileStore(box.Paths);
        Profile p = store.Import(file);
        Assert.Equal(["ok.cfg"], p.ConfigFiles.Keys.ToList());
        ProfileApplyResult r = store.Apply(p, new ModLibrary(box.Game), box.Game, applySettings: true);
        Assert.Equal("com.example.notinstalled", Assert.Single(r.Missing).Key);
        Assert.True(File.Exists(Path.Combine(box.Game.Config, "ok.cfg")));

        File.WriteAllText(file, "{\"Format\": 99, \"Name\": \"x\", \"Mods\": []}");
        Assert.Throws<InstallException>(() => store.Import(file));
        File.WriteAllText(file, "not json");
        Assert.Throws<InstallException>(() => store.Import(file));
    }

    [Fact]
    public void Loader_switch_flips_only_the_enabled_value()
    {
        using var box = new Sandbox();
        string ini = Path.Combine(box.Game.Root, "doorstop_config.ini");
        Assert.Null(BepInExSetup.IsLoaderEnabled(box.Game));
        File.WriteAllText(ini, "# comment enabled = true\n[General]\n\n# Enable Doorstop?\nenabled = true\n\n# Path\ntarget_assembly = BepInEx\\core\\BepInEx.Preloader.dll\n");
        Assert.True(BepInExSetup.IsLoaderEnabled(box.Game));
        BepInExSetup.SetLoaderEnabled(box.Game, false);
        Assert.False(BepInExSetup.IsLoaderEnabled(box.Game));
        Assert.Contains("enabled = false\n", File.ReadAllText(ini));
        Assert.Contains("# comment enabled = true", File.ReadAllText(ini));
        Assert.Contains("target_assembly", File.ReadAllText(ini));
        BepInExSetup.SetLoaderEnabled(box.Game, true);
        Assert.True(BepInExSetup.IsLoaderEnabled(box.Game));
    }

    [Fact]
    public void Log_errors_are_counted_per_mod()
    {
        using var box = new Sandbox();
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "FakePlugin.dll"));
        var units = new ModLibrary(box.Game).Refresh();
        File.WriteAllText(box.Game.LogFile, string.Join("\n",
            "[Info   :   BepInEx] Loading [Fake Mod 1.2.3]",
            "[Error  :  Fake Mod] Something broke",
            "[Warning:  Fake Mod] Careful",
            "[Error  : Unity Log] NullReferenceException",
            "  at FakePlugin.FakeMod.Update () [0x00000]",
            "  at FakePlugin.FakeMod.Other () [0x00000]",
            "[Error  : Unity Log] Unrelated",
            "  at Game.Thing () [0x00000]"));
        var counts = LogScanner.CountByMod(LogScanner.Read(box.Game.LogFile), units);
        Assert.Equal((2, 1), counts[units.Single()]);
    }
}

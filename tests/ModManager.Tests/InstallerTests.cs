using ModManager.Core.Install;
using ModManager.Core.Mods;
using Xunit;

namespace ModManager.Tests;

public class InstallerTests
{
    private static (ZipInstaller, ModLibrary, Backups) Setup(Sandbox box)
    {
        var backups = new Backups(box.Paths.Backups);
        return (new ZipInstaller(box.Game, box.Paths, backups), new ModLibrary(box.Game), backups);
    }

    [Fact]
    public void BepInEx_layout_installs_plugins_and_config()
    {
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        string zip = box.Zip("mod.zip",
            ("BepInEx/plugins/FakeMod/FakePlugin.dll", Sandbox.FakeDll),
            ("BepInEx/config/com.example.fake.cfg", null),
            ("BepInEx/cache/ShouldNotCopy.dat", null),
            ("README.md", null));
        installer.Install(zip, library);
        Assert.True(File.Exists(Path.Combine(box.Game.Plugins, "FakeMod", "FakePlugin.dll")));
        Assert.True(File.Exists(Path.Combine(box.Game.Config, "com.example.fake.cfg")));
        Assert.False(Directory.Exists(Path.Combine(box.Game.BepInEx, "cache")));
    }

    [Fact]
    public void Wrapped_folder_of_dlls_becomes_the_mod_folder()
    {
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        installer.Install(box.Zip("mod.zip", ("Release/FakeMod/FakePlugin.dll", Sandbox.FakeDll), ("Release/FakeMod/data/x.txt", null)), library);
        Assert.True(File.Exists(Path.Combine(box.Game.Plugins, "FakeMod", "data", "x.txt")));
    }

    [Fact]
    public void Loose_dlls_are_wrapped_in_a_folder_named_after_the_mod()
    {
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        installer.Install(box.Zip("a.zip", ("FakePlugin.dll", Sandbox.FakeDll), ("manifest.json", "={\"name\":\"From_Manifest\"}")), library);
        Assert.True(File.Exists(Path.Combine(box.Game.Plugins, "From_Manifest", "FakePlugin.dll")));

        using var box2 = new Sandbox();
        var (installer2, library2, _) = Setup(box2);
        installer2.Install(box2.Zip("b.zip", ("FakePlugin.dll", Sandbox.FakeDll)), library2);
        Assert.True(File.Exists(Path.Combine(box2.Game.Plugins, "Fake Mod", "FakePlugin.dll")));
    }

    /// <summary>Optional check against a real release zip: set MM_REAL_ZIP to its path.</summary>
    [Fact]
    public void Real_release_zip_installs_when_given()
    {
        string? real = Environment.GetEnvironmentVariable("MM_REAL_ZIP");
        if (string.IsNullOrEmpty(real))
            return;
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        installer.Install(real, library);
        ModUnit unit = Assert.Single(library.Units);
        Assert.NotNull(unit.Main);
        Console.WriteLine($"REAL: {unit.EntryName} {unit.Name} {unit.Version} {unit.Main!.Guid} update={unit.Main.UpdateUrl}");
    }

    [Fact]
    public void Thunderstore_plugins_folder_is_used()
    {
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        installer.Install(box.Zip("ts.zip", ("manifest.json", null), ("plugins/FakePlugin.dll", Sandbox.FakeDll)), library);
        Assert.True(File.Exists(Path.Combine(box.Game.Plugins, "FakePlugin.dll")));
    }

    [Fact]
    public void Unsafe_paths_and_BepInEx_itself_are_refused()
    {
        using var box = new Sandbox();
        var (installer, library, _) = Setup(box);
        Assert.Throws<InstallException>(() => installer.Install(box.Zip("evil.zip", ("../../evil.dll", Sandbox.FakeDll)), library));
        Assert.Throws<InstallException>(() => installer.Install(box.Zip("bep.zip", ("winhttp.dll", null), ("BepInEx/core/BepInEx.dll", null)), library));
        Assert.Throws<InstallException>(() => installer.Install(box.Zip("empty.zip", ("readme.txt", null)), library));
    }

    [Fact]
    public void Update_backs_up_old_version_keeps_state_and_config_and_can_roll_back()
    {
        using var box = new Sandbox();
        var (installer, library, backups) = Setup(box);
        installer.Install(box.Zip("v1.zip", ("BepInEx/plugins/FakeMod/FakePlugin.dll", Sandbox.FakeDll), ("BepInEx/plugins/FakeMod/old.txt", null)), library);
        Directory.CreateDirectory(box.Game.Config);
        File.WriteAllText(Path.Combine(box.Game.Config, "com.example.fake.cfg"), "player setting");
        library.Disable(library.Refresh().Single());

        InstallResult result = installer.Install(box.Zip("v2.zip",
            ("BepInEx/plugins/FakeModRenamed/FakePlugin.dll", Sandbox.FakeDll),
            ("BepInEx/config/com.example.fake.cfg", null)), library);

        ModUnit unit = library.Units.Single();
        Assert.Equal(ModState.Disabled, unit.State);
        Assert.Equal("FakeModRenamed", unit.EntryName);
        Assert.Single(result.Replaced);
        Assert.Equal("player setting", File.ReadAllText(Path.Combine(box.Game.Config, "com.example.fake.cfg")));

        BackupInfo backup = backups.For(["com.example.fake"]).Single();
        Assert.False(backup.WasEnabled);
        backups.Take(unit, "Rolling back");
        backups.Restore(backup, box.Game.Plugins, box.Game.DisabledPlugins);
        ModUnit restored = library.Refresh().Single();
        Assert.Equal("FakeMod", restored.EntryName);
        Assert.True(File.Exists(Path.Combine(restored.Path, "old.txt")));

        backups.Prune(1);
        Assert.Single(backups.All());
        Assert.True(Backups.Size(backups.All()[0]) > 0);
        backups.Prune(0);
        Assert.Empty(backups.All());
    }
}

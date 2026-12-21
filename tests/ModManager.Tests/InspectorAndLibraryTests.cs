using ModManager.Core.Mods;
using Xunit;

namespace ModManager.Tests;

public class InspectorAndLibraryTests
{
    [Fact]
    public void Reads_plugin_attributes_without_loading()
    {
        IReadOnlyList<PluginInfo> plugins = PluginInspector.Read(Sandbox.FakeDll);
        Assert.Equal(2, plugins.Count);
        PluginInfo fake = plugins.Single(p => p.Guid == "com.example.fake");
        Assert.Equal("Fake Mod", fake.Name);
        Assert.Equal("1.2.3", fake.Version);
        Assert.Equal("https://github.com/example/fake-mod", fake.UpdateUrl);
        Assert.Equal("https://www.nexusmods.com/mindovermagic/mods/999", fake.NexusUrl);
        Assert.Equal(["mindovermagic.exe"], fake.Processes);
        Assert.Contains(fake.Dependencies, d => d.Guid == "com.example.needed" && !d.Soft);
        Assert.Contains(fake.Dependencies, d => d.Guid == "com.example.optional" && d.Soft);
        Assert.Contains(fake.Dependencies, d => d.Guid == "com.example.versioned" && d.MinVersion == "2.0.0");
    }

    [Fact]
    public void Non_assemblies_give_no_plugins()
    {
        using var box = new Sandbox();
        string junk = Path.Combine(box.Root, "junk.dll");
        File.WriteAllText(junk, "not a dll");
        Assert.Empty(PluginInspector.Read(junk));
    }

    [Fact]
    public void Disable_and_enable_move_the_whole_folder()
    {
        using var box = new Sandbox();
        string folder = Path.Combine(box.Game.Plugins, "FakeMod");
        Directory.CreateDirectory(folder);
        File.Copy(Sandbox.FakeDll, Path.Combine(folder, "FakePlugin.dll"));
        File.WriteAllText(Path.Combine(folder, "readme.txt"), "hi");

        var library = new ModLibrary(box.Game);
        ModUnit unit = library.Refresh().Single();
        Assert.Equal(ModState.Enabled, unit.State);
        Assert.Equal("Fake Mod", unit.Name);

        library.Disable(unit);
        unit = library.Refresh().Single();
        Assert.Equal(ModState.Disabled, unit.State);
        Assert.True(File.Exists(Path.Combine(box.Game.DisabledPlugins, "FakeMod", "readme.txt")));
        Assert.False(Directory.Exists(folder));

        library.Enable(unit);
        Assert.Equal(ModState.Enabled, library.Refresh().Single().State);
    }

    [Fact]
    public void Loose_dll_is_its_own_unit_and_problems_are_reported()
    {
        using var box = new Sandbox();
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "FakePlugin.dll"));
        var library = new ModLibrary(box.Game);
        ModUnit unit = library.Refresh().Single();
        Assert.False(unit.IsFolder);
        Assert.Contains(unit.Problems, p => p.Contains("com.example.needed"));
        Assert.Contains(unit.Problems, p => p.Contains("com.example.versioned 2.0.0 or newer"));
        Assert.DoesNotContain(unit.Problems, p => p.Contains("optional"));
        Assert.Contains("com.example.needed", unit.MissingGuids);
        Assert.DoesNotContain("com.example.optional", unit.MissingGuids);
        // One of its two plugins targets this game, so it isn't flagged as made for another game.
        Assert.DoesNotContain(unit.Problems, p => p.Contains("different game"));
    }

    [Fact]
    public void Same_mod_twice_is_reported()
    {
        using var box = new Sandbox();
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "FakePlugin.dll"));
        Directory.CreateDirectory(Path.Combine(box.Game.Plugins, "Copy"));
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "Copy", "FakePlugin.dll"));
        var units = new ModLibrary(box.Game).Refresh();
        Assert.All(units, u => Assert.Contains(u.Problems, p => p.Contains("more than once")));
    }

    [Fact]
    public void ScriptEngine_and_scripts_builds_are_dev_only()
    {
        static PluginInfo P(string guid) => new(guid, guid, "1.0.0", "x.dll", [], [], new Dictionary<string, string>());
        Assert.True(new ModUnit("a", true, ModState.Enabled, [P("com.bepis.bepinex.scriptengine")]).IsDevOnly);
        Assert.True(new ModUnit("b", false, ModState.DevScript, [P("com.alcar.mom.x")]).IsDevOnly);
        Assert.False(new ModUnit("c", true, ModState.Enabled, [P("com.alcar.mom.x")]).IsDevOnly);
    }
}

using ModManager.Core.ModConfig;
using Xunit;

namespace ModManager.Tests;

public class ConfigFileTests
{
    private const string Sample = """
        ## Settings file was created by plugin Storage Manager v1.0.0
        ## Plugin GUID: com.alcar.mom.storagemanager

        [Chests]

        ## Show names.
        # Setting type: Boolean
        # Default value: true
        ShowNames = true

        [Logging]

        ## Which levels to show.
        # Setting type: LogLevel
        # Default value: Fatal, Error
        # Acceptable values: None, Fatal, Error, Warning
        # Multiple values can be set at the same time by separating them with , (e.g. Debug, Warning)
        Levels = Fatal, Error

        ## Mode.
        # Setting type: Mode
        # Default value: Fast
        # Acceptable values: Fast, Slow
        Mode = Fast

        ## Count.
        # Setting type: Int32
        # Default value: 5
        # Acceptable value range: From 1 to 10
        Count = 5

        ## Empty one.
        # Setting type: String
        # Default value: 
        Note = 
        """;

    private static ConfigFile Load() => ConfigFile.Parse("x.cfg", Sample.Split('\n').Select(l => l.TrimEnd('\r')).ToList());

    [Fact]
    public void Reads_entries_with_their_documentation()
    {
        var cfg = Load();
        Assert.Equal(["ShowNames", "Levels", "Mode", "Count", "Note"], cfg.Entries.Select(e => e.Key));
        var show = cfg.Entries[0];
        Assert.Equal("Chests", show.Section);
        Assert.True(show.IsBoolean);
        Assert.Equal("Show names.", show.Description);
        Assert.True(show.IsDefault);
        Assert.True(cfg.Entries[1].AllowsMultiple);
        Assert.True(cfg.Entries[2].IsChoice);
        Assert.Equal(("1", "10"), (cfg.Entries[3].RangeMin, cfg.Entries[3].RangeMax));
        Assert.Equal("", cfg.Entries[4].Value);
        Assert.Equal("", cfg.Entries[4].DefaultValue);
    }

    [Fact]
    public void Writes_only_changed_values_and_keeps_comments()
    {
        var cfg = Load();
        cfg.Entries[3].Value = "7";
        var lines = cfg.Render();
        Assert.Contains("Count = 7", lines);
        Assert.Contains("# Acceptable value range: From 1 to 10", lines);
        Assert.Contains("## Plugin GUID: com.alcar.mom.storagemanager", lines);
        Assert.Equal(Sample.Split('\n').Length, lines.Count);
    }

    [Fact]
    public void Validates_values()
    {
        var cfg = Load();
        Assert.Null(ConfigFile.Validate(cfg.Entries[0], "false"));
        Assert.NotNull(ConfigFile.Validate(cfg.Entries[0], "yes"));
        Assert.Null(ConfigFile.Validate(cfg.Entries[1], "Error, Warning"));
        Assert.NotNull(ConfigFile.Validate(cfg.Entries[1], "Loud"));
        Assert.NotNull(ConfigFile.Validate(cfg.Entries[2], "Medium"));
        Assert.NotNull(ConfigFile.Validate(cfg.Entries[3], "11"));
        Assert.NotNull(ConfigFile.Validate(cfg.Entries[3], "2.5"));
        Assert.Null(ConfigFile.Validate(cfg.Entries[3], "10"));
    }

    [Fact]
    public void Save_keeps_a_backup()
    {
        using var box = new Sandbox();
        string path = Path.Combine(box.Root, "a.cfg");
        File.WriteAllText(path, Sample);
        var cfg = ConfigFile.Load(path);
        cfg.Entries[0].Value = "false";
        cfg.Save();
        Assert.Contains("ShowNames = false", File.ReadAllText(path));
        Assert.Contains("ShowNames = true", File.ReadAllText(path + ".bak"));
        Assert.Equal(5, ConfigFile.Load(path).Entries.Count);
    }
}

public class DisplayTests
{
    [Theory]
    [InlineData("RunOnUntestedGameVersion", "Run on untested game version")]
    [InlineData("UIScale", "UI scale")]
    [InlineData("ShowNames", "Show names")]
    [InlineData("max_items2", "Max items 2")]
    [InlineData("Already readable", "Already readable")]
    public void Readable_names(string key, string expected) => Assert.Equal(expected, Readable.Name(key));

    [Fact]
    public void Reads_display_file_shipped_in_mod_folder()
    {
        using var box = new Sandbox();
        string mod = Path.Combine(box.Root, "StorageManager");
        Directory.CreateDirectory(mod);
        File.WriteAllText(Path.Combine(mod, DisplayInfo.FileName), """
            { "format": 1, "plugins": { "com.x": { "entries": [
              { "section": "Chests", "key": "ShowNames", "name": "Show chest names", "category": "Chests",
                "description": "When ticked...", "order": 90, "browsable": true, "advanced": false },
              { "section": "Internal", "key": "Seen", "browsable": false },
              { "section": "Developer", "key": "Options", "developer": true } ] } } }
            """);
        var d = DisplayInfo.For(mod, true, "COM.X");
        Assert.True(d[("Developer", "Options")].Developer);
        Assert.False(d[("Chests", "ShowNames")].Developer);
        Assert.Equal("Show chest names", d[("Chests", "ShowNames")].Name);
        Assert.Equal(90, d[("Chests", "ShowNames")].Order);
        Assert.False(d[("Internal", "Seen")].Browsable);
        Assert.Empty(DisplayInfo.For(mod, true, "com.other"));
        Assert.Empty(DisplayInfo.For(Path.Combine(box.Root, "missing"), true, "com.x"));
    }

    [Fact]
    public void Reads_display_file_beside_loose_dll_and_ignores_damaged_files()
    {
        using var box = new Sandbox();
        string dll = Path.Combine(box.Root, "Tiny.dll");
        File.WriteAllText(dll, "");
        File.WriteAllText(Path.Combine(box.Root, "Tiny" + DisplayInfo.LooseSuffix),
            """{ "plugins": { "com.t": { "entries": [ { "section": "A", "key": "B", "name": "Nice" } ] } } }""");
        Assert.Equal("Nice", DisplayInfo.For(dll, false, "com.t")[("A", "B")].Name);
        File.WriteAllText(Path.Combine(box.Root, "Tiny" + DisplayInfo.LooseSuffix), "{ not json");
        Assert.Empty(DisplayInfo.For(dll, false, "com.t"));
    }
}

using ModManager.Core.BepInEx;
using ModManager.Core.Game;
using ModManager.Core.Mods;
using ModManager.Core.Updates;
using Xunit;

namespace ModManager.Tests;

public class UpdateTests
{
    [Theory]
    [InlineData("v1.2.0", "1.1.9", true)]
    [InlineData("1.2", "1.2.0", false)]
    [InlineData("1.10.0-beta", "1.9", true)]
    [InlineData("junk", "1.0", false)]
    public void Version_comparison(string candidate, string installed, bool newer) =>
        Assert.Equal(newer, VersionText.IsNewer(candidate, installed));

    [Fact]
    public void Parses_github_list_and_single_answers()
    {
        string gh = """{"tag_name":"v2.0.0","html_url":"https://github.com/o/r/releases/tag/v2.0.0","assets":[{"name":"notes.txt","browser_download_url":"https://x/notes.txt"},{"name":"Mod-2.0.0.zip","browser_download_url":"https://github.com/o/r/releases/download/v2.0.0/Mod-2.0.0.zip"}]}""";
        ReleaseInfo r = ReleaseSources.Parse("https://github.com/o/r", "g", gh)!;
        Assert.Equal(new Version(2, 0, 0, 0), r.Version);
        Assert.EndsWith("Mod-2.0.0.zip", r.DownloadUrl);

        string list = """{"mods":[{"guid":"a","version":"1.0"},{"guid":"G","version":"3.1","url":"https://p","nexus":"https://n"}]}""";
        ReleaseInfo l = ReleaseSources.Parse("https://example.com/mods.json", "g", list)!;
        Assert.Equal(new Version(3, 1, 0, 0), l.Version);
        Assert.Equal("https://n", l.NexusUrl);
        Assert.Null(ReleaseSources.Parse("https://example.com/mods.json", "missing", list));

        ReleaseInfo s = ReleaseSources.Parse("https://example.com/one.json", "g", """{"version":"1.5","url":"http://insecure"}""")!;
        Assert.Null(s.PageUrl);
    }

    [Fact]
    public async Task Checker_offers_update_for_mod_with_update_line()
    {
        using var box = new Sandbox();
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "FakePlugin.dll"));
        var units = new ModLibrary(box.Game).Refresh();
        var http = new FakeHttp(new()
        {
            ["https://api.github.com/repos/example/fake-mod/releases/latest"] =
                """{"tag_name":"v1.3.0","html_url":"https://github.com/example/fake-mod/releases/tag/v1.3.0","assets":[{"name":"Fake.zip","browser_download_url":"https://github.com/example/fake-mod/releases/download/v1.3.0/Fake.zip"}]}""",
        });
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "cache.json"), http);
        UpdateChecker.Result result = await new UpdateChecker(fetcher).CheckAsync(units);
        AvailableUpdate update = Assert.Single(result.Updates);
        Assert.Equal("https://www.nexusmods.com/mindovermagic/mods/999", update.Release.NexusUrl);
        Assert.Empty(result.Errors);
        Assert.Single(http.Requests);
    }

    [Fact]
    public async Task Finds_latest_stable_BepInEx_5_for_windows()
    {
        using var box = new Sandbox();
        string json = """
        [
          {"tag_name":"v6.0.0-pre.2","prerelease":true,"draft":false,"assets":[{"name":"BepInEx-Unity.Mono-win-x64-6.0.0-pre.2.zip","browser_download_url":"https://github.com/a.zip"}]},
          {"tag_name":"v5.4.23.3","prerelease":false,"draft":false,"assets":[
            {"name":"BepInEx_linux_x64_5.4.23.3.zip","browser_download_url":"https://github.com/linux.zip"},
            {"name":"BepInEx_win_x86_5.4.23.3.zip","browser_download_url":"https://github.com/x86.zip"},
            {"name":"BepInEx_win_x64_5.4.23.3.zip","browser_download_url":"https://github.com/x64.zip"}]}
        ]
        """;
        var http = new FakeHttp(new() { ["https://api.github.com/repos/BepInEx/BepInEx/releases?per_page=30"] = json });
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "cache.json"), http);
        (string version, string zip) = await BepInExSetup.LatestAsync(fetcher);
        Assert.Equal("5.4.23.3", version);
        Assert.Equal("https://github.com/x64.zip", zip);
    }

    [Fact]
    public void Installs_BepInEx_zip_without_overwriting_config()
    {
        using var box = new Sandbox();
        Directory.CreateDirectory(box.Game.Config);
        File.WriteAllText(Path.Combine(box.Game.Config, "BepInEx.cfg"), "mine");
        string zip = box.Zip("bep.zip", ("winhttp.dll", null), ("doorstop_config.ini", null),
            ("BepInEx/core/BepInEx.dll", null), ("BepInEx/config/BepInEx.cfg", null));
        BepInExSetup.InstallFromZip(zip, box.Game, box.Paths.Staging);
        Assert.True(File.Exists(Path.Combine(box.Game.Root, "winhttp.dll")));
        Assert.Equal("mine", File.ReadAllText(Path.Combine(box.Game.Config, "BepInEx.cfg")));
        Assert.True(BepInExSetup.Status(box.Game).Installed);
    }

    [Fact]
    public void Finds_game_through_steam_library_list()
    {
        using var box = new Sandbox();
        string steam = Path.Combine(box.Root, "Steam");
        string library = Path.Combine(box.Root, "Library2");
        Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
        string escaped = library.Replace("\\", "\\\\");
        File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
            $"\"libraryfolders\"\n{{\n\t\"0\"\n\t{{\n\t\t\"path\"\t\t\"{escaped}\"\n\t}}\n}}");
        string game = Path.Combine(library, "steamapps", "common", "MindOverMagic");
        Directory.CreateDirectory(Path.Combine(game, GameInstall.DataFolderName));
        File.WriteAllText(Path.Combine(library, "steamapps", "appmanifest_1270580.acf"),
            "\"AppState\"\n{\n\t\"appid\"\t\t\"1270580\"\n\t\"installdir\"\t\t\"MindOverMagic\"\n\t\"buildid\"\t\t\"20147148\"\n}");

        GameInstall? found = GameLocator.Find([steam]);
        Assert.NotNull(found);
        Assert.Equal(Path.GetFullPath(game), found!.Root);
        Assert.Equal("20147148", found.SteamBuildId);
        Assert.Equal("20147148", GameLocator.BuildIdFor(game));
    }
}

public class CatalogSourceTests
{
    [Fact]
    public void Parses_valid_entries_and_skips_bad_ones()
    {
        string json = """
        { "format": 1, "mods": [
          { "guid": "b.mod", "name": "Beta", "author": "Someone", "github": "https://github.com/o/beta", "nexus": "https://www.nexusmods.com/mindovermagic/mods/2" },
          { "guid": "a.mod", "name": "Alpha", "description": "A", "github": "https://github.com/o/alpha" },
          { "guid": "a.mod", "name": "Duplicate", "github": "https://github.com/o/dup" },
          { "guid": "c.mod", "name": "Not GitHub", "github": "https://example.com/c" },
          { "guid": "d.mod", "name": "Insecure", "github": "http://github.com/o/d" },
          { "name": "No guid", "github": "https://github.com/o/e" } ] }
        """;
        var list = ModManager.Core.Catalog.CatalogSource.Parse(json);
        Assert.Equal(["Alpha", "Beta"], list.Select(e => e.Name));
        Assert.Null(list[0].NexusUrl);
        Assert.Equal("o", list[0].Author);
        Assert.Equal("Someone", list[1].Author);
        Assert.Equal("Alcar", ModManager.Core.Catalog.CatalogSource.Parse("""{"format":1,"mods":[{"guid":"com.alcar.mom.modmenu","name":"Mod Menu","github":"https://github.com/Alcar-s-Mods/mom-mod-menu"}]}""")[0].Author);
        Assert.Throws<InvalidDataException>(() => ModManager.Core.Catalog.CatalogSource.Parse("""{"format":2,"mods":[]}"""));
    }

    [Fact]
    public async Task Falls_back_to_built_in_list_when_offline()
    {
        using var box = new Sandbox();
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "c.json"), new FakeHttp(new()));
        var result = await ModManager.Core.Catalog.CatalogSource.LoadAsync(fetcher);
        Assert.False(result.FromOnline);
        Assert.Same(ModManager.Core.Catalog.ModCatalog.Entries, result.Entries);
    }

    [Fact]
    public void Shipped_catalog_file_matches_built_in_list()
    {
        string file = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "docs", "catalog.json");
        var list = ModManager.Core.Catalog.CatalogSource.Parse(File.ReadAllText(file));
        Assert.Equal(ModManager.Core.Catalog.ModCatalog.Entries.Select(e => e.Guid).Order(), list.Select(e => e.Guid).Order());
    }

    [Fact]
    public void Long_descriptions_are_cut_to_one_line()
    {
        string json = "{\"format\":1,\"mods\":[{\"guid\":\"a.b\",\"name\":\"A\",\"description\":\"" + new string('x', 150) +
                      "\",\"github\":\"https://github.com/o/r\"}]}";
        var entry = ModManager.Core.Catalog.CatalogSource.Parse(json).Single();
        Assert.Equal(ModManager.Core.Catalog.CatalogSource.MaxDescription, entry.Description.Length);
        Assert.EndsWith("\u2026", entry.Description);
    }

    [Fact]
    public void Built_in_descriptions_fit_one_line()
    {
        foreach (var e in ModManager.Core.Catalog.ModCatalog.Entries)
            Assert.True(e.Description.Length <= ModManager.Core.Catalog.CatalogSource.MaxDescription, e.Name);
    }

    [Fact]
    public void BepInEx_update_keeps_mods_switched_off()
    {
        using var box = new Sandbox();
        File.WriteAllText(Path.Combine(box.Game.Root, "doorstop_config.ini"), "[General]\nenabled = false\n");
        string zip = box.Zip("bep.zip", ("winhttp.dll", null), ("doorstop_config.ini", "=[General]\nenabled = true\nnew = 1\n"),
            ("BepInEx/core/BepInEx.dll", null));
        BepInExSetup.InstallFromZip(zip, box.Game, box.Paths.Staging);
        Assert.False(BepInExSetup.IsLoaderEnabled(box.Game));
        Assert.Contains("new = 1", File.ReadAllText(Path.Combine(box.Game.Root, "doorstop_config.ini")));
    }

    [Fact]
    public void BepInEx_update_only_when_newer()
    {
        var installed = new ModManager.Core.BepInEx.BepInExStatus(true, "5.4.23.2", true);
        Assert.True(BepInExSetup.IsUpdate(installed, "5.4.23.3"));
        Assert.False(BepInExSetup.IsUpdate(installed, "5.4.23.2"));
        Assert.False(BepInExSetup.IsUpdate(installed with { Installed = false }, "5.4.23.3"));
    }

    [Fact]
    public void Self_update_swaps_the_exe_and_cleans_up_later()
    {
        using var box = new Sandbox();
        string exe = Path.Combine(box.Root, SelfUpdate.ExeName);
        File.WriteAllText(exe, "old");
        string zip = box.Zip("mm.zip", ("MindOverMagicModManager/" + SelfUpdate.ExeName, "=new"));
        SelfUpdate.Apply(zip, exe, box.Paths.Staging);
        Assert.Equal("new", File.ReadAllText(exe));
        Assert.Equal("old", File.ReadAllText(SelfUpdate.OldPath(exe)));
        SelfUpdate.CleanUp(exe);
        Assert.False(File.Exists(SelfUpdate.OldPath(exe)));
    }

    [Fact]
    public void Self_update_rejects_zip_without_exe()
    {
        using var box = new Sandbox();
        string exe = Path.Combine(box.Root, SelfUpdate.ExeName);
        File.WriteAllText(exe, "old");
        string zip = box.Zip("bad.zip", ("readme.txt", null));
        Assert.Throws<ModManager.Core.Install.InstallException>(() => SelfUpdate.Apply(zip, exe, box.Paths.Staging));
        Assert.Equal("old", File.ReadAllText(exe));
    }

    [Fact]
    public async Task Finds_ScriptEngine_zip_in_latest_debug_release()
    {
        using var box = new Sandbox();
        string json = """{"tag_name":"r11.2","assets":[{"name":"DemystifyExceptions_r11.2.zip","browser_download_url":"https://github.com/BepInEx/BepInEx.Debug/releases/download/r11.2/DemystifyExceptions_r11.2.zip"},{"name":"ScriptEngine_r11.2.zip","browser_download_url":"https://github.com/BepInEx/BepInEx.Debug/releases/download/r11.2/ScriptEngine_r11.2.zip"}]}""";
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "c.json"),
            new FakeHttp(new() { ["https://api.github.com/repos/BepInEx/BepInEx.Debug/releases/latest"] = json }));
        (string version, string zip) = await BepInExSetup.ScriptEngineLatestAsync(fetcher);
        Assert.Equal("r11.2", version);
        Assert.EndsWith("/ScriptEngine_r11.2.zip", zip);
    }

    [Fact]
    public async Task Checker_treats_missing_release_page_as_not_published()
    {
        using var box = new Sandbox();
        File.Copy(Sandbox.FakeDll, Path.Combine(box.Game.Plugins, "FakePlugin.dll"));
        var units = new ModLibrary(box.Game).Refresh();
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "cache.json"), new FakeHttp(new()));
        UpdateChecker.Result result = await new UpdateChecker(fetcher).CheckAsync(units);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Updates);
        Assert.Single(result.NotPublished);
    }

    [Fact]
    public void Release_notes_become_plain_text()
    {
        string json = """{"tag_name":"v1.0.1","html_url":"https://github.com/a/b/releases/tag/v1.0.1","body":"## What's new\r\n\r\n- **Fixed** mages leaving at night\r\n* See [the page](https://x.y)\r\n\r\n\r\nThanks `all`","assets":[]}""";
        ReleaseInfo r = ReleaseSources.Parse("https://github.com/a/b", "g", json)!;
        Assert.Equal("• Fixed mages leaving at night\n• See the page", r.Notes);
        Assert.Null(ReleaseSources.PlainNotes("  \n "));
    }

    [Fact]
    public void ReleaseNotesKeepOnlyTheWhatsNewSection()
    {
        const string body = "**Mod Menu 1.1.0: update checks.**\n\n**Works with:** the game.\n\n**What's new**\n- **Check for updates**: looks up versions.\n- **For modders:** one line.\n\nAdds nothing to your saves.";
        Assert.Equal("• Check for updates: looks up versions.\n• For modders: one line.", ReleaseSources.PlainNotes(body));
    }

    [Fact]
    public void ReleaseNotesWithoutAChangesHeadingStayWhole()
    {
        Assert.Equal("Fixed a crash.\n\nThanks!", ReleaseSources.PlainNotes("Fixed a crash.\n\nThanks!"));
    }

    [Fact]
    public void ReleaseNotesStopAtTheNextHeading()
    {
        Assert.Equal("• One\n• Two", ReleaseSources.PlainNotes("## Changes\n- One\n- Two\n## Install\nUnzip it."));
    }
}

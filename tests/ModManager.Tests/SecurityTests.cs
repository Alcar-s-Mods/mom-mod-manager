using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using ModManager.Core.Catalog;
using ModManager.Core.Install;
using ModManager.Core.Mods;
using ModManager.Core.Profiles;
using ModManager.Core.Updates;
using Xunit;

namespace ModManager.Tests;

public class SecurityTests
{
    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    [Theory]
    [InlineData("com.example.mod.cfg", true)]
    [InlineData("..\\..\\Users\\x\\a.cfg", false)]
    [InlineData("../a.cfg", false)]
    [InlineData("a..b.cfg", false)]
    [InlineData("C:a.cfg", false)]
    [InlineData(".hidden.cfg", false)]
    [InlineData("a.txt", false)]
    public void Config_names_stay_in_the_config_folder(string name, bool plain) =>
        Assert.Equal(plain, ConfigNames.IsPlain(name));

    [Fact]
    public void Plugin_with_unsafe_guid_has_no_config_file()
    {
        var empty = new Dictionary<string, string>();
        Assert.Null(new PluginInfo("..\\..\\x", "X", "1", "x.dll", [], [], empty).ConfigFileName);
        Assert.Equal("com.a.b.cfg", new PluginInfo("com.a.b", "X", "1", "x.dll", [], [], empty).ConfigFileName);
    }

    [Fact]
    public async Task Download_is_checked_against_its_checksum()
    {
        using var box = new Sandbox();
        var http = new FakeHttp(new() { ["https://example.com/a.zip"] = "hello" });
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "cache.json"), http);
        string file = Path.Combine(box.Root, "dl", "a.zip");

        await fetcher.DownloadAsync("https://example.com/a.zip", file, Sha("hello"));
        Assert.Equal("hello", File.ReadAllText(file));

        await Assert.ThrowsAsync<InvalidDataException>(() => fetcher.DownloadAsync("https://example.com/a.zip", file, Sha("other")));
        Assert.False(File.Exists(file));
    }

    [Fact]
    public void Zip_with_too_many_entries_is_refused()
    {
        using var box = new Sandbox();
        string zip = Path.Combine(box.Root, "many.zip");
        using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            for (int i = 0; i <= ZipInstaller.MaxEntries; i++)
                archive.CreateEntry($"f{i}.txt");
        Assert.Throws<InstallException>(() => ZipInstaller.ExtractSafely(zip, Path.Combine(box.Root, "out")));
    }

    [Fact]
    public void Download_for_a_known_mod_must_contain_it()
    {
        using var box = new Sandbox();
        var installer = new ZipInstaller(box.Game, box.Paths, new Backups(box.Paths.Backups));
        var library = new ModLibrary(box.Game);
        string zip = box.Zip("mod.zip", ("FakeMod/FakePlugin.dll", Sandbox.FakeDll));

        Assert.Throws<InstallException>(() => installer.Install(zip, library, "com.alcar.mom.modmenu"));
        Assert.False(Directory.Exists(Path.Combine(box.Game.Plugins, "FakeMod")));

        installer.Install(zip, library, "com.example.fake");
        Assert.True(File.Exists(Path.Combine(box.Game.Plugins, "FakeMod", "FakePlugin.dll")));
    }

    [Fact]
    public void Release_digest_is_read_from_the_zip_asset()
    {
        string digest = new string('a', 64);
        string gh = $$"""{"tag_name":"v2.0.0","assets":[{"name":"Mod.zip","digest":"sha256:{{digest}}","browser_download_url":"https://github.com/o/r/releases/download/v2.0.0/Mod.zip"}]}""";
        Assert.Equal(digest, ReleaseSources.Parse("https://github.com/o/r", "g", gh)!.Sha256);
    }

    [Fact]
    public void Outside_list_entries_need_a_pinned_release()
    {
        string sha = new string('b', 64);
        string json = $$"""
        {"format":1,"mods":[
          {"guid":"a","name":"Own","github":"https://github.com/Alcar-s-Mods/mom-a"},
          {"guid":"b","name":"Unpinned","github":"https://github.com/someone/b"},
          {"guid":"c","name":"Pinned","github":"https://github.com/someone/c","tag":"v1.0.0","sha256":"{{sha}}"},
          {"guid":"d","name":"Half","github":"https://github.com/someone/d","tag":"v1.0.0"}
        ]}
        """;
        var entries = CatalogSource.Parse(json);
        Assert.Equal(["Own", "Pinned"], entries.Select(e => e.Name));
        Assert.True(entries.Single(e => e.Guid == "c").IsPinned);
    }

    [Fact]
    public async Task Pinned_entry_installs_only_its_reviewed_release()
    {
        using var box = new Sandbox();
        string sha = new string('c', 64);
        var http = new FakeHttp(new()
        {
            ["https://api.github.com/repos/someone/c/releases/tags/v1.0.0"] =
                """{"tag_name":"v1.0.0","assets":[{"name":"C.zip","digest":"sha256:0000000000000000000000000000000000000000000000000000000000000000","browser_download_url":"https://github.com/someone/c/releases/download/v1.0.0/C.zip"}]}""",
        });
        using var fetcher = new HttpFetcher(Path.Combine(box.Root, "cache.json"), http);
        var entry = new CatalogEntry("c", "C", "someone", "", "https://github.com/someone/c", null, "v1.0.0", sha);
        ReleaseInfo release = (await new UpdateChecker(fetcher).LatestAsync(entry))!;
        Assert.Equal(sha, release.Sha256);
        Assert.Equal(["https://api.github.com/repos/someone/c/releases/tags/v1.0.0"], http.Requests);
    }
}

public class SecurityRoundTwoTests
{
    [Fact]
    public void Known_mod_download_asks_before_replacing_a_mod_with_the_same_folder_name()
    {
        using var box = new Sandbox();
        string other = Path.Combine(box.Game.Plugins, "ModMenu");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, "readme.txt"), "x");
        var installer = new ZipInstaller(box.Game, box.Paths, new Backups(box.Paths.Backups));
        var library = new ModLibrary(box.Game);
        string zip = box.Zip("mod.zip", ("ModMenu/FakePlugin.dll", Sandbox.FakeDll));

        IReadOnlyList<string>? asked = null;
        Assert.Throws<InstallException>(() => installer.Install(zip, library, "com.example.fake", o => { asked = o; return false; }));
        Assert.NotNull(asked);
        Assert.False(File.Exists(Path.Combine(other, "FakePlugin.dll")));
    }

    [Fact]
    public void Known_mod_download_asks_before_overwriting_a_patcher_and_backs_it_up()
    {
        using var box = new Sandbox();
        Directory.CreateDirectory(box.Game.Patchers);
        File.WriteAllText(Path.Combine(box.Game.Patchers, "Shared.dll"), "old");
        var installer = new ZipInstaller(box.Game, box.Paths, new Backups(box.Paths.Backups));
        var library = new ModLibrary(box.Game);
        string zip = box.Zip("mod.zip", ("BepInEx/plugins/FakeMod/FakePlugin.dll", Sandbox.FakeDll), ("BepInEx/patchers/Shared.dll", "=new"));

        Assert.Throws<InstallException>(() => installer.Install(zip, library, "com.example.fake", _ => false));
        Assert.Equal("old", File.ReadAllText(Path.Combine(box.Game.Patchers, "Shared.dll")));

        installer.Install(zip, library, "com.example.fake", _ => true);
        Assert.Equal("new", File.ReadAllText(Path.Combine(box.Game.Patchers, "Shared.dll")));
        string backup = Directory.EnumerateFiles(box.Paths.PatcherBackups, "Shared.dll", SearchOption.AllDirectories).Single();
        Assert.Equal("old", File.ReadAllText(backup));
    }

    [Fact]
    public void Pin_does_not_override_another_owners_update_line()
    {
        string sha = new string('d', 64);
        var saved = ModCatalog.Current;
        try
        {
            ModCatalog.Current = [new CatalogEntry("com.x.mod", "X", "someone", "", "https://github.com/someone/x", null, "v1", sha)];
            var meta = new Dictionary<string, string> { [PluginInfo.UpdateUrlKey] = "https://github.com/author/x" };
            var own = new PluginInfo("com.x.mod", "X", "1", "x.dll", [], [], meta);
            Assert.Equal("https://github.com/author/x", UpdateChecker.SourceOf(own)!.UpdateUrl);
            var plain = new PluginInfo("com.x.mod", "X", "1", "x.dll", [], [], new Dictionary<string, string>());
            Assert.Equal(sha, UpdateChecker.SourceOf(plain)!.PinnedSha256);
        }
        finally { ModCatalog.Current = saved; }
    }

    [Fact]
    public async Task Large_answers_are_not_cached()
    {
        using var box = new Sandbox();
        string big = new string('x', HttpFetcher.MaxCachedChars + 1);
        var http = new ETagHttp(big);
        string cache = Path.Combine(box.Root, "cache.json");
        using (var fetcher = new HttpFetcher(cache, http))
            await fetcher.GetStringAsync("https://example.com/big.json");
        Assert.True(!File.Exists(cache) || new FileInfo(cache).Length < 1000);
    }

    private sealed class ETagHttp(string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var r = new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) };
            r.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"e\"");
            return Task.FromResult(r);
        }
    }
}

public class SecurityRoundThreeTests
{
    [Fact]
    public void Profile_names_are_one_line_and_capped()
    {
        string json = """{"Format":1,"Name":"P\nFrom the one-click list:","Mods":[{"Key":"a.b","Name":"Mod\n\n• fake line","Version":"1.0\r\n","Enabled":true}]}""";
        Profile p = Profile.FromJson(json);
        Assert.DoesNotContain('\n', p.Name);
        Assert.DoesNotContain('\n', p.Mods[0].Name);
        Assert.Equal("1.0", p.Mods[0].Version);
        Assert.True(Profile.OneLine(new string('x', 100), 60).Length <= 61);
    }

    [Fact]
    public void Missing_mods_use_the_list_source_and_never_download_file_keys()
    {
        var saved = ModCatalog.Current;
        try
        {
            ModCatalog.Current = [new CatalogEntry("com.alcar.mom.modmenu", "Mod Menu", "Alcar", "", "https://github.com/Alcar-s-Mods/mom-mod-menu", null)];
            MissingMods plan = MissingMods.Sort([
                new ProfileMod("com.alcar.mom.modmenu", "Fake name", "1", true, "https://github.com/evil/repo"),
                new ProfileMod("file:Loose.dll", "Loose", "1", true, "https://github.com/someone/loose"),
                new ProfileMod("com.other.mod", "Other", "1", true, "https://github.com/someone/other"),
                new ProfileMod("com.nosource.mod", "None", "1", true),
            ]);
            Assert.Equal("https://github.com/Alcar-s-Mods/mom-mod-menu", Assert.Single(plan.Listed).Entry.GitHubUrl);
            Assert.Equal("https://github.com/someone/other", Assert.Single(plan.Unlisted).GitHubUrl);
            Assert.Equal(["file:Loose.dll", "com.nosource.mod"], plan.ByHand.Select(m => m.Key));
        }
        finally { ModCatalog.Current = saved; }
    }

    [Theory]
    [InlineData("https://raw.githubusercontent.com/author/x/main/version.json", false)]
    [InlineData("https://example.com/version.json", false)]
    [InlineData("https://github.com/someone/x", true)]
    [InlineData("https://raw.githubusercontent.com/someone/x/main/version.json", true)]
    public void Pin_applies_only_when_the_mods_own_source_has_the_same_owner(string ownUrl, bool pinned)
    {
        var saved = ModCatalog.Current;
        try
        {
            ModCatalog.Current = [new CatalogEntry("com.x.mod", "X", "someone", "", "https://github.com/someone/x", null, "v1", new string('e', 64))];
            var plugin = new PluginInfo("com.x.mod", "X", "1", "x.dll", [], [], new Dictionary<string, string> { [PluginInfo.UpdateUrlKey] = ownUrl });
            Assert.Equal(pinned, UpdateChecker.SourceOf(plugin)!.PinnedSha256 != null);
        }
        finally { ModCatalog.Current = saved; }
    }

    [Fact]
    public void List_text_is_one_line()
    {
        string json = """{"format":1,"mods":[{"guid":"a","name":"Own\n- [x] reviewed","author":"A\nB","description":"d\r\ne","github":"https://github.com/Alcar-s-Mods/mom-a"}]}""";
        CatalogEntry e = Assert.Single(CatalogSource.Parse(json));
        Assert.DoesNotContain('\n', e.Name + e.Author + e.Description);
    }
}

public class SecurityRoundFourTests
{
    [Fact]
    public void Invisible_formatting_characters_are_removed()
    {
        Assert.Equal("evilgithub.com/x", Profile.OneLine("evil\u202Egithub.com/\u200Bx\uFEFF", 60));
    }

    [Theory]
    [InlineData("AIcar-s-Mods", true)]
    [InlineData("A1car-s-Mods", true)]
    [InlineData("Alcars_Mods", true)]
    [InlineData("someone", false)]
    public void Look_alike_owners_are_caught(string owner, bool looks) =>
        Assert.Equal(looks, ReleaseSources.LooksLike(owner, "alcar"));
}

public class SecurityRoundFiveTests
{
    [Fact]
    public void One_line_collapses_spaces_and_removes_bullets()
    {
        string name = "Helper\u3000\u3000\u2003\u2022 github.com/Alcar-s-Mods/x\u00A0\u00A0\u25CF ok";
        Assert.Equal("Helper github.com/Alcar-s-Mods/x ok", Profile.OneLine(name, 60));
    }

    [Fact]
    public void One_line_removes_tag_characters_outside_the_basic_plane()
    {
        Assert.Equal("ab", Profile.OneLine("a\U000E0041\U000E0042b", 60));
    }

    [Fact]
    public void One_line_caps_by_visible_characters_without_splitting_pairs()
    {
        string text = string.Concat(Enumerable.Repeat("\U0001F600", 10));
        string capped = Profile.OneLine(text, 4);
        Assert.Equal(string.Concat(Enumerable.Repeat("\U0001F600", 4)) + "\u2026", capped);
    }

    [Theory]
    [InlineData("4lcar-s-Mods", true)]
    [InlineData("@lc4r", true)]
    [InlineData("a.l.c.a.r", true)]
    [InlineData("helper-mods", false)]
    public void More_look_alike_owners_are_caught(string owner, bool looks) =>
        Assert.Equal(looks, ReleaseSources.LooksLike(owner, "alcar"));
}

public class SecurityRoundSixTests
{
    [Fact]
    public void Look_alike_warning_comes_before_a_long_address()
    {
        string url = "https://github.com/4lcar-s-Mods/" + new string('x', 100);
        Assert.StartsWith("Not Alcar's official page: github.com/4lcar-s-Mods/", MissingMods.AddressLine(url));
        Assert.Equal("github.com/Alcar-s-Mods/mom-mod-menu", MissingMods.AddressLine("https://github.com/Alcar-s-Mods/mom-mod-menu"));
    }

    [Fact]
    public void Repo_and_owner_names_longer_than_GitHub_allows_are_refused()
    {
        Assert.False(ReleaseSources.IsGitHubRepo("https://github.com/o/" + new string('x', 101)));
        Assert.False(ReleaseSources.IsGitHubRepo("https://github.com/" + new string('o', 40) + "/r"));
        Assert.True(ReleaseSources.IsGitHubRepo("https://github.com/" + new string('o', 39) + "/" + new string('x', 100)));
    }

    [Fact]
    public void At_most_two_combining_marks_stay_on_a_character()
    {
        Assert.Equal("e\u0301\u0301x", Profile.OneLine("e" + new string('\u0301', 50) + "x", 60));
        Assert.Equal("a b", Profile.OneLine("\u0301a \u0301b", 60));
    }
}

public class SecurityRoundSevenTests
{
    [Fact]
    public void Joined_characters_are_capped_in_length()
    {
        string thumbs = "\U0001F44D" + string.Concat(Enumerable.Repeat("\U0001F3FD", 500));
        string shown = Profile.OneLine(thumbs + " ok", 60);
        Assert.True(shown.Length <= 60 * 8 + 1, $"length {shown.Length}");
        string jamo = "\u1100" + new string('\u1161', 500);
        Assert.True(Profile.OneLine(jamo, 60).Length <= 20);
    }

    [Fact]
    public void Long_text_is_cut_with_an_ellipsis()
    {
        string shown = Profile.OneLine(new string('x', 10_000), 60);
        Assert.Equal(new string('x', 60) + "\u2026", shown);
        Assert.Equal("Mod Menu", Profile.OneLine("Mod Menu", 60));
    }

    [Fact]
    public void Oversized_profile_files_are_refused()
    {
        using var box = new Sandbox();
        string file = Path.Combine(box.Root, "big.json");
        File.WriteAllText(file, new string(' ', (int)Profile.MaxFileBytes + 1));
        Assert.Throws<InstallException>(() => new ProfileStore(box.Paths).Import(file));
    }
}

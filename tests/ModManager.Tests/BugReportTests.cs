using ModManager.Core;
using Xunit;

namespace ModManager.Tests;

public class BugReportTests
{
    private static ReportInput Input(IReadOnlyList<LogLine> log) => new(
        "0.1.0", "Windows 11", "Steam build 123", "5.4.23.6", true,
        [new ReportMod("Schedule Fix", "1.0.1", "com.alcar.mom.schedulefix", "Enabled", ["Needs com.x, which isn't installed or is disabled."]),
         new ReportMod("Another", "", "com.y", "Disabled", [])],
        log, [@"D:\SteamLibrary\steamapps\common\MindOverMagic"]);

    [Fact]
    public void Lists_versions_mods_and_problems()
    {
        string report = BugReport.Build(Input([]));
        Assert.Contains("BepInEx: 5.4.23.6", report);
        Assert.Contains("- Another [com.y] Disabled", report);
        Assert.Contains("- Schedule Fix 1.0.1 [com.alcar.mom.schedulefix] Enabled", report);
        Assert.Contains("! Needs com.x", report);
        Assert.Contains("no errors or warnings", report);
    }

    [Fact]
    public void Removes_game_folder_and_user_name()
    {
        string report = BugReport.Build(Input([
            new LogLine(1, LogLevel.Error, @"[Error  : Thing] failed in D:\SteamLibrary\steamapps\common\MindOverMagic\BepInEx\plugins\a.dll"),
            new LogLine(2, LogLevel.Error, @"  at C:\Users\SomeName\AppData\x.cs"),
            new LogLine(3, LogLevel.Info, "[Info   : BepInEx] fine")]));
        Assert.Contains(@"<game folder>\BepInEx\plugins\a.dll", report);
        Assert.Contains(@"C:\Users\<user>\AppData", report);
        Assert.DoesNotContain("SomeName", report);
        Assert.DoesNotContain("fine", report);
    }

    [Fact]
    public void Keeps_only_the_newest_log_lines()
    {
        var log = Enumerable.Range(1, 100).Select(i => new LogLine(i, LogLevel.Warning, $"w{i}")).ToList();
        IReadOnlyList<string> lines = BugReport.ErrorLines(log);
        Assert.Equal(BugReport.MaxLogLines + 1, lines.Count);
        Assert.Equal("w100", lines[^1]);
        Assert.Equal("(earlier lines left out)", lines[0]);
    }

    [Fact]
    public void Includes_manager_problems()
    {
        string report = BugReport.Build(Input([]) with { ManagerProblems = ["[2026-12-20 10:00:00] Error: Install failed."] });
        Assert.Contains("Mod Manager warnings and errors:", report);
        Assert.Contains("Install failed.", report);
    }
}

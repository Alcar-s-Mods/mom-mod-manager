using ModManager.Core;
using Xunit;

namespace ModManager.Tests;

public class AppLogTests
{
    [Fact]
    public void Records_problems_and_rolls_over()
    {
        string folder = Path.Combine(Path.GetTempPath(), "mm-applog-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        AppLog.Start(folder);
        AppLog.Info("Installed X.");
        AppLog.Error("Install failed.", new InvalidOperationException("boom"));
        IReadOnlyList<string> problems = AppLog.RecentProblems(10);
        Assert.Single(problems);
        Assert.Contains("Install failed.", problems[0]);
        Assert.Contains("boom", problems[0]);

        File.AppendAllText(AppLog.File!, new string('x', (int)AppLog.MaxBytes + 1));
        AppLog.Info("After roll over.");
        Assert.True(File.Exists(AppLog.OldFile));
        Assert.True(new FileInfo(AppLog.File!).Length < 200);
    }
}

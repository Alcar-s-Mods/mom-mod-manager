using ModManager.Core.Updates;
using Xunit;

namespace ModManager.Tests;

public class NotesHistoryTests
{
    private static NotesHistory Make() => new(Path.Combine(Path.GetTempPath(), $"mm-notes-{Guid.NewGuid():N}.json"));

    [Fact]
    public void Shows_notes_for_the_installed_version_for_two_weeks()
    {
        NotesHistory history = Make();
        var when = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        history.Record("com.a", new Version(1, 1, 0), "• Fixed it", when);
        Assert.Equal("• Fixed it", history.Recent("com.a", "1.1.0", when.AddDays(3)));
        Assert.Null(history.Recent("com.a", "1.0.0", when.AddDays(3)));
        Assert.Null(history.Recent("com.a", "1.1.0", when.AddDays(15)));
        Assert.Null(history.Recent("com.b", "1.1.0", when));
    }
}

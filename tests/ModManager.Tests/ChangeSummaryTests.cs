using ModManager.Core;
using Xunit;

namespace ModManager.Tests;

public class ChangeSummaryTests
{
    private static Dictionary<string, string> D(params (string, string)[] items) => items.ToDictionary(i => i.Item1, i => i.Item2);

    [Fact]
    public void Same_lists_have_no_changes() =>
        Assert.Equal("No changes", ChangeSummary.Describe(D(("a", "1")), D(("a", "1")), "save", "saves"));

    [Fact]
    public void Lists_new_changed_and_removed() =>
        Assert.Equal("2 new saves, 1 changed, 1 removed",
            ChangeSummary.Describe(D(("a", "1"), ("b", "1"), ("c", "1")), D(("a", "2"), ("b", "1"), ("d", "1"), ("e", "1")), "save", "saves"));

    [Fact]
    public void First_part_names_the_item() =>
        Assert.Equal("1 mod removed", ChangeSummary.Describe(D(("a", "1")), D(), "mod", "mods"));
}

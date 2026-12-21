using ModManager.Core.Saves;
using Xunit;

namespace ModManager.Tests;

public class SaveTests
{
    private static string MakeSave(string root, string school, string file, string content)
    {
        string folder = Path.Combine(root, "70492515", school);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, file);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Lists_schools_without_guids()
    {
        using var box = new Sandbox();
        string saves = Path.Combine(box.Root, "saves");
        MakeSave(saves, "Bonefang Towers babf2e8d-9fc0-4469-b7e1-b074f8abec59", "Bonefang Towers.sav", "a");
        MakeSave(saves, "Bonefang Towers babf2e8d-9fc0-4469-b7e1-b074f8abec59", "Autosave 1.sav", "b");
        MakeSave(saves, "Our Skeleton's Nest 732fe8c7-45fe-436d-a597-68b85860749b", "Our Skeleton's Nest.sav", "c");
        Directory.CreateDirectory(Path.Combine(saves, "70492515", "Empty 732fe8c7-45fe-436d-a597-68b85860749c"));
        var schools = SaveLibrary.Schools(saves);
        Assert.Equal(2, schools.Count);
        Assert.Contains(schools, s => s.Name == "Bonefang Towers" && s.Saves.Count == 2);
        Assert.Contains(schools, s => s.Name == "Our Skeleton's Nest");
        Assert.Empty(SaveLibrary.Schools(Path.Combine(box.Root, "missing")));
    }

    [Fact]
    public void Backs_up_and_restores()
    {
        using var box = new Sandbox();
        string saves = Path.Combine(box.Root, "saves");
        string a = MakeSave(saves, "A 11111111-1111-1111-1111-111111111111", "A.sav", "old");
        string b = MakeSave(saves, "B 22222222-2222-2222-2222-222222222222", "B.sav", "bee");
        var store = new SaveBackups(Path.Combine(box.Root, "backups"));

        SaveBackup all = store.Create(saves, null, "Manual", automatic: false)!;
        Assert.Equal("All schools", all.Scope);
        School schoolA = SaveLibrary.Schools(saves).First(s => s.Name == "A");
        SaveBackup one = store.Create(saves, schoolA, "Manual", automatic: false, DateTime.Now.AddSeconds(1))!;
        Assert.Equal("A", one.Scope);
        Assert.Equal(2, store.List().Count);

        File.WriteAllText(a, "new");
        File.Delete(b);
        Assert.Equal(1, store.Restore(one, saves));
        Assert.Equal("old", File.ReadAllText(a));
        Assert.False(File.Exists(b));
        Assert.Equal(2, store.Restore(all, saves));
        Assert.Equal("bee", File.ReadAllText(b));
    }

    [Fact]
    public void Prunes_only_automatic_backups()
    {
        using var box = new Sandbox();
        string saves = Path.Combine(box.Root, "saves");
        MakeSave(saves, "A 11111111-1111-1111-1111-111111111111", "A.sav", "x");
        var store = new SaveBackups(Path.Combine(box.Root, "backups"));
        DateTime t = new(2026, 12, 16, 10, 0, 0);
        store.Create(saves, null, "Manual", false, t);
        for (int i = 1; i <= 4; i++)
            store.Create(saves, null, "Before installing", true, t.AddMinutes(i));
        store.PruneAutomatic(2);
        Assert.Equal(3, store.List().Count);
        Assert.Equal(t.AddMinutes(4), store.LastAutomatic());
        Assert.Single(store.List(), b => !b.Automatic);
    }

    [Fact]
    public void Restore_ignores_paths_outside_the_saves_folder()
    {
        using var box = new Sandbox();
        string zip = Path.Combine(box.Root, "evil.zip");
        using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(z.CreateEntry("../outside.sav").Open())) w.Write("x");
            using (var w = new StreamWriter(z.CreateEntry("backup.json").Open())) w.Write("{}");
        }
        var backup = new SaveBackup(zip, DateTime.Now, "x", "x", false, 0);
        Assert.Equal(0, new SaveBackups(box.Root).Restore(backup, Path.Combine(box.Root, "saves")));
        Assert.False(File.Exists(Path.Combine(box.Root, "outside.sav")));
    }

    [Fact]
    public void Knows_when_backup_is_up_to_date()
    {
        using var box = new Sandbox();
        string saves = Path.Combine(box.Root, "saves");
        string a = MakeSave(saves, "A 11111111-1111-1111-1111-111111111111", "A.sav", "x");
        var store = new SaveBackups(Path.Combine(box.Root, "backups"));
        Assert.False(store.IsUpToDate(saves));
        store.Create(saves, null, "Before installing", true);
        Assert.True(store.IsUpToDate(saves));
        File.WriteAllText(a, "changed");
        File.SetLastWriteTime(a, DateTime.Now.AddMinutes(1));
        Assert.False(store.IsUpToDate(saves));
        Assert.True(store.TotalBytes() > 0);
    }
}

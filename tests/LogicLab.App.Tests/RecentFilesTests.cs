namespace LogicLab.App.Tests;

public class RecentFilesTests
{
    private static string Fake(string name) => Path.Combine(Path.GetTempPath(), "logiclab-recent", name);

    [Fact]
    public void NewestFirstWithoutDuplicates()
    {
        var recent = new RecentFiles(Ui.TempStorePath());
        recent.Add(Fake("a.logic"));
        recent.Add(Fake("b.logic"));
        recent.Add(Fake("a.logic"));
        Assert.Equal([Fake("a.logic"), Fake("b.logic")], recent.Paths);
    }

    [Fact]
    public void KeepsOnlyTheMostRecentTen()
    {
        var recent = new RecentFiles(Ui.TempStorePath());
        for (int i = 0; i < 15; i++) recent.Add(Fake($"{i}.logic"));
        Assert.Equal(RecentFiles.Capacity, recent.Paths.Count);
        Assert.Equal(Fake("14.logic"), recent.Paths[0]);
        Assert.Equal(Fake("5.logic"), recent.Paths[^1]);
    }

    [Fact]
    public void PersistsBetweenSessions()
    {
        var store = Ui.TempStorePath();
        var first = new RecentFiles(store);
        first.Add(Fake("x.logic"));
        first.Add(Fake("y.logic"));
        first.Remove(Fake("x.logic"));

        var second = new RecentFiles(store);
        Assert.Equal([Fake("y.logic")], second.Paths);

        second.Clear();
        Assert.Empty(new RecentFiles(store).Paths);
    }

    [Fact]
    public void CorruptStoreIsIgnored()
    {
        var store = Ui.TempStorePath();
        Directory.CreateDirectory(Path.GetDirectoryName(store)!);
        File.WriteAllText(store, "{ not json");
        var recent = new RecentFiles(store);
        Assert.Empty(recent.Paths);
        recent.Add(Fake("ok.logic"));
        Assert.Single(new RecentFiles(store).Paths);
    }
}

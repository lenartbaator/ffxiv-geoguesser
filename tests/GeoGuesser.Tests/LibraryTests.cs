using GeoGuesser.Core;
using Xunit;

public class EventLibraryTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "geoguesser-tests-" + Guid.NewGuid());

    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    [Fact]
    public void CreateUsesDefaultsAndUniqueNames()
    {
        var lib = new EventLibrary(dir);
        var defaults = new EventDef { Margin = 3.5, Points = [5, 3, 1], ReplyMode = ReplyMode.Auto };
        var a = lib.Create(defaults, DateTime.UtcNow);
        var b = lib.Create(defaults, DateTime.UtcNow);
        Assert.Equal("New event", a.Event.Name);
        Assert.Equal("New event 2", b.Event.Name);
        Assert.Equal(3.5, a.Event.Margin);
        Assert.Equal([5, 3, 1], a.Event.Points);
        Assert.Equal(ReplyMode.Auto, a.Event.ReplyMode);
    }

    [Fact]
    public void CopyKeepsRoundsButNotResults()
    {
        var lib = new EventLibrary(dir);
        var src = lib.Create(new EventDef(), DateTime.UtcNow);
        src.Event.Rounds.Add(new RoundDef { Zone = "Mor Dhona", X = 10, Y = 10 });
        src.Sync();
        src.StartRound(0, DateTime.UtcNow);
        src.Submit("A B@Odin", "Mor Dhona 10 10", DateTime.UtcNow);

        var copy = lib.Copy(src, DateTime.UtcNow);
        Assert.NotEqual(src.Id, copy.Id);
        Assert.Equal("New event (copy)", copy.Event.Name);
        Assert.Single(copy.Event.Rounds);
        Assert.Equal(0, copy.RoundsPlayed);
        copy.Event.Rounds[0].X = 99;
        Assert.Equal(10, src.Event.Rounds[0].X);
    }

    [Fact]
    public void SavedEventsReloadAndDeleteRemovesFile()
    {
        var lib = new EventLibrary(dir);
        var s = lib.Create(new EventDef(), DateTime.UtcNow);
        s.Event.Name = "Friday";
        lib.SaveAll(DateTime.UtcNow);

        var reloaded = new EventLibrary(dir);
        reloaded.Load();
        Assert.Equal("Friday", Assert.Single(reloaded.Events).Event.Name);

        reloaded.Delete(reloaded.Events[0]);
        Assert.Empty(Directory.GetFiles(dir, "*.json"));
    }

    [Fact]
    public void ModifiedOnlyChangesWhenContentChanges()
    {
        var lib = new EventLibrary(null);
        var t0 = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var s = lib.Create(new EventDef(), t0);
        Assert.False(lib.Save(s, t0.AddHours(1)));
        Assert.Equal(t0, s.Modified);
        s.Event.Name = "Renamed";
        Assert.True(lib.Save(s, t0.AddHours(2)));
        Assert.Equal(t0.AddHours(2), s.Modified);
    }

    [Fact]
    public void ResetResultsKeepsEvent()
    {
        var s = new Session();
        s.Event.Rounds.Add(new RoundDef { Zone = "Z", X = 1, Y = 1 });
        s.Sync();
        s.StartRound(0, DateTime.UtcNow);
        s.ResetResults();
        Assert.Equal(-1, s.CurrentRound);
        Assert.Equal(0, s.RoundsPlayed);
        Assert.Single(s.Event.Rounds);
        Assert.Single(s.Results);
    }
}

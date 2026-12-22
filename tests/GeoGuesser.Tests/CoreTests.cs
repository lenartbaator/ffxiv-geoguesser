using GeoGuesser.Core;
using Xunit;

public class CoreTests
{
    [Theory]
    [InlineData("12.3, 14.5", 12.3, 14.5, null)]
    [InlineData("x:12.3 y:14.5", 12.3, 14.5, null)]
    [InlineData("(12.3 14.5)", 12.3, 14.5, null)]
    [InlineData("Mor Dhona 12.3/14.5", 12.3, 14.5, "Mor Dhona")]
    [InlineData("Mor Dhona (X: 9,5 Y: 11,2)", 9.5, 11.2, "Mor Dhona")]
    public void Parses(string text, double x, double y, string? zone)
    {
        Assert.True(CoordParser.TryParse(text, out var r));
        Assert.Equal(x, r.X); Assert.Equal(y, r.Y); Assert.Equal(zone, r.Zone);
    }

    [Fact] public void RejectsChatter() => Assert.False(CoordParser.TryParse("hello, where is it?", out _));

    static Session Make(bool requireZone = false)
    {
        var s = new Session { Event = new EventDef { RequireZone = requireZone } };
        s.Event.Rounds.Add(new RoundDef { Zone = "Mor Dhona", X = 10, Y = 10 });
        s.Event.Rounds.Add(new RoundDef { Zone = "Gridania", X = 20, Y = 20 });
        s.Sync();
        return s;
    }

    [Fact]
    public void TopThreeInArrivalOrder()
    {
        var s = Make(); var t = DateTime.UtcNow;
        s.StartRound(0, t);
        Assert.False(s.Submit("A", "30 30", t)!.Correct);
        foreach (var p in new[] { "B", "C", "D", "E" }) s.Submit(p, "10.5 10", t);
        s.Submit("B", "10 10", t); // already a winner
        Assert.Equal(["B", "C", "D"], s.Results[0].Winners);
        Assert.Equal(3, s.Standings()[0].Total);
    }

    [Fact]
    public void WrongZoneRejected_AndResubmitAllowed()
    {
        var s = Make(); s.StartRound(0, DateTime.UtcNow);
        Assert.False(s.Submit("A", "Gridania 10 10", DateTime.UtcNow)!.Correct);
        Assert.True(s.Submit("A", "Mor Dhona 10 10", DateTime.UtcNow)!.Correct);
    }

    [Fact] public void RequireZone() { var s = Make(true); s.StartRound(0, DateTime.UtcNow); Assert.False(s.Submit("A", "10 10", DateTime.UtcNow)!.Correct); }

    [Fact] public void IgnoredWhenClosed() { var s = Make(); Assert.Null(s.Submit("A", "10 10", DateTime.UtcNow)); s.StartRound(0, DateTime.UtcNow); s.StopRound(); Assert.Null(s.Submit("A", "10 10", DateTime.UtcNow)); }

    [Fact]
    public void ManualOverrideAndTotals()
    {
        var s = Make(); var t = DateTime.UtcNow;
        s.StartRound(0, t); s.Submit("A", "15 15", t); s.Submit("B", "10 10", t); s.Accept(0, "A");
        Assert.Equal(["B", "A"], s.Results[0].Winners.OrderBy(w => w).Reverse().ToList());
        s.Reject(0, "B");
        Assert.Equal(["A"], s.Results[0].Winners);
        s.StartRound(1, t); s.Submit("A", "20 20", t);
        var st = s.Standings();
        Assert.Equal(("A", 6), (st[0].Player, st[0].Total));
        Assert.Contains("Final results", Announcer.Standings(s, true));
    }

    [Fact]
    public void ReplyText()
    {
        var s = Make(); s.StartRound(0, DateTime.UtcNow); s.Submit("Foo Bar@Odin", "10 10", DateTime.UtcNow);
        Assert.Equal(1, s.PlaceOf(0, "Foo Bar@Odin"));
        s.Event.ReplyTemplate = "{player}: {place} in {round}/{rounds}";
        Assert.Equal("Foo Bar: 1st in 1/2", Announcer.Reply(s.Event, "Foo Bar@Odin", 1, 0));
        Assert.Contains("too late", Announcer.Reply(s.Event, "X@Y", 0, 0));
    }
}

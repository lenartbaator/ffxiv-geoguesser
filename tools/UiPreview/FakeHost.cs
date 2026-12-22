using GeoGuesser;
using GeoGuesser.Core;
using Hexa.NET.ImGui;

namespace UiPreview;

/// <summary>Stand-in for the plugin: in-memory state, simulated tells and fake game services.</summary>
public sealed class FakeHost : IUiHost
{
    private static readonly string[] Players =
        ["Lenart Baator@Odin", "Aria Moonwhisper@Odin", "Kenji Hoshino@Odin", "Mira Stormveil@Odin", "Tobias Rune@Odin", "Sasha Ironwood@Odin"];

    private static readonly (string Zone, double X, double Y)[] Places =
    [
        ("Middle La Noscea", 21.4, 22.1), ("Western Thanalan", 12.2, 11.6), ("The Black Shroud", 18.0, 25.3),
        ("Coerthas Central Highlands", 31.7, 20.4), ("Mor Dhona", 22.5, 8.9), ("The Sea of Clouds", 14.8, 30.2),
        ("Azys Lla", 25.6, 13.7), ("Thavnair", 24.3, 16.1), ("Kozama'uka", 11.5, 28.4), ("Shaaloani", 9.8, 12.6),
    ];

    private readonly Random rng = new(42);
    private readonly string dir = Path.Combine(Path.GetTempPath(), "geoguesser-preview");

    public EventLibrary Library { get; } = new(null);
    public EventDef Defaults { get; } = new() { ReplyMode = ReplyMode.Manual };
    public Session? Current { get; private set; }
    public bool SettingsVisible { get; set; }
    public string ExportDir => Path.Combine(dir, "exports");
    public bool WindowVisible { get; private set; } = true;
    public List<string> GameChat { get; } = [];

    private Session Session => Current ?? throw new InvalidOperationException("No event open");

    public FakeHost()
    {
        Directory.CreateDirectory(dir);
        var now = DateTime.UtcNow;
        Seed("Friday Geoguesser", 10, now.AddDays(-2), now.AddHours(-3));
        Seed("FC Anniversary Special", 10, now.AddDays(-30), now.AddDays(-30));
        Seed("Beginner zones", 5, now.AddDays(-9), now.AddDays(-8));
        Seed("New event", 0, now.AddMinutes(-20), now.AddMinutes(-20));
        Library.Events[1].Event.ReplyMode = ReplyMode.Off;
        Current = Library.Events[1];
        PlayDemo(10);
        Current = null;
    }

    private void Seed(string name, int rounds, DateTime created, DateTime modified)
    {
        var ev = new EventDef { Name = name, ReplyMode = ReplyMode.Manual };
        for (var i = 0; i < rounds; i++)
            ev.Rounds.Add(new RoundDef
            {
                Name = $"Location {i + 1}", Zone = Places[i].Zone, X = Places[i].X, Y = Places[i].Y,
                ImageUrl = i < 8 ? $"C:\\Users\\Host\\Pictures\\FFXIV\\GeoGuesser\\{name}\\round-{i + 1}.png" : "",
            });
        var s = Library.Add(new Session { Event = ev, Created = created, Modified = modified });
        s.Sync();
    }

    public void OpenEvent(Session s) => Current = s;
    public void CloseEvent() => Current = null;

    public void LoadSample() { Current = Library.Events[0]; Current.ResetResults(); }
    public void LoadEmpty() => Current = Library.Events[3];

    public void StartRound(int index)
    {
        foreach (var other in Library.Events.Where(e => e != Current && e.IsRoundOpen)) other.StopRound();
        Session.StartRound(index, DateTime.UtcNow);
    }

    /// <summary>Simulates an incoming tell for the open round. kind: correct, near, wrong, zone, text.</summary>
    public void Tell(string kind, string? player = null)
    {
        if (!Session.IsRoundOpen) return;
        var r = Session.Event.Rounds[Session.CurrentRound];
        player ??= Players[rng.Next(Players.Length)];
        var text = kind switch
        {
            "correct" => $"{r.Zone} {r.X + Jitter(0.6):0.0} {r.Y + Jitter(0.6):0.0}",
            "near" => $"{r.Zone} {r.X + 1.5:0.0} {r.Y - 1.2:0.0}",
            "wrong" => $"{r.Zone} {r.X + 9:0.0} {r.Y - 7:0.0}",
            "zone" => $"Limsa Lominsa {r.X:0.0} {r.Y:0.0}",
            _ => "is this the right place?? 12.0",
        };
        var sub = Session.Submit(player, text, DateTime.UtcNow);
        if (sub is { Correct: true } && Session.Event.ReplyMode == ReplyMode.Auto) SendReply(Session, Session.CurrentRound, sub);
    }

    public void PlayDemo(int rounds)
    {
        for (var i = 0; i < Math.Min(rounds, Session.Event.Rounds.Count); i++)
        {
            StartRound(i);
            foreach (var p in Players.OrderBy(_ => rng.Next()).Take(4)) Tell(rng.Next(4) == 0 ? "wrong" : "correct", p);
            Tell("text", Players[0]);
            Session.StopRound();
        }
    }

    private double Jitter(double m) => (rng.NextDouble() * 2 - 1) * m;

    public void Save() { }

    public void SendReply(Session session, int round, Submission sub)
    {
        var place = session.PlaceOf(round, sub.Player);
        GameChat.Add($"/tell {sub.Player} {Announcer.Reply(session.Event, sub.Player, place, round)}");
        sub.Replied = true;
    }

    public (string Zone, uint Territory, double X, double Y)? CurrentMapPosition() => ("Mor Dhona", 156, 22.0, 9.0);

    public IReadOnlyList<(uint Id, string Name)> Zones() => Places.Select((p, i) => ((uint)i, p.Zone)).Append((100u, "Limsa Lominsa Lower Decks")).OrderBy(z => z.Item2).ToList();

    public async Task<IScreenshot> CaptureAsync()
    {
        await Task.Delay(500);
        return new FakeShot(dir);
    }

    public async Task CopyImageAsync(string source) => await Task.Delay(400);
    public void SetWindowVisible(bool visible) => WindowVisible = visible;
    public void LogError(Exception e, string message) => Console.Error.WriteLine($"{message}: {e}");
}

/// <summary>Draws a made-up landscape so cropping can be tried without the game.</summary>
public sealed class FakeShot(string dir) : IScreenshot
{
    public int Width => 1920;
    public int Height => 1080;

    public void Draw(System.Numerics.Vector2 size)
    {
        var p = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        System.Numerics.Vector2 At(float x, float y) => p + new System.Numerics.Vector2(x * size.X, y * size.Y);
        dl.AddRectFilled(At(0, 0), At(1, 0.6f), 0xFFE8B070);
        dl.AddRectFilled(At(0, 0.6f), At(1, 1), 0xFF3C8C46);
        dl.AddCircleFilled(At(0.8f, 0.2f), size.Y * 0.08f, 0xFF60E0FF);
        dl.AddRectFilled(At(0.2f, 0.4f), At(0.35f, 0.7f), 0xFF506890);
        dl.AddRectFilled(At(0.55f, 0.5f), At(0.7f, 0.75f), 0xFF405070);
        ImGui.Dummy(size);
    }

    public Task<string> SaveAsync(string eventName, string baseName, CropRect? crop)
    {
        var what = crop is { } c ? $" cropped {c.X:0},{c.Y:0} {c.W:0}x{c.H:0}" : " full";
        Console.WriteLine($"[preview] would save {baseName}{what}");
        return Task.FromResult(Path.Combine(dir, eventName, baseName + ".png"));
    }

    public void Dispose() { }
}

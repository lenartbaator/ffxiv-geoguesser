namespace GeoGuesser.Core;

public enum ReplyMode { Off, Manual, Auto }

public class RoundDef
{
    public string Name { get; set; } = "";
    public string Zone { get; set; } = "";
    public uint TerritoryId { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public string ImageUrl { get; set; } = "";
    public string Notes { get; set; } = "";
    public double? MarginOverride { get; set; }

    public bool IsReady => !string.IsNullOrWhiteSpace(Zone) && (X > 0 || Y > 0);
}

public class EventDef
{
    public string Name { get; set; } = "New event";
    public double Margin { get; set; } = 2.0;
    public int[] Points { get; set; } = [3, 2, 1];
    public bool RequireZone { get; set; } = true;
    public ReplyMode ReplyMode { get; set; } = ReplyMode.Off;
    public string ReplyTemplate { get; set; } = "Correct! You placed {place} in round {round}/{rounds}.";
    public string LateReplyTemplate { get; set; } = "Correct, but you were too late for a podium place in round {round}/{rounds}.";
    public List<RoundDef> Rounds { get; set; } = [];

    /// <summary>Copies margin, points, zone rule and reply settings (not name or rounds).</summary>
    public void ApplySettingsFrom(EventDef other)
    {
        Margin = other.Margin;
        Points = (int[])other.Points.Clone();
        RequireZone = other.RequireZone;
        ReplyMode = other.ReplyMode;
        ReplyTemplate = other.ReplyTemplate;
        LateReplyTemplate = other.LateReplyTemplate;
    }

    public IEnumerable<string> ReadyCheck()
    {
        if (Rounds.Count == 0) yield return "Event has no rounds.";
        for (var i = 0; i < Rounds.Count; i++)
        {
            var r = Rounds[i];
            if (!r.IsReady) yield return $"Round {i + 1}: missing answer.";
            if (string.IsNullOrWhiteSpace(r.ImageUrl)) yield return $"Round {i + 1}: missing image link.";
        }
    }
}

public class Submission
{
    public string Player { get; set; } = "";
    public string Raw { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public string? Zone { get; set; }
    public double Distance { get; set; }
    public bool Correct { get; set; }
    public bool ZoneMismatch { get; set; }
    public bool Overridden { get; set; }
    public bool Replied { get; set; }
    public DateTime Time { get; set; }
}

public class RoundResult
{
    public bool Started { get; set; }
    public bool Closed { get; set; }
    public DateTime? StartedAt { get; set; }
    public List<Submission> Submissions { get; set; } = [];
    /// <summary>Winners in placing order; index 0 = 1st.</summary>
    public List<string> Winners { get; set; } = [];
}

public record StandingRow(string Player, int Total, int[] PerRound, int Firsts);

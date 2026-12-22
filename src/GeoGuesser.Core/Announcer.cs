using System.Text;

namespace GeoGuesser.Core;

public static class Announcer
{
    private static readonly string[] Medals = ["🥇", "🥈", "🥉"];

    public static string Round(Session s, int index)
    {
        var r = s.Event.Rounds[index];
        var sb = new StringBuilder($"**Round {index + 1}{(r.Name.Length > 0 ? " – " + r.Name : "")}** – {r.Zone} ({r.X:0.0}, {r.Y:0.0})\n");
        var w = s.Results[index].Winners;
        if (w.Count == 0) sb.Append("No winners this round.");
        for (var i = 0; i < w.Count; i++)
            sb.Append($"{(i < 3 ? Medals[i] : (i + 1) + ".")} {w[i]} (+{s.Event.Points[i]})\n");
        return sb.ToString().TrimEnd();
    }

    /// <summary>Text for the tell that tells a player their guess was correct. Place is 1-based, or 0 if not on the podium.</summary>
    public static string Reply(EventDef ev, string player, int place, int round)
    {
        var name = player.Split('@')[0];
        var ordinal = place switch { 1 => "1st", 2 => "2nd", 3 => "3rd", _ => place + "th" };
        return (place > 0 ? ev.ReplyTemplate : ev.LateReplyTemplate)
            .Replace("{player}", name).Replace("{place}", ordinal)
            .Replace("{round}", (round + 1).ToString()).Replace("{rounds}", ev.Rounds.Count.ToString());
    }

    public static string Standings(Session s, bool final)
    {
        var sb = new StringBuilder(final ? $"🏆 **Final results – {s.Event.Name}**\n" : "**Current standings**\n");
        var rows = s.Standings();
        for (var i = 0; i < rows.Count; i++)
            sb.Append($"{(i < 3 ? Medals[i] : (i + 1) + ".")} {rows[i].Player} – {rows[i].Total} pts ({string.Join(" ", rows[i].PerRound)})\n");
        return sb.ToString().TrimEnd();
    }

    public static string Csv(Session s)
    {
        var sb = new StringBuilder("Player," + string.Join(",", Enumerable.Range(1, s.Event.Rounds.Count).Select(i => "R" + i)) + ",Total\n");
        foreach (var r in s.Standings())
            sb.Append($"\"{r.Player}\",{string.Join(",", r.PerRound)},{r.Total}\n");
        return sb.ToString();
    }
}

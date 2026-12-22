namespace GeoGuesser.Core;

public static class Scoring
{
    public static Submission Evaluate(EventDef ev, RoundDef round, string player, string raw, ParsedCoords c, DateTime now)
    {
        var margin = round.MarginOverride ?? ev.Margin;
        var dist = Math.Sqrt(Math.Pow(c.X - round.X, 2) + Math.Pow(c.Y - round.Y, 2));
        var zoneMismatch = c.Zone != null && !ZoneMatches(c.Zone, round.Zone);
        // A named zone that is wrong never counts; an omitted zone is allowed unless RequireZone is set.
        var zoneOk = c.Zone == null ? !ev.RequireZone : !zoneMismatch;
        return new Submission
        {
            Player = player, Raw = raw, X = c.X, Y = c.Y, Zone = c.Zone, Distance = dist,
            ZoneMismatch = zoneMismatch, Correct = dist <= margin && zoneOk, Time = now,
        };
    }

    public static bool ZoneMatches(string given, string actual)
    {
        static string N(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var g = N(given); var a = N(actual);
        if (g.Length == 0 || a.Length == 0) return false;
        return g == a || a.Contains(g) && g.Length >= 4 || g.Contains(a);
    }
}

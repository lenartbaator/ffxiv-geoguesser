using System.Text.Json.Serialization;

namespace GeoGuesser.Core;

public class Session
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateTime Created { get; set; } = DateTime.UtcNow;
    public DateTime Modified { get; set; } = DateTime.UtcNow;
    public EventDef Event { get; set; } = new();
    public List<RoundResult> Results { get; set; } = [];
    public int CurrentRound { get; set; } = -1;

    public bool IsRoundOpen => CurrentRound >= 0 && CurrentRound < Results.Count && Results[CurrentRound].Started && !Results[CurrentRound].Closed;

    [JsonIgnore] public int RoundsPlayed => Results.Count(r => r.Started);

    /// <summary>Forget all submissions and results but keep the event definition.</summary>
    public void ResetResults()
    {
        Results.Clear();
        CurrentRound = -1;
        Sync();
    }

    public void Sync()
    {
        while (Results.Count < Event.Rounds.Count) Results.Add(new RoundResult());
    }

    public void StartRound(int index, DateTime now)
    {
        Sync();
        if (index < 0 || index >= Event.Rounds.Count) throw new ArgumentOutOfRangeException(nameof(index));
        if (IsRoundOpen) Results[CurrentRound].Closed = true;
        CurrentRound = index;
        Results[index] = new RoundResult { Started = true, StartedAt = now };
    }

    public void StopRound()
    {
        if (CurrentRound >= 0 && CurrentRound < Results.Count) Results[CurrentRound].Closed = true;
    }

    /// <summary>Handle an incoming tell. Returns the submission if it was a coordinate answer for the open round.</summary>
    public Submission? Submit(string player, string text, DateTime now)
    {
        if (!IsRoundOpen) return null;
        if (!CoordParser.TryParse(text, out var c)) return null;
        var round = Event.Rounds[CurrentRound];
        var res = Results[CurrentRound];
        if (res.Winners.Contains(player, StringComparer.OrdinalIgnoreCase)) return null;

        var sub = Scoring.Evaluate(Event, round, player, text, c, now);
        res.Submissions.Add(sub);
        if (sub.Correct) res.Winners.Add(sub.Player);
        TrimWinners(res);
        return sub;
    }

    // Only the first N places are kept (N = number of point slots).
    private void TrimWinners(RoundResult res)
    {
        while (res.Winners.Count > Event.Points.Length) res.Winners.RemoveAt(res.Winners.Count - 1);
    }

    /// <summary>Manually award a player a place in a round, e.g. a wrongly rejected answer.</summary>
    public void Accept(int round, string player)
    {
        Sync();
        var res = Results[round];
        if (res.Winners.Contains(player, StringComparer.OrdinalIgnoreCase)) return;
        var sub = res.Submissions.LastOrDefault(s => s.Player.Equals(player, StringComparison.OrdinalIgnoreCase));
        if (sub != null) { sub.Correct = true; sub.Overridden = true; }
        res.Winners = res.Submissions.Where(s => s.Correct).OrderBy(s => s.Time).Select(s => s.Player)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(Event.Points.Length).ToList();
    }

    /// <summary>Remove a player's wins/answers from a round (undo).</summary>
    public void Reject(int round, string player)
    {
        var res = Results[round];
        foreach (var s in res.Submissions.Where(s => s.Player.Equals(player, StringComparison.OrdinalIgnoreCase)))
        { s.Correct = false; s.Overridden = true; }
        res.Winners.RemoveAll(w => w.Equals(player, StringComparison.OrdinalIgnoreCase));
    }

    public int PlaceOf(int round, string player) =>
        Results[round].Winners.FindIndex(w => w.Equals(player, StringComparison.OrdinalIgnoreCase)) + 1;

    public List<StandingRow> Standings()
    {
        var players = Results.SelectMany(r => r.Winners).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var rows = players.Select(p =>
        {
            var per = new int[Event.Rounds.Count];
            var firsts = 0;
            for (var i = 0; i < Results.Count && i < per.Length; i++)
            {
                var idx = Results[i].Winners.FindIndex(w => w.Equals(p, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0 && idx < Event.Points.Length) { per[i] = Event.Points[idx]; if (idx == 0) firsts++; }
            }
            return new StandingRow(p, per.Sum(), per, firsts);
        });
        return rows.OrderByDescending(r => r.Total).ThenByDescending(r => r.Firsts).ThenBy(r => r.Player, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

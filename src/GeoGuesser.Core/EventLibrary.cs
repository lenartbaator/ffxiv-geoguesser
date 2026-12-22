namespace GeoGuesser.Core;

/// <summary>
/// All events, one JSON file per event (<c>&lt;id&gt;.json</c>). With a null directory the library is memory-only.
/// </summary>
public class EventLibrary
{
    private readonly string? dir;
    private readonly Dictionary<Guid, string> saved = new();

    public EventLibrary(string? dir) => this.dir = dir;

    public List<Session> Events { get; } = [];

    public void Load(Action<string, Exception>? onError = null)
    {
        Events.Clear();
        saved.Clear();
        if (dir == null || !Directory.Exists(dir)) return;
        foreach (var file in Directory.EnumerateFiles(dir, "*.json"))
        {
            try
            {
                var s = Storage.Load<Session>(file);
                s.Sync();
                Events.Add(s);
                saved[s.Id] = Storage.Serialize(s);
            }
            catch (Exception e) { onError?.Invoke(file, e); }
        }
    }

    /// <summary>Adds an existing session (for example an imported one) and writes it.</summary>
    public Session Add(Session s)
    {
        s.Event.Name = UniqueName(s.Event.Name);
        s.Sync();
        Events.Add(s);
        Write(s);
        return s;
    }

    public Session Create(EventDef defaults, DateTime now)
    {
        var ev = new EventDef { Name = UniqueName("New event") };
        ev.ApplySettingsFrom(defaults);
        return Add(new Session { Event = ev, Created = now, Modified = now });
    }

    /// <summary>Duplicates the event definition (rounds and settings) without any results.</summary>
    public Session Copy(Session source, DateTime now)
    {
        var ev = Storage.Clone(source.Event);
        ev.Name = UniqueName(source.Event.Name + " (copy)");
        return Add(new Session { Event = ev, Created = now, Modified = now });
    }

    public void Delete(Session s)
    {
        Events.Remove(s);
        saved.Remove(s.Id);
        if (dir != null && File.Exists(PathOf(s))) File.Delete(PathOf(s));
    }

    public string UniqueName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = "New event";
        var candidate = name;
        for (var n = 2; Events.Any(e => e.Event.Name.Equals(candidate, StringComparison.OrdinalIgnoreCase)); n++)
            candidate = $"{name} {n}";
        return candidate;
    }

    /// <summary>Writes every event whose content changed since the last write and stamps its Modified time.</summary>
    public bool SaveAll(DateTime now)
    {
        var any = false;
        foreach (var s in Events.ToList()) any |= Save(s, now);
        return any;
    }

    public bool Save(Session s, DateTime now)
    {
        if (saved.TryGetValue(s.Id, out var previous) && previous == Storage.Serialize(s)) return false;
        s.Modified = now;
        Write(s);
        return true;
    }

    private void Write(Session s)
    {
        if (dir != null) Storage.Save(PathOf(s), s);
        saved[s.Id] = Storage.Serialize(s);
    }

    private string PathOf(Session s) => Path.Combine(dir!, s.Id + ".json");
}

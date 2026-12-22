using Dalamud.Game.Command;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using GeoGuesser.Core;
using Lumina.Excel.Sheets;

namespace GeoGuesser;

public sealed class Plugin : IDalamudPlugin, IUiHost
{
    private const string Command = "/geo";

    [PluginService] internal static IDalamudPluginInterface Pi { get; private set; } = null!;
    [PluginService] internal static ICommandManager Commands { get; private set; } = null!;
    [PluginService] internal static IChatGui Chat { get; private set; } = null!;
    [PluginService] internal static IClientState ClientState { get; private set; } = null!;
    [PluginService] internal static IObjectTable Objects { get; private set; } = null!;
    [PluginService] internal static IDataManager Data { get; private set; } = null!;
    [PluginService] internal static ITextureProvider Textures { get; private set; } = null!;
    [PluginService] internal static ITextureReadbackProvider TextureReadback { get; private set; } = null!;
    [PluginService] internal static IGameConfig GameConfig { get; private set; } = null!;
    [PluginService] internal static IFramework Framework { get; private set; } = null!;
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    private readonly WindowSystem windows = new("GeoGuesser");
    private readonly MainWindow main;
    private readonly SettingsWindow settings;
    internal ChatSender Sender { get; } = new();
    private readonly string settingsPath;
    private string lastSettingsJson = "";
    private bool dirty;
    private long lastFlush;
    private List<(uint Id, string Name)>? zones;

    public EventLibrary Library { get; }
    public Settings Settings { get; private set; }
    public EventDef Defaults => Settings.Defaults;
    public Session? Current { get; private set; }
    public string ExportDir { get; }

    public bool SettingsVisible { get => settings.IsOpen; set => settings.IsOpen = value; }
    public void OpenEvent(Session s) => Current = s;
    public void CloseEvent() => Current = null;

    // A live round keeps receiving tells even when the host has gone back to the event list.
    private Session? ActiveSession =>
        Current is { IsRoundOpen: true } ? Current : Library.Events.FirstOrDefault(e => e.IsRoundOpen);

    public Plugin()
    {
        var config = Pi.GetPluginConfigDirectory();
        ExportDir = Path.Combine(config, "exports");
        settingsPath = Path.Combine(config, "settings.json");
        Settings = Storage.Load<Settings>(settingsPath);
        lastSettingsJson = Storage.Serialize(Settings);
        Library = LoadLibrary(config);

        main = new MainWindow(this);
        settings = new SettingsWindow(this);
        windows.AddWindow(main);
        windows.AddWindow(settings);
        Pi.UiBuilder.Draw += OnDraw;
        Pi.UiBuilder.OpenMainUi += main.Toggle;
        Pi.UiBuilder.OpenConfigUi += settings.Toggle;
        Chat.ChatMessage += OnChat;
        Commands.AddHandler(Command, new CommandInfo((_, args) =>
        {
            if (args.Trim().Equals("settings", StringComparison.OrdinalIgnoreCase)) settings.Toggle();
            else main.Toggle();
        })
        { HelpMessage = "Toggle the GeoGuesser host window. \"/geo settings\" opens the settings." });
    }

    private EventLibrary LoadLibrary(string config)
    {
        var dir = Path.Combine(config, "library");
        var firstRun = !Directory.Exists(dir);
        Directory.CreateDirectory(dir);
        var lib = new EventLibrary(dir);
        lib.Load((file, e) => Log.Error(e, "Failed to load event {File}", file));
        if (firstRun) ImportLegacy(lib, config);
        return lib;
    }

    // Earlier versions kept one session.json plus templates in events/*.json; keep that work as events.
    private static void ImportLegacy(EventLibrary lib, string config)
    {
        try
        {
            var session = Path.Combine(config, "session.json");
            if (File.Exists(session))
            {
                var s = Storage.Load<Session>(session);
                s.Id = Guid.NewGuid();
                s.Created = s.Modified = File.GetLastWriteTimeUtc(session);
                lib.Add(s);
                File.Move(session, session + ".imported", true);
            }
            var templates = Path.Combine(config, "events");
            if (!Directory.Exists(templates)) return;
            foreach (var file in Directory.EnumerateFiles(templates, "*.json"))
            {
                var ev = Storage.Load<EventDef>(file);
                var time = File.GetLastWriteTimeUtc(file);
                if (ev.Rounds.Count > 0) lib.Add(new Session { Event = ev, Created = time, Modified = time });
            }
        }
        catch (Exception e) { Log.Error(e, "Importing earlier events failed"); }
    }

    private void OnDraw()
    {
        windows.Draw();
        Flush(false);
    }

    // Edits are detected by comparing content, so the UI can simply call Save() whenever it likes.
    private void Flush(bool force)
    {
        if (!dirty) return;
        if (!force && Environment.TickCount64 - lastFlush < 1000) return;
        dirty = false;
        lastFlush = Environment.TickCount64;
        try
        {
            Library.SaveAll(DateTime.UtcNow);
            var json = Storage.Serialize(Settings);
            if (json != lastSettingsJson) { Storage.Save(settingsPath, Settings); lastSettingsJson = json; }
        }
        catch (Exception e) { Log.Error(e, "Failed to save"); }
    }

    public IReadOnlyList<(uint Id, string Name)> Zones() => zones ??= Data.GetExcelSheet<TerritoryType>()
        .Where(t => t.PlaceName.RowId != 0 && t.Map.RowId != 0)
        .Select(t => (t.RowId, Name: t.PlaceName.Value.Name.ExtractText()))
        .Where(t => t.Name.Length > 0).DistinctBy(t => t.Name).OrderBy(t => t.Name).ToList();

    public Task<IScreenshot> CaptureAsync() => ScreenshotService.CaptureAsync();
    public Task CopyImageAsync(string source) => ClipboardImage.CopyAsync(source);
    public void SetWindowVisible(bool visible) => main.IsOpen = visible;
    public void LogError(Exception e, string message) => Log.Error(e, message);

    public void Save() => dirty = true;

    // Tells are captured whether or not the window is open, so the host can monitor from anywhere.
    private void OnChat(Dalamud.Game.Chat.IHandleableChatMessage msg)
    {
        var sender = msg.Sender;
        if ((XivChatType)(int)msg.LogKind != XivChatType.TellIncoming) return;
        var player = ResolvePlayer(msg);
        lastTellSender = player;
        if (ActiveSession is not { } session) return;
        var round = session.CurrentRound;
        var sub = session.Submit(player, msg.Message.TextValue, DateTime.UtcNow);
        if (sub == null) return;
        Save();
        if (sub.Correct && session.Event.ReplyMode == GeoGuesser.Core.ReplyMode.Auto) SendReply(session, round, sub);
    }

    private string? lastTellSender;
    private readonly Dictionary<string, string> fullNames = new(StringComparer.OrdinalIgnoreCase);
    private static readonly System.Text.RegularExpressions.Regex Abbreviated = new(@"^(\S+) (\S)\.(@.+)?$");

    // Chat may abbreviate the surname ("Lenart B."); a tell needs the full name, so look it up among nearby players.
    private string? ResolveFullName(string player)
    {
        if (!Abbreviated.IsMatch(player)) return player;
        if (fullNames.TryGetValue(player, out var cached)) return cached;
        var m = Abbreviated.Match(player);
        var world = m.Groups[3].Value.TrimStart('@');
        foreach (var o in Objects.PlayerObjects)
        {
            var parts = o.Name.TextValue.Split(' ');
            if (parts.Length != 2 || !parts[0].Equals(m.Groups[1].Value, StringComparison.OrdinalIgnoreCase)
                || !parts[1].StartsWith(m.Groups[2].Value, StringComparison.OrdinalIgnoreCase)) continue;
            var w = (o as Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter)?.HomeWorld.ValueNullable?.Name.ExtractText();
            if (world.Length > 0 && w != null && !w.Equals(world, StringComparison.OrdinalIgnoreCase)) continue;
            return fullNames[player] = $"{o.Name.TextValue}@{w ?? world}";
        }
        return null;
    }

    // The incoming tell only carries the abbreviated name, and players are out in the world so they cannot be looked up.
    // The game's /r command knows the real name and world of the latest tell sender, so prefer it when that is the target.
    private string? BuildTell(string player, string text)
    {
        if (player.Equals(lastTellSender, StringComparison.OrdinalIgnoreCase))
        {
            Log.Information("Reply route: /r for {P}", player);
            return $"/r {text}";
        }
        var full = ResolveFullName(player);
        if (full != null) { Log.Information("Reply route: /tell to {Full}", full); return $"/tell {full} {text}"; }
        Chat.PrintError($"[GeoGuesser] {player} is no longer the latest tell sender and the full name is unknown; tell not sent. Use Send tell right after their next message.");
        return null;
    }

    // A tell needs the full "First Last@World" name; the displayed sender text may abbreviate the surname.
    private string ResolvePlayer(Dalamud.Game.Chat.IChatMessage msg)
    {
        var candidates = new[] { msg.Sender };
        var players = candidates.SelectMany(c => c.Payloads.OfType<PlayerPayload>()).ToList();
        var p = players.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.PlayerName) && !Abbreviated.IsMatch(x.PlayerName + "@")) ?? players.FirstOrDefault();
        var name = p?.PlayerName;
        if (string.IsNullOrWhiteSpace(name))
            name = new string(msg.Sender.TextValue.Where(c => c < 0xE000 || c > 0xF8FF).ToArray()).Trim();
        var world = p?.World.ValueNullable?.Name.ExtractText();
        if (string.IsNullOrEmpty(world) && p != null && Data.GetExcelSheet<World>().TryGetRow(p.World.RowId, out var w))
            world = w.Name.ExtractText();
        if (string.IsNullOrEmpty(world)) world = Objects.LocalPlayer?.CurrentWorld.ValueNullable?.Name.ExtractText();
        Log.Information("Tell sender: payloads=[{P}] displayed=\"{D}\" name=\"{N}\" world={W}",
            string.Join(",", candidates.SelectMany(c => c.Payloads).Select(x => x.GetType().Name + ":" + Convert.ToHexString(x.Encode()))),
            msg.Sender.TextValue, name, world);
        return name!.Contains('@') || string.IsNullOrEmpty(world) ? name! : $"{name}@{world}";
    }

    public void SendReply(Session session, int round, GeoGuesser.Core.Submission sub)
    {
        var place = session.PlaceOf(round, sub.Player);
        var text = GeoGuesser.Core.Announcer.Reply(session.Event, sub.Player, place, round);
        Sender.Enqueue(() => BuildTell(sub.Player, text), () => { sub.Replied = true; Save(); });
    }

    /// <summary>Current position in the in-game map coordinates (what players see), or null if unavailable.</summary>
    public (string Zone, uint Territory, double X, double Y)? CurrentMapPosition()
    {
        var me = Objects.LocalPlayer;
        if (me == null) return null;
        var tid = ClientState.TerritoryType;
        if (!Data.GetExcelSheet<TerritoryType>().TryGetRow(tid, out var t)) return null;
        var map = t.Map.Value;
        return (t.PlaceName.Value.Name.ExtractText(), tid,
            ToMap(me.Position.X, map.OffsetX, map.SizeFactor), ToMap(me.Position.Z, map.OffsetY, map.SizeFactor));
    }

    internal static double ToMap(float raw, short offset, ushort sizeFactor)
    {
        var c = sizeFactor / 100.0;
        var v = (raw + offset) * c;
        return Math.Round(41.0 / c * ((v + 1024.0) / 2048.0) + 1, 1);
    }

    public void Dispose()
    {
        Save();
        Flush(true);
        Commands.RemoveHandler(Command);
        Chat.ChatMessage -= OnChat;
        Sender.Dispose();
        Pi.UiBuilder.Draw -= OnDraw;
        Pi.UiBuilder.OpenMainUi -= main.Toggle;
        Pi.UiBuilder.OpenConfigUi -= settings.Toggle;
        windows.RemoveAllWindows();
    }
}

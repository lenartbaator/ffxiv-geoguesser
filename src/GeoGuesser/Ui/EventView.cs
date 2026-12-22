using System.Numerics;
#if UI_PREVIEW
using Hexa.NET.ImGui;
#else
using Dalamud.Bindings.ImGui;
#endif
using GeoGuesser.Core;

namespace GeoGuesser;

public sealed class EventView
{
    private readonly IUiHost plugin;
    private string zoneFilter = "";
    private int zoneTarget = -1;
    private string announcement = "";
    private string status = "";

    public EventView(IUiHost host) => plugin = host;

    private Session S => plugin.Current!;
    private EventDef Ev => S.Event;

    public void Draw()
    {
        if (!ImGui.BeginTabBar("tabs")) return;
        if (ImGui.BeginTabItem("Prepare", TabFlags("Prepare"))) { DrawPrepare(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("Live", TabFlags("Live"))) { DrawLive(); ImGui.EndTabItem(); }
        if (ImGui.BeginTabItem("Scoreboard", TabFlags("Scoreboard"))) { DrawScoreboard(); ImGui.EndTabItem(); }
        ImGui.EndTabBar();
        DrawCropPopup();
        SelectTab = null;
    }

    /// <summary>Tab to switch to on the next frame (used by the UI preview tool).</summary>
    public string? SelectTab { get; set; }

#if UI_PREVIEW
    private const ImGuiChildFlags Bordered = ImGuiChildFlags.Borders;
#else
    private const bool Bordered = true;
#endif

    private ImGuiTabItemFlags TabFlags(string tab) => SelectTab == tab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;

    private void DrawPrepare()
    {
        var name = Ev.Name;
        if (ImGui.InputText("Event name", ref name, 100)) Ev.Name = name;
        ImGui.TextDisabled($"Margin {Ev.Margin:0.##} | zone {(Ev.RequireZone ? "required" : "optional")} | points {string.Join("/", Ev.Points)} | reply tells: {Ev.ReplyMode}   (change in Settings)");

        ImGui.Separator();
        if (ImGui.Button("Add round")) Ev.Rounds.Add(new RoundDef());
        ImGui.SameLine();
        if (ImGui.Button("Ready check"))
            announcement = Ev.ReadyCheck().DefaultIfEmpty("All rounds ready.").Aggregate((a, b) => a + "\n" + b);
        if (announcement.Length > 0) ImGui.TextWrapped(announcement);
        if (status.Length > 0) ImGui.TextWrapped(status);
        var remove = -1;
        for (var i = 0; i < Ev.Rounds.Count; i++)
        {
            var r = Ev.Rounds[i];
            ImGui.PushID(i);
            var label = $"Round {i + 1}: {r.Name} {(r.IsReady ? $"[{r.Zone} {r.X:0.0}, {r.Y:0.0}]" : "[no answer]")}###r{i}";
            if (ImGui.CollapsingHeader(label))
            {
                var n = r.Name; if (ImGui.InputText("Name", ref n, 100)) r.Name = n;
                var img = r.ImageUrl; if (ImGui.InputText("Image link", ref img, 300)) r.ImageUrl = img;
                ImGui.SameLine();
                if (ImGui.Button("Screenshot")) TakeScreenshot(r, i);
                var notes = r.Notes; if (ImGui.InputText("Notes", ref notes, 300)) r.Notes = notes;
                var z = r.Zone; if (ImGui.InputText("Zone", ref z, 100)) r.Zone = z;
                ImGui.SameLine();
                if (ImGui.Button("Pick zone")) { zoneTarget = zoneTarget == i ? -1 : i; zoneFilter = ""; }
                var xy = new Vector2((float)r.X, (float)r.Y);
                if (ImGui.InputFloat2("X / Y", ref xy)) { r.X = xy.X; r.Y = xy.Y; }
                if (ImGui.Button("Use my position") && plugin.CurrentMapPosition() is { } p)
                { r.Zone = p.Zone; r.TerritoryId = p.Territory; r.X = p.X; r.Y = p.Y; }
                ImGui.SameLine();
                if (ImGui.Button("Up") && i > 0) (Ev.Rounds[i - 1], Ev.Rounds[i]) = (Ev.Rounds[i], Ev.Rounds[i - 1]);
                ImGui.SameLine();
                if (ImGui.Button("Remove")) remove = i;
                if (zoneTarget == i) DrawZonePicker(r);
            }
            ImGui.PopID();
        }
        if (remove >= 0) { Ev.Rounds.RemoveAt(remove); zoneTarget = -1; }
        S.Sync();
        plugin.Save();
    }

    private IScreenshot? shot;
    private int shotRound;
    private bool openCrop;
    private readonly CropView crop = new();

    // The window is hidden while capturing so the plugin UI is not part of the picture.
    private async void TakeScreenshot(RoundDef r, int index)
    {
        status = "Taking screenshot...";
        plugin.SetWindowVisible(false);
        try
        {
            await Task.Delay(500);
            shot?.Dispose();
            shot = await plugin.CaptureAsync();
            shotRound = index;
            crop.Reset();
            openCrop = true;
            status = "Select the area to keep, then save.";
        }
        catch (Exception e) { plugin.LogError(e, "Screenshot failed"); status = "Screenshot failed: " + e.Message; }
        finally { plugin.SetWindowVisible(true); }
    }

    /// <summary>Opens the crop dialog for an existing capture (used by the UI preview tool).</summary>
    public void ShowCrop(IScreenshot image, int round)
    {
        shot = image; shotRound = round; crop.Reset(); openCrop = true;
    }

    private void DrawCropPopup()
    {
        const string title = "Crop screenshot###cropShot";
        if (shot == null) return;
        if (openCrop) { ImGui.OpenPopup(title); openCrop = false; }
        var vp = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(vp.Pos + vp.Size * 0.5f, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        ImGui.SetNextWindowSize(vp.Size * 0.8f, ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal(title)) return;
        var result = crop.Draw(shot);
        ImGui.EndPopup();
        if (result == CropResult.None) return;
        var current = shot;
        var selection = result == CropResult.SaveCropped ? crop.Selection : null;
        shot = null;
        if (result != CropResult.Cancel) SaveShot(current, shotRound, selection);
        else { current.Dispose(); status = "Screenshot discarded."; }
    }

    private async void SaveShot(IScreenshot image, int index, CropRect? selection)
    {
        try
        {
            var path = await image.SaveAsync(Ev.Name, $"round-{index + 1}", selection);
            if (index < Ev.Rounds.Count) Ev.Rounds[index].ImageUrl = path;
            status = "Saved " + path;
            plugin.Save();
        }
        catch (Exception e) { plugin.LogError(e, "Saving screenshot failed"); status = "Saving screenshot failed: " + e.Message; }
        finally { image.Dispose(); }
    }

    private async void CopyImage(string source)
    {
        try { await plugin.CopyImageAsync(source); status = "Image copied to clipboard."; }
        catch (Exception e) { plugin.LogError(e, "Copy image failed"); status = "Copy image failed: " + e.Message; }
    }

    private void DrawZonePicker(RoundDef r)
    {
        var zones = plugin.Zones();
        ImGui.InputText("Filter", ref zoneFilter, 50);
        if (ImGui.BeginChild("zones", new Vector2(0, 140), Bordered))
        {
            foreach (var (id, nm) in zones.Where(z => z.Name.Contains(zoneFilter, StringComparison.OrdinalIgnoreCase)).Take(200))
                if (ImGui.Selectable($"{nm}##{id}")) { r.Zone = nm; r.TerritoryId = id; zoneTarget = -1; }
        }
        ImGui.EndChild();
    }

    private void DrawLive()
    {
        S.Sync();
        if (Ev.Rounds.Count == 0) { ImGui.TextUnformatted("Prepare an event first."); return; }
        var cur = S.CurrentRound;
        if (ImGui.Button(S.IsRoundOpen ? "Restart round" : (cur < 0 ? "Start round 1" : "Start next round")))
        {
            var idx = S.IsRoundOpen ? cur : Math.Min(cur + 1, Ev.Rounds.Count - 1);
            foreach (var other in plugin.Library.Events.Where(e => e != S)) other.StopRound();
            S.StartRound(idx, DateTime.UtcNow);
            plugin.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Stop round")) { S.StopRound(); plugin.Save(); }
        if (cur < 0) return;

        var r = Ev.Rounds[cur];
        var res = S.Results[cur];
        ImGui.TextUnformatted($"Round {cur + 1}/{Ev.Rounds.Count} {(S.IsRoundOpen ? "(OPEN)" : "(closed)")}  Answer: {r.Zone} ({r.X:0.0}, {r.Y:0.0})");
        if (r.ImageUrl.Length > 0) { ImGui.TextUnformatted(r.ImageUrl); ImGui.SameLine(); if (ImGui.SmallButton("Copy URL")) ImGui.SetClipboardText(r.ImageUrl);
            ImGui.SameLine(); if (ImGui.SmallButton("Copy Image")) CopyImage(r.ImageUrl); }
        if (status.Length > 0) ImGui.TextWrapped(status);
        if (S.IsRoundOpen && res.StartedAt is { } st) ImGui.TextUnformatted($"Elapsed: {(DateTime.UtcNow - st):mm\\:ss}");

        ImGui.TextUnformatted("Podium: " + (res.Winners.Count == 0 ? "-" : string.Join("  ", res.Winners.Select((w, i) => $"{i + 1}. {w}"))));
        if (ImGui.Button("Copy round result")) ImGui.SetClipboardText(Announcer.Round(S, cur));

        if (ImGui.BeginTable("feed", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY | ImGuiTableFlags.Borders))
        {
            foreach (var h in new[] { "Time", "Player", "Text", "Dist", "OK", "" }) ImGui.TableSetupColumn(h);
            ImGui.TableHeadersRow();
            foreach (var s in Enumerable.Reverse(res.Submissions).ToList())
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Time.ToLocalTime().ToString("HH:mm:ss"));
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Player);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Raw);
                ImGui.TableNextColumn(); ImGui.TextUnformatted(s.ZoneMismatch ? "wrong zone" : $"{s.Distance:0.0}");
                ImGui.TableNextColumn();
                ImGui.TextColored(s.Correct ? new Vector4(0.3f, 0.9f, 0.3f, 1) : new Vector4(0.95f, 0.35f, 0.35f, 1), s.Correct ? "Yes" : "No");
                ImGui.TableNextColumn();
                ImGui.PushID(s.GetHashCode());
                if (s.Correct)
                {
                    if (ImGui.SmallButton("Reject")) { S.Reject(cur, s.Player); plugin.Save(); }
                    if (Ev.ReplyMode == ReplyMode.Manual || Ev.ReplyMode == ReplyMode.Auto && !s.Replied)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton(s.Replied ? "Resend tell" : "Send tell")) plugin.SendReply(S, cur, s);
                    }
                    if (s.Replied) { ImGui.SameLine(); ImGui.TextDisabled("replied"); }
                }
                else if (ImGui.SmallButton("Accept")) { S.Accept(cur, s.Player); plugin.Save(); }
                ImGui.PopID();
            }
            ImGui.EndTable();
        }
    }

    private void DrawScoreboard()
    {
        var rows = S.Standings();
        if (ImGui.BeginTable("score", Ev.Rounds.Count + 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders))
        {
            ImGui.TableSetupColumn("#"); ImGui.TableSetupColumn("Player");
            for (var i = 0; i < Ev.Rounds.Count; i++) ImGui.TableSetupColumn($"R{i + 1}");
            ImGui.TableSetupColumn("Total");
            ImGui.TableHeadersRow();
            for (var k = 0; k < rows.Count; k++)
            {
                ImGui.TableNextRow();
                ImGui.TableNextColumn(); ImGui.TextUnformatted((k + 1).ToString());
                ImGui.TableNextColumn(); ImGui.TextUnformatted(rows[k].Player);
                foreach (var p in rows[k].PerRound) { ImGui.TableNextColumn(); ImGui.TextUnformatted(p.ToString()); }
                ImGui.TableNextColumn(); ImGui.TextUnformatted(rows[k].Total.ToString());
            }
            ImGui.EndTable();
        }
        if (ImGui.Button("Copy standings")) ImGui.SetClipboardText(Announcer.Standings(S, false));
        ImGui.SameLine();
        if (ImGui.Button("Copy final results")) ImGui.SetClipboardText(Announcer.Standings(S, true));
        ImGui.SameLine();
        if (ImGui.Button("Export CSV"))
        {
            Directory.CreateDirectory(plugin.ExportDir);
            var file = string.Concat(Ev.Name.Split(Path.GetInvalidFileNameChars()));
            var path = Path.Combine(plugin.ExportDir, $"{file}-results.csv");
            File.WriteAllText(path, Announcer.Csv(S));
            announcement = "Saved " + path;
        }
        ImGui.SameLine();
        if (ImGui.Button("Reset results")) { S.ResetResults(); plugin.Save(); }
        ImGui.TextWrapped(announcement);
    }
}

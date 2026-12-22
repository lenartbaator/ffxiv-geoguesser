using System.Numerics;
#if UI_PREVIEW
using Hexa.NET.ImGui;
#else
using Dalamud.Bindings.ImGui;
#endif
using GeoGuesser.Core;

namespace GeoGuesser;

/// <summary>Event rules and reply settings, for the open event or for the defaults used by new events.</summary>
public sealed class SettingsView
{
    private readonly IUiHost host;
    private bool editDefaults;

    public SettingsView(IUiHost host) => this.host = host;

    private static void Heading(string text)
    {
        ImGui.Spacing();
        ImGui.Separator();
        ImGui.TextUnformatted(text);
    }

    public void Draw()
    {
        var current = host.Current;
        if (current == null) editDefaults = true;

        if (current != null)
        {
            ImGui.TextUnformatted("Edit settings for:");
            ImGui.SameLine();
            if (ImGui.RadioButton($"This event ({current.Event.Name})", !editDefaults)) editDefaults = false;
            ImGui.SameLine();
            if (ImGui.RadioButton("Defaults for new events", editDefaults)) editDefaults = true;
        }
        else ImGui.TextUnformatted("Defaults for new events (open an event to edit its own settings).");
        ImGui.Separator();

        var ev = editDefaults || current == null ? host.Defaults : current.Event;
        var changed = false;

        var margin = (float)ev.Margin;
        ImGui.SetNextItemWidth(120);
        if (ImGui.InputFloat("Margin (map units)", ref margin, 0.5f)) { ev.Margin = Math.Max(0, margin); changed = true; }
        var requireZone = ev.RequireZone;
        if (ImGui.Checkbox("Require zone name", ref requireZone)) { ev.RequireZone = requireZone; changed = true; }

        Heading("Points");
        for (var i = 0; i < ev.Points.Length; i++)
        {
            ImGui.SetNextItemWidth(60);
            var pts = ev.Points[i];
            if (ImGui.InputInt($"{i + 1}.##pts{i}", ref pts, 0)) { ev.Points[i] = Math.Max(0, pts); changed = true; }
            if (i < ev.Points.Length - 1) ImGui.SameLine();
        }

        Heading("Reply tell on correct guess");
        var mode = (int)ev.ReplyMode;
        ImGui.SetNextItemWidth(150);
        if (ImGui.Combo("Mode", ref mode, "Off\0Manual\0Automatic\0")) { ev.ReplyMode = (ReplyMode)mode; changed = true; }
        if (ev.ReplyMode != ReplyMode.Off)
        {
            var text = ev.ReplyTemplate;
            if (ImGui.InputText("Reply text", ref text, 200)) { ev.ReplyTemplate = text; changed = true; }
            var late = ev.LateReplyTemplate;
            if (ImGui.InputText("Reply text (no podium)", ref late, 200)) { ev.LateReplyTemplate = late; changed = true; }
            ImGui.TextDisabled("Placeholders: {player} {place} {round} {rounds}");
        }

        if (changed) host.Save();
    }
}

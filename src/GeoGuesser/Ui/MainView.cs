using System.Numerics;
#if UI_PREVIEW
using Hexa.NET.ImGui;
#else
using Dalamud.Bindings.ImGui;
#endif
using GeoGuesser.Core;

namespace GeoGuesser;

/// <summary>Top level of the main window: the event list, or an open event with a back button, plus the settings cogwheel.</summary>
public sealed class MainView
{
    private static readonly string[] Heads = ["Name", "Rounds", "Progress", "Created", "Modified"];

#if UI_PREVIEW
    private const ImGuiSelectableFlags Overlap = ImGuiSelectableFlags.AllowOverlap;
#else
    private const ImGuiSelectableFlags Overlap = ImGuiSelectableFlags.AllowItemOverlap;
#endif

    private readonly IUiHost host;
    private readonly EventView eventView;
    private int sortColumn = 4;
    private bool sortAscending;
    private Session? pendingDelete;
    private bool openDeletePopup;

    public MainView(IUiHost host)
    {
        this.host = host;
        eventView = new EventView(host);
    }

    /// <summary>Tab to switch to on the next frame (used by the UI preview tool).</summary>
    public void ShowCrop(IScreenshot image, int round) => eventView.ShowCrop(image, round);
    public string? SelectTab { get => eventView.SelectTab; set => eventView.SelectTab = value; }

    public void Draw()
    {
        DrawHeader();
        ImGui.Separator();
        if (host.Current != null) eventView.Draw();
        else DrawList();
        DrawDeletePopup();
    }

    private void DrawHeader()
    {
        if (host.Current != null)
        {
            if (ImGui.Button("< Events")) host.CloseEvent();
            ImGui.SameLine();
            ImGui.TextUnformatted(host.Current?.Event.Name ?? "");
        }
        else
        {
            if (ImGui.Button("New event"))
            {
                host.OpenEvent(host.Library.Create(host.Defaults, DateTime.UtcNow));
                host.Save();
            }
            ImGui.SameLine();
            ImGui.TextDisabled("Click an event to open it. Click a column title to sort.");
        }
        ImGui.SameLine();
        var size = ImGui.GetFrameHeight();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + Math.Max(0, ImGui.GetContentRegionAvail().X - size));
        if (CogButton("##settings")) host.SettingsVisible = !host.SettingsVisible;
        if (ImGui.IsItemHovered()) ImGui.SetTooltip("Settings");
    }

    // Drawn with the draw list so it does not depend on an icon font (Dalamud and the preview tool use different ones).
    private static bool CogButton(string id)
    {
        var size = ImGui.GetFrameHeight();
        var pos = ImGui.GetCursorScreenPos();
        var clicked = ImGui.InvisibleButton(id, new Vector2(size, size));
        var hovered = ImGui.IsItemHovered();
        var dl = ImGui.GetWindowDrawList();
        var fill = ImGui.GetColorU32(ImGuiCol.Text);
        var back = ImGui.GetColorU32(hovered ? ImGuiCol.ButtonHovered : ImGuiCol.WindowBg);
        if (hovered) dl.AddRectFilled(pos, pos + new Vector2(size, size), back, 4f);

        var c = pos + new Vector2(size, size) * 0.5f;
        var body = size * 0.27f;
        var toothLength = size * 0.17f;
        for (var i = 0; i < 8; i++)
        {
            var a = i * MathF.PI / 4;
            var dir = new Vector2(MathF.Cos(a), MathF.Sin(a));
            dl.AddLine(c + dir * body, c + dir * (body + toothLength), fill, size * 0.16f);
        }
        dl.AddCircleFilled(c, body + 1, fill, 24);
        dl.AddCircleFilled(c, body * 0.45f, back, 16);
        return clicked;
    }

    private List<Session> Sorted()
    {
        IOrderedEnumerable<Session> ordered = sortColumn switch
        {
            0 => host.Library.Events.OrderBy(e => e.Event.Name, StringComparer.OrdinalIgnoreCase),
            1 => host.Library.Events.OrderBy(e => e.Event.Rounds.Count),
            2 => host.Library.Events.OrderBy(e => e.RoundsPlayed),
            3 => host.Library.Events.OrderBy(e => e.Created),
            _ => host.Library.Events.OrderBy(e => e.Modified),
        };
        var list = ordered.ThenBy(e => e.Event.Name, StringComparer.OrdinalIgnoreCase).ToList();
        if (!sortAscending) list.Reverse();
        return list;
    }

    private void DrawList()
    {
        if (host.Library.Events.Count == 0)
        {
            ImGui.TextDisabled("No events yet. Create one with \"New event\".");
            return;
        }
        if (!ImGui.BeginTable("events", 6, ImGuiTableFlags.RowBg | ImGuiTableFlags.Borders | ImGuiTableFlags.ScrollY)) return;
        ImGui.TableSetupColumn("Name", ImGuiTableColumnFlags.WidthStretch, 3f);
        ImGui.TableSetupColumn("Rounds", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("Progress", ImGuiTableColumnFlags.WidthStretch, 1.5f);
        ImGui.TableSetupColumn("Created", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("Modified", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupColumn("##actions", ImGuiTableColumnFlags.WidthStretch, 2f);
        ImGui.TableSetupScrollFreeze(0, 1);

        ImGui.TableNextRow(ImGuiTableRowFlags.Headers);
        for (var i = 0; i < Heads.Length; i++)
        {
            ImGui.TableSetColumnIndex(i);
            var arrow = sortColumn == i ? (sortAscending ? "  ^" : "  v") : "";
            if (ImGui.Selectable($"{Heads[i]}{arrow}##head{i}"))
            {
                sortAscending = sortColumn == i ? !sortAscending : i == 0;
                sortColumn = i;
            }
        }

        foreach (var s in Sorted())
        {
            ImGui.TableNextRow();
            ImGui.PushID(s.Id.GetHashCode());
            ImGui.TableNextColumn();
            if (ImGui.Selectable($"{s.Event.Name}##open", false, ImGuiSelectableFlags.SpanAllColumns | Overlap))
                host.OpenEvent(s);
            ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Event.Rounds.Count.ToString());
            ImGui.TableNextColumn();
            ImGui.TextUnformatted($"{s.RoundsPlayed}/{s.Event.Rounds.Count}");
            if (s.IsRoundOpen) { ImGui.SameLine(); ImGui.TextColored(new Vector4(0.3f, 0.9f, 0.3f, 1), "LIVE"); }
            ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Created.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
            ImGui.TableNextColumn(); ImGui.TextUnformatted(s.Modified.ToLocalTime().ToString("yyyy-MM-dd HH:mm"));
            ImGui.TableNextColumn();
            if (ImGui.SmallButton("Copy")) { host.Library.Copy(s, DateTime.UtcNow); host.Save(); }
            ImGui.SameLine();
            if (ImGui.SmallButton("Delete")) { pendingDelete = s; openDeletePopup = true; }
            ImGui.PopID();
        }
        ImGui.EndTable();
    }

    private void DrawDeletePopup()
    {
        if (openDeletePopup)
        {
            ImGui.OpenPopup("Delete event?");
            openDeletePopup = false;
        }
        ImGui.SetNextWindowPos(ImGui.GetWindowPos() + ImGui.GetWindowSize() * 0.5f, ImGuiCond.Appearing, new Vector2(0.5f, 0.5f));
        if (!ImGui.BeginPopupModal("Delete event?", ImGuiWindowFlags.AlwaysAutoResize)) return;
        ImGui.TextUnformatted($"Delete \"{pendingDelete?.Event.Name}\" and all of its results?");
        ImGui.TextDisabled("This cannot be undone.");
        if (ImGui.Button("Delete") && pendingDelete != null)
        {
            host.Library.Delete(pendingDelete);
            pendingDelete = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (ImGui.Button("Cancel")) { pendingDelete = null; ImGui.CloseCurrentPopup(); }
        ImGui.EndPopup();
    }
}

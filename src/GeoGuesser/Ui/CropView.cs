using System.Numerics;
#if UI_PREVIEW
using Hexa.NET.ImGui;
#else
using Dalamud.Bindings.ImGui;
#endif
using GeoGuesser.Core;

namespace GeoGuesser;

public enum CropResult { None, SaveCropped, SaveFull, Cancel }

/// <summary>Image preview with a drag-to-select crop rectangle. Draw inside a window or popup.</summary>
public sealed class CropView
{
    private static readonly (string Label, double? Ratio)[] Aspects = [("Free", null), ("16:9", 16.0 / 9), ("4:3", 4.0 / 3), ("1:1", 1.0)];

    private CropRect? rect;
    private int aspect;
    private Vector2 anchor;
    private bool moving;
    private Vector2 last;

    public void Reset() { rect = null; aspect = 0; moving = false; }

    public CropRect? Selection => rect is { IsUsable: true } r ? r : null;

    public CropResult Draw(IScreenshot shot)
    {
        var result = CropResult.None;
        ImGui.TextUnformatted("Drag on the image to select the area to keep. Drag inside the selection to move it.");
        ImGui.TextUnformatted("Shape:");
        for (var i = 0; i < Aspects.Length; i++)
        {
            ImGui.SameLine();
            if (ImGui.RadioButton(Aspects[i].Label, aspect == i)) { aspect = i; rect = null; }
        }
        ImGui.SameLine();
        if (ImGui.Button("Clear selection")) rect = null;

        var avail = ImGui.GetContentRegionAvail();
        var footer = ImGui.GetFrameHeightWithSpacing() * 2 + 4;
        var maxW = Math.Max(50f, avail.X);
        var maxH = Math.Max(50f, avail.Y - footer);
        var scale = Math.Min(maxW / shot.Width, maxH / shot.Height);
        var size = new Vector2(shot.Width * scale, shot.Height * scale);

        var min = ImGui.GetCursorScreenPos();
        shot.Draw(size);
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton("##crop", size);
        HandleMouse(shot, min, scale);
        DrawOverlay(min, size, scale);

        var text = Selection is { } s
            ? $"Selection: {s.W:0} x {s.H:0} px (image {shot.Width} x {shot.Height})"
            : $"No selection - the whole image ({shot.Width} x {shot.Height}) will be saved";
        ImGui.TextUnformatted(text);
        ImGui.BeginDisabled(Selection == null);
        if (ImGui.Button("Save cropped")) result = CropResult.SaveCropped;
        ImGui.EndDisabled();
        ImGui.SameLine(); if (ImGui.Button("Save full image")) result = CropResult.SaveFull;
        ImGui.SameLine(); if (ImGui.Button("Cancel")) result = CropResult.Cancel;
        return result;
    }

    private void HandleMouse(IScreenshot shot, Vector2 min, float scale)
    {
        var mouse = (ImGui.GetMousePos() - min) / scale;
        if (ImGui.IsItemActivated())
        {
            moving = Selection is { } r && r.Contains(mouse.X, mouse.Y);
            anchor = mouse;
            last = mouse;
        }
        if (!ImGui.IsItemActive()) return;
        if (moving && rect is { } cur)
        {
            var d = mouse - last;
            rect = cur.Moved(d.X, d.Y, shot.Width, shot.Height);
            last = mouse;
        }
        else
            rect = CropRect.FromDrag(anchor.X, anchor.Y, mouse.X, mouse.Y, shot.Width, shot.Height, Aspects[aspect].Ratio);
    }

    private void DrawOverlay(Vector2 min, Vector2 size, float scale)
    {
        if (rect is not { } r) return;
        var dl = ImGui.GetWindowDrawList();
        var dim = 0xAA000000u;
        var a = min + new Vector2((float)r.X, (float)r.Y) * scale;
        var b = a + new Vector2((float)r.W, (float)r.H) * scale;
        var max = min + size;
        dl.AddRectFilled(min, new Vector2(max.X, a.Y), dim);
        dl.AddRectFilled(new Vector2(min.X, b.Y), max, dim);
        dl.AddRectFilled(new Vector2(min.X, a.Y), new Vector2(a.X, b.Y), dim);
        dl.AddRectFilled(new Vector2(b.X, a.Y), new Vector2(max.X, b.Y), dim);
        var line = 0xFF40C0FFu;
        dl.AddRectFilled(a, new Vector2(b.X, a.Y + 2), line);
        dl.AddRectFilled(new Vector2(a.X, b.Y - 2), b, line);
        dl.AddRectFilled(a, new Vector2(a.X + 2, b.Y), line);
        dl.AddRectFilled(new Vector2(b.X - 2, a.Y), b, line);
    }
}

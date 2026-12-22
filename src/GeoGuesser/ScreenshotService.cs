using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Textures.TextureWraps;
using GeoGuesser.Core;
using Dalamud.Interface.Textures;

namespace GeoGuesser;

public static class ScreenshotService
{
    private static readonly Guid PngContainer = new("1b7cfaf4-713f-473c-bbcd-6137425faeaf");

    public static string? ConfiguredDir()
    {
        if (Plugin.GameConfig.System.TryGet("ScreenShotDir", out string dir) && !string.IsNullOrWhiteSpace(dir))
            return Path.GetFullPath(dir);
        return null;
    }

    /// <summary>
    /// Captures the game scene (game UI included, Dalamud overlay excluded) into memory.
    /// The game's own screenshot function is not used: it never completes under Wine/XIVLauncher.Core.
    /// </summary>
    public static async Task<IScreenshot> CaptureAsync()
    {
        _ = ConfiguredDir() ?? throw new InvalidOperationException("Screenshot folder is not set in the game settings.");
        var args = await Plugin.Framework.RunOnFrameworkThread(() => new ImGuiViewportTextureArgs
        {
            ViewportId = ImGui.GetMainViewport().ID,
            TakeBeforeImGuiRender = true,
            AutoUpdate = false,
            KeepTransparency = false,
        });
        var wrap = await Plugin.Textures.CreateFromImGuiViewportAsync(args, "GeoGuesser screenshot");
        return new Capture(wrap);
    }

    private sealed class Capture(IDalamudTextureWrap wrap) : IScreenshot
    {
        public int Width => wrap.Width;
        public int Height => wrap.Height;

        public void Draw(Vector2 size) => ImGui.Image(wrap.Handle, size);

        // Saved into <game screenshot folder>/GeoGuesser/<event>/.
        public async Task<string> SaveAsync(string eventName, string baseName, CropRect? crop)
        {
            var root = ConfiguredDir() ?? throw new InvalidOperationException("Screenshot folder is not set in the game settings.");
            var target = Path.Combine(root, "GeoGuesser", Sanitize(eventName));
            Directory.CreateDirectory(target);
            var dest = UniquePath(target, Sanitize(baseName), ".png");
            if (crop is { IsUsable: true } c)
            {
                var (u0, v0, u1, v1) = c.ToUv(Width, Height);
                using var cropped = await Plugin.Textures.CreateFromExistingTextureAsync(wrap, new TextureModificationArgs
                {
                    Uv0 = new Vector2((float)u0, (float)v0),
                    Uv1 = new Vector2((float)u1, (float)v1),
                });
                await Plugin.TextureReadback.SaveToFileAsync(cropped, PngContainer, dest);
            }
            else await Plugin.TextureReadback.SaveToFileAsync(wrap, PngContainer, dest, leaveWrapOpen: true);
            return dest;
        }

        public void Dispose() => wrap.Dispose();
    }

    internal static string Sanitize(string s)
    {
        var clean = string.Concat(s.Split(Path.GetInvalidFileNameChars())).Trim();
        return clean.Length == 0 ? "event" : clean;
    }

    private static string UniquePath(string dir, string name, string ext)
    {
        var p = Path.Combine(dir, name + ext);
        for (var i = 2; File.Exists(p); i++) p = Path.Combine(dir, $"{name}-{i}{ext}");
        return p;
    }
}

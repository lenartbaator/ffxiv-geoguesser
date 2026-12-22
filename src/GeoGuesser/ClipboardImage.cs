using System.Drawing;
using System.Drawing.Imaging;
using System.Net.Http;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GeoGuesser;

public static class ClipboardImage
{
    private static readonly HttpClient Http = new();
    private const uint CfDib = 8, GmemMoveable = 0x2;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool OpenClipboard(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool CloseClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern bool EmptyClipboard();
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetClipboardData(uint format, IntPtr mem);
    [DllImport("ntdll.dll", EntryPoint = "wine_get_version")] private static extern IntPtr WineGetVersion();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalAlloc(uint flags, UIntPtr bytes);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr GlobalLock(IntPtr mem);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalUnlock(IntPtr mem);
    [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr mem);

    /// <summary>Copies a local image file or http(s) image to the clipboard as a DIB (works on Windows and under Wine).</summary>
    public static async Task CopyAsync(string source)
    {
        byte[] bytes;
        if (source.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || source.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            bytes = await Http.GetByteArrayAsync(source);
        else if (File.Exists(source))
            bytes = await File.ReadAllBytesAsync(source);
        else
            throw new FileNotFoundException("Image not found", source);

        var (dib, png) = Convert(bytes);
        await Task.Run(() => SetClipboard(dib, png));
        if (IsWine()) await Task.Run(() => TryLinuxClipboard(png));
    }

    // A BMP file is a 14 byte file header followed by the DIB that the clipboard wants.
    // Discord prefers the registered "PNG" format, so both are offered.
    private static (byte[] Dib, byte[] Png) Convert(byte[] image)
    {
        using var src = new MemoryStream(image);
        using var img = Image.FromStream(src);
        using var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp)) { g.Clear(Color.White); g.DrawImage(img, 0, 0, img.Width, img.Height); }
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Bmp);
        using var pngMs = new MemoryStream();
        bmp.Save(pngMs, ImageFormat.Png);
        return (ms.ToArray()[14..], pngMs.ToArray());
    }

    private static void SetClipboard(byte[] dib, byte[] png)
    {
        var opened = false;
        for (var i = 0; i < 20 && !(opened = OpenClipboard(IntPtr.Zero)); i++) Thread.Sleep(50);
        if (!opened) throw new InvalidOperationException("Could not open the clipboard.");
        try
        {
            EmptyClipboard();
            Put(CfDib, dib);
            var pngFormat = RegisterClipboardFormat("PNG");
            if (pngFormat != 0) Put(pngFormat, png);
        }
        finally { CloseClipboard(); }
    }

    private static void Put(uint format, byte[] data)
    {
        var mem = GlobalAlloc(GmemMoveable, (UIntPtr)data.Length);
        if (mem == IntPtr.Zero) throw new OutOfMemoryException();
        var ptr = GlobalLock(mem);
        Marshal.Copy(data, 0, ptr, data.Length);
        GlobalUnlock(mem);
        if (SetClipboardData(format, mem) == IntPtr.Zero) { GlobalFree(mem); throw new InvalidOperationException("SetClipboardData failed."); }
    }

    private static bool IsWine()
    {
        try { return WineGetVersion() != IntPtr.Zero; } catch { return false; }
    }

    // Native Linux apps (e.g. Discord) do not always see Wine's clipboard, so also hand the PNG to wl-copy/xclip.
    private static void TryLinuxClipboard(byte[] png)
    {
        var wayland = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));
        var tools = wayland
            ? new[] { ("/usr/bin/wl-copy", "--type image/png"), ("/usr/bin/xclip", "-selection clipboard -t image/png -i") }
            : new[] { ("/usr/bin/xclip", "-selection clipboard -t image/png -i"), ("/usr/bin/wl-copy", "--type image/png") };
        foreach (var (exe, args) in tools)
        {
            if (!File.Exists(exe) && !File.Exists("Z:" + exe.Replace('/', '\\'))) continue;
            try
            {
                using var p = Process.Start(new ProcessStartInfo(exe, args)
                { RedirectStandardInput = true, UseShellExecute = false, CreateNoWindow = true });
                if (p == null) continue;
                p.StandardInput.BaseStream.Write(png);
                p.StandardInput.Close();
                p.WaitForExit(3000);
                Plugin.Log.Information("Linux clipboard via {Exe} exit={Code}", exe, p.HasExited ? p.ExitCode : -1);
                if (p.HasExited && p.ExitCode == 0) return;
            }
            catch (Exception e) { Plugin.Log.Warning(e, "Linux clipboard via {Exe} failed", exe); }
        }
    }
}

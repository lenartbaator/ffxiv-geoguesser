using System.Numerics;
using System.Runtime.InteropServices;
using GeoGuesser;
using Hexa.NET.GLFW;
using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.GLFW;
using Hexa.NET.ImGui.Backends.OpenGL3;

namespace UiPreview;

/// <summary>
/// Runs the real MainView in a desktop window with a fake host.
///   dotnet run --project tools/UiPreview                       interactive, with a simulator panel
///   dotnet run --project tools/UiPreview -- --shot out.png --tab Live --scenario demo   render one frame to a PNG
/// </summary>
internal static unsafe class Program
{
    private delegate void GlReadPixels(int x, int y, int w, int h, uint format, uint type, byte* data);
    private delegate void GlClearColor(float r, float g, float b, float a);
    private delegate void GlClear(uint mask);
    private delegate void GlViewport(int x, int y, int w, int h);
    private delegate void GlGenUInt(int n, uint* ids);
    private delegate void GlBindUInt(uint target, uint id);
    private delegate void GlTexImage2D(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, void* data);
    private delegate void GlFramebufferTexture2D(uint target, uint attachment, uint texTarget, uint tex, int level);

    private static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

    private static int Main(string[] args)
    {
        var shot = Arg(args, "--shot");
        var tab = Arg(args, "--tab");
        var scenario = Arg(args, "--scenario");
        var width = int.Parse(Arg(args, "--width") ?? (shot != null ? "900" : "1280"));
        var height = int.Parse(Arg(args, "--height") ?? (shot != null ? "620" : "760"));
        var scale = float.Parse(Arg(args, "--scale") ?? "1", System.Globalization.CultureInfo.InvariantCulture);

        var host = new FakeHost();
        var view = new MainView(host) { SelectTab = tab };
        var settingsView = new SettingsView(host);
        var viewName = Arg(args, "--view") ?? (tab != null ? "event" : "list");
        if (viewName == "event") host.OpenEvent(host.Library.Events[0]);
        if (args.Contains("--settings")) host.SettingsVisible = true;
        ApplyScenario(host, scenario);
        if (args.Contains("--crop")) view.ShowCrop(new FakeShot(Path.GetTempPath()), 0);

        if (GLFW.Init() == 0) { Console.Error.WriteLine("Failed to initialise GLFW (is a display available?)"); return 1; }
        GLFW.WindowHint(GLFW.GLFW_CONTEXT_VERSION_MAJOR, 3);
        GLFW.WindowHint(GLFW.GLFW_CONTEXT_VERSION_MINOR, 0);
        if (shot != null) GLFW.WindowHint(0x20004, 0);
        var window = GLFW.CreateWindow(width, height, "GeoGuesser UI preview", default, default);
        if (window.IsNull) { Console.Error.WriteLine("Failed to create window"); return 1; }
        GLFW.MakeContextCurrent(window);
        GLFW.SwapInterval(shot != null ? 0 : 1);

        var ctx = ImGui.CreateContext();
        ImGui.SetCurrentContext(ctx);
        var io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.NavEnableKeyboard;
        io.IniFilename = (byte*)null;
        ImGui.StyleColorsDark();
        LoadFont(io, 16 * scale);
        ImGui.GetStyle().ScaleAllSizes(scale);

        var nativeWindow = new Hexa.NET.ImGui.Backends.GLFW.GLFWwindowPtr((Hexa.NET.ImGui.Backends.GLFW.GLFWwindow*)window.Handle);
        ImGuiImplGLFW.SetCurrentContext(ctx);
        ImGuiImplGLFW.InitForOpenGL(nativeWindow, true);
        ImGuiImplOpenGL3.SetCurrentContext(ctx);
        ImGuiImplOpenGL3.Init("#version 130");

        var clearColor = GL<GlClearColor>("glClearColor");
        var clear = GL<GlClear>("glClear");
        var viewport = GL<GlViewport>("glViewport");
        if (shot != null) CreateTarget(width, height);
        var frames = 0;
        var theme = 0;

        while (GLFW.WindowShouldClose(window) == 0)
        {
            GLFW.PollEvents();
            ImGuiImplOpenGL3.NewFrame();
            ImGuiImplGLFW.NewFrame();
            if (shot != null) { io.DisplaySize = new Vector2(width, height); io.DisplayFramebufferScale = Vector2.One; }
            ImGui.NewFrame();

            var vp = ImGui.GetMainViewport();
            var sim = shot == null;
            var mainW = sim ? vp.Size.X * 0.62f : vp.Size.X;
            ImGui.SetNextWindowPos(Vector2.Zero);
            ImGui.SetNextWindowSize(new Vector2(mainW, vp.Size.Y));
            if (host.WindowVisible)
            {
                if (ImGui.Begin("GeoGuesser###GeoGuesserMain", ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize))
                    view.Draw();
                ImGui.End();
            }
            if (host.SettingsVisible)
            {
                var open = true;
                ImGui.SetNextWindowSize(new Vector2(560, 380), ImGuiCond.FirstUseEver);
                ImGui.SetNextWindowPos(new Vector2(mainW * 0.15f, 90), ImGuiCond.FirstUseEver);
                if (ImGui.Begin("GeoGuesser Settings###GeoGuesserSettings", ref open)) settingsView.Draw();
                ImGui.End();
                host.SettingsVisible = open;
            }
            if (sim) DrawSimulator(host, vp, mainW, ref theme);

            ImGui.Render();
            int fw = width, fh = height;
            if (shot == null) GLFW.GetFramebufferSize(window, &fw, &fh);
            viewport(0, 0, fw, fh);
            clearColor(0.08f, 0.08f, 0.09f, 1);
            clear(0x4000);
            ImGuiImplOpenGL3.RenderDrawData(ImGui.GetDrawData());

            if (shot != null && ++frames == 6)
            {
                SavePng(shot, fw, fh);
                Console.WriteLine($"Saved {shot} ({fw}x{fh})");
                break;
            }
            GLFW.SwapBuffers(window);
        }

        ImGuiImplOpenGL3.Shutdown();
        ImGuiImplGLFW.Shutdown();
        ImGui.DestroyContext();
        GLFW.DestroyWindow(window);
        GLFW.Terminate();
        return 0;
    }

    private static void ApplyScenario(FakeHost host, string? scenario)
    {
        if (scenario != null && host.Current == null) host.OpenEvent(host.Library.Events[0]);
        switch (scenario)
        {
            case "empty": host.LoadEmpty(); break;
            case "demo":
                host.PlayDemo(2);
                host.Current!.Event.ReplyMode = GeoGuesser.Core.ReplyMode.Auto;
                host.StartRound(2);
                foreach (var k in new[] { "text", "wrong", "zone", "correct", "near", "correct", "correct" }) host.Tell(k);
                break;
            case "done": host.PlayDemo(10); break;
        }
    }

    private static void DrawSimulator(FakeHost host, ImGuiViewportPtr vp, float x, ref int theme)
    {
        ImGui.SetNextWindowPos(new Vector2(x, 0));
        ImGui.SetNextWindowSize(new Vector2(vp.Size.X - x, vp.Size.Y));
        ImGui.Begin("Simulator (preview only)", ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse);
        ImGui.TextWrapped("Fake host: nothing here touches the game or your files.");
        ImGui.SeparatorText("Open event");
        ImGui.TextUnformatted(host.Current?.Event.Name ?? "(none - event list shown)");
        if (host.Current != null)
        {
            if (ImGui.Button("Reset results")) host.LoadSample();
            ImGui.SameLine(); if (ImGui.Button("Play 10 rounds")) host.PlayDemo(10);
        }
        ImGui.SeparatorText("Incoming tell (needs an open round)");
        ImGui.BeginDisabled(host.Current == null);
        if (ImGui.Button("Correct")) host.Tell("correct");
        ImGui.SameLine(); if (ImGui.Button("Within margin")) host.Tell("near");
        ImGui.SameLine(); if (ImGui.Button("Wrong place")) host.Tell("wrong");
        if (ImGui.Button("Wrong zone")) host.Tell("zone");
        ImGui.SameLine(); if (ImGui.Button("Not coordinates")) host.Tell("text");
        ImGui.EndDisabled();
        ImGui.SeparatorText("Look");
        var t = theme;
        if (ImGui.RadioButton("Dark", ref t, 0)) ImGui.StyleColorsDark();
        ImGui.SameLine(); if (ImGui.RadioButton("Light", ref t, 1)) ImGui.StyleColorsLight();
        ImGui.SameLine(); if (ImGui.RadioButton("Classic", ref t, 2)) ImGui.StyleColorsClassic();
        theme = t;
        ImGui.SeparatorText("Tells sent by the plugin");
        foreach (var line in host.GameChat) ImGui.TextWrapped(line);
        if (ImGui.Button("Clear")) host.GameChat.Clear();
        ImGui.End();
    }

    private static void LoadFont(ImGuiIOPtr io, float size)
    {
        string[] candidates =
        [
            @"C:\Windows\Fonts\segoeui.ttf", "/usr/share/fonts/noto/NotoSans-Regular.ttf", "/usr/share/fonts/TTF/NotoSans-Regular.ttf",
            "/usr/share/fonts/TTF/DejaVuSans.ttf", "/usr/share/fonts/dejavu/DejaVuSans.ttf", "/usr/share/fonts/liberation/LiberationSans-Regular.ttf",
        ];
        var path = candidates.FirstOrDefault(File.Exists);
        if (path != null) io.Fonts.AddFontFromFileTTF(path, size);
        else io.Fonts.AddFontDefault();
    }

    // Offscreen target so screenshots have the exact requested size regardless of the window manager.
    private static void CreateTarget(int w, int h)
    {
        uint tex, fbo;
        GL<GlGenUInt>("glGenTextures")(1, &tex);
        GL<GlBindUInt>("glBindTexture")(0x0DE1, tex);
        GL<GlTexImage2D>("glTexImage2D")(0x0DE1, 0, 0x1908, w, h, 0, 0x1908, 0x1401, null);
        GL<GlGenUInt>("glGenFramebuffers")(1, &fbo);
        GL<GlBindUInt>("glBindFramebuffer")(0x8D40, fbo);
        GL<GlFramebufferTexture2D>("glFramebufferTexture2D")(0x8D40, 0x8CE0, 0x0DE1, tex, 0);
    }

    private static T GL<T>(string name) where T : Delegate => Marshal.GetDelegateForFunctionPointer<T>((nint)GLFW.GetProcAddress(name));

    private static void SavePng(string path, int w, int h)
    {
        var px = new byte[w * h * 4];
        fixed (byte* p = px) GL<GlReadPixels>("glReadPixels")(0, 0, w, h, 0x1908, 0x1401, p);
        var raw = new byte[(w * 4 + 1) * h];
        for (var y = 0; y < h; y++)
        {
            Buffer.BlockCopy(px, (h - 1 - y) * w * 4, raw, y * (w * 4 + 1) + 1, w * 4);
            for (var x = 3; x < w * 4; x += 4) raw[y * (w * 4 + 1) + 1 + x] = 255;
        }
        using var ms = new MemoryStream();
        using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, true)) z.Write(raw);
        using var fs = File.Create(path);
        fs.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        var ihdr = new byte[13];
        BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(w)).CopyTo(ihdr, 0);
        BitConverter.GetBytes(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(h)).CopyTo(ihdr, 4);
        ihdr[8] = 8; ihdr[9] = 6;
        Chunk(fs, "IHDR", ihdr); Chunk(fs, "IDAT", ms.ToArray()); Chunk(fs, "IEND", []);
    }

    private static void Chunk(Stream s, string type, byte[] data)
    {
        var len = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(len, data.Length);
        var td = System.Text.Encoding.ASCII.GetBytes(type).Concat(data).ToArray();
        var crc = new byte[4]; System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(td));
        s.Write(len); s.Write(td); s.Write(crc);
    }

    private static uint Crc(byte[] d)
    {
        var c = 0xFFFFFFFFu;
        foreach (var b in d)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }
        return ~c;
    }
}

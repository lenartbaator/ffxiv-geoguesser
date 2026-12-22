using GeoGuesser.Core;

namespace GeoGuesser;

/// <summary>Everything the UI needs from its environment. Implemented by the plugin and by the UI preview tool.</summary>
public interface IUiHost
{
    EventLibrary Library { get; }
    /// <summary>Settings applied to newly created events.</summary>
    EventDef Defaults { get; }
    /// <summary>The event open in the main window, or null while the event list is shown.</summary>
    Session? Current { get; }
    bool SettingsVisible { get; set; }
    string ExportDir { get; }
    void OpenEvent(Session s);
    void CloseEvent();
    /// <summary>Requests persistence of events and settings (changes are detected and written shortly after).</summary>
    void Save();
    void SendReply(Session session, int round, Submission sub);
    (string Zone, uint Territory, double X, double Y)? CurrentMapPosition();
    IReadOnlyList<(uint Id, string Name)> Zones();
    /// <summary>Captures the game scene into memory so it can be cropped before it is saved.</summary>
    Task<IScreenshot> CaptureAsync();
    Task CopyImageAsync(string source);
    void SetWindowVisible(bool visible);
    void LogError(Exception e, string message);
}

/// <summary>A captured, not yet saved, screenshot.</summary>
public interface IScreenshot : IDisposable
{
    int Width { get; }
    int Height { get; }
    /// <summary>Draws the image at the given size on screen at the current ImGui cursor position.</summary>
    void Draw(System.Numerics.Vector2 size);
    /// <summary>Saves as PNG (optionally cropped, in image pixels) and returns the path.</summary>
    Task<string> SaveAsync(string eventName, string baseName, CropRect? crop);
}

using System.Collections.Concurrent;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace GeoGuesser;

/// <summary>Sends tells through the game's chat box, one per second to stay under the game's chat rate limit.</summary>
public sealed class ChatSender : IDisposable
{
    private readonly ConcurrentQueue<(Func<string?> Build, Action? Done)> queue = new();
    private DateTime next = DateTime.MinValue;

    public ChatSender() => Plugin.Framework.Update += OnUpdate;

    /// <summary>Queues a chat line. The builder runs on the framework thread right before sending; null skips it.</summary>
    public void Enqueue(Func<string?> build, Action? done = null) => queue.Enqueue((build, done));

    private void OnUpdate(Dalamud.Plugin.Services.IFramework _)
    {
        if (DateTime.UtcNow < next || !queue.TryDequeue(out var item)) return;
        next = DateTime.UtcNow.AddSeconds(1);
        try
        {
            var line = item.Build();
            if (line == null) return;
            Send(line);
            item.Done?.Invoke();
        }
        catch (Exception e) { Plugin.Log.Error(e, "Failed to send tell"); }
    }

    private static unsafe void Send(string line)
    {
        var ui = UIModule.Instance();
        if (ui == null) throw new InvalidOperationException("UI module unavailable");
        var str = Utf8String.FromString(line);
        try { ui->ProcessChatBoxEntry(str); }
        finally { str->Dtor(true); }
    }

    public void Dispose() => Plugin.Framework.Update -= OnUpdate;
}

using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GeoGuesser;

public sealed class SettingsWindow : Window
{
    private readonly SettingsView view;

    public SettingsWindow(IUiHost host) : base("GeoGuesser Settings###GeoGuesserSettings")
    {
        view = new SettingsView(host);
        Size = new Vector2(560, 360);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() => view.Draw();
}

using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;

namespace GeoGuesser;

public sealed class MainWindow : Window
{
    private readonly MainView view;

    public MainWindow(IUiHost host) : base("GeoGuesser###GeoGuesserMain")
    {
        view = new MainView(host);
        Size = new Vector2(760, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void Draw() => view.Draw();
}

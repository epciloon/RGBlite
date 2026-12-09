using System.Windows.Controls;
using Wpf.Ui.Controls;

namespace RGBlight.UI;

/// <summary>Where devices stand relative to each other; decides the order in which moving effects cross them.</summary>
public sealed class LayoutWindow : FluentWindow
{
    public LayoutWindow(AppHost host)
    {
        Width = 1000; Height = 700;
        var scene = new SceneView(host.Config, host.Engine) { Height = 560 };
        scene.LayoutEdited += host.Touch;
        var root = new StackPanel();
        root.Children.Add(Ui.Text(L.T("Cihazları masanızdaki yerlerine sürükleyin. Akan efektler bu sıraya göre ilerler. Boyut için sağ alt köşeden çekin."), 12.5, 0.75));
        root.Children.Add(scene);
        Ui.Frame(this, L.T("Yerleşim"), root);
    }
}

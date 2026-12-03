using System.Windows;
using System.Windows.Controls;
using RGBlight.Core;
using Wpf.Ui.Controls;
using TextBox = Wpf.Ui.Controls.TextBox;

namespace RGBlight.UI;

/// <summary>Everything about one device: its effect, a paintable picture, and rarely needed settings folded away.</summary>
public sealed class DeviceWindow : FluentWindow
{
    private static readonly string[] Palette =
    {
        "#000000", "#FFFFFF", "#FF0000", "#FF8000", "#FFFF00", "#80FF00", "#00FF00",
        "#00FFFF", "#0080FF", "#0000FF", "#8000FF", "#FF00FF", "#FF0080", "#808080",
    };

    private readonly AppHost _host;
    private readonly string _id;
    private readonly EffectPanel _fx = new("Temanın efekti");
    private readonly DevicePreview _preview;

    public DeviceWindow(AppHost host, Fixture f)
    {
        _host = host;
        _id = f.Id;
        FixtureLayout layout;
        lock (Engine.Sync) layout = host.Config.Layout[_id];
        bool keyboard = KeyboardLayout.For(f) != null, mouse = f.Kind == FixtureKind.Mouse;
        Width = keyboard ? 1040 : 560;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 20;
        ResizeMode = ResizeMode.CanMinimize;

        var root = new StackPanel();
        root.Children.Add(Ui.Section("Lightbulb24", Ui.Text("Işık")));
        _fx.HorizontalAlignment = HorizontalAlignment.Left; _fx.Width = 500;
        root.Children.Add(_fx);

        root.Children.Add(Ui.Section(keyboard ? "Keyboard24" : "PaintBrush24", Ui.Text(keyboard ? "Tuşlar" : mouse ? "Bölgeler" : "LED'ler")));
        _preview = new DevicePreview(host, _id) { Height = keyboard ? 325 : mouse ? 300 : 170, Margin = new Thickness(0, 10, 0, 4) };
        root.Children.Add(PaintBar());
        root.Children.Add(_preview);
        root.Children.Add(Ui.Text("Renk seçip tıklayın ya da sürükleyin. Sağ tık boyayı siler. Boyalı yerlerde efekt görünmez.", 11.5, 0.6));
        if (mouse && host.Mouse != null) root.Children.Add(MouseInfoSection());
        root.Children.Add(Advanced(f, layout));
        Ui.Frame(this, layout.Label ?? f.Name, root);

        _fx.Changed += host.Touch;
        _fx.InheritChanged += inherit =>
        {
            lock (Engine.Sync) host.Config.CurrentTheme.For(_id).UseOwnEffect = !inherit;
            host.Touch();
        };
        host.ThemeSwitched += Reload;
        Closed += (_, _) => host.ThemeSwitched -= Reload;
        Reload();
    }

    private void Reload()
    {
        FixtureTheme ft;
        lock (Engine.Sync) ft = _host.Config.CurrentTheme.For(_id);
        _fx.Bind(ft.Effect, inherit: !ft.UseOwnEffect);
    }

    private UIElement PaintBar()
    {
        var dock = new DockPanel { LastChildFill = false };
        var current = EffectPanel.Swatch(_preview.PaintColor, 26);
        current.Width = 52; current.Margin = new Thickness(8, 0, 14, 0); current.ToolTip = "Seçili renk — başka renk için tıklayın";
        void Set(Rgb c) { _preview.PaintColor = c; current.Background = MediaColors.Brush(c); }
        current.MouseLeftButtonUp += (_, _) => Set(ColorPickerWindow.Pick(this, _preview.PaintColor, c => current.Background = MediaColors.Brush(c)));
        dock.Children.Add(current);
        foreach (var hex in Palette)
        {
            var s = EffectPanel.Swatch(Rgb.FromHex(hex), 20);
            s.Margin = new Thickness(0, 0, 3, 0);
            s.MouseLeftButtonUp += (_, _) => Set(Rgb.FromHex(hex));
            dock.Children.Add(s);
        }
        var clear = Ui.Button(null, "Eraser24", () => _preview.ClearAll()); clear.ToolTip = "Boyayı temizle";
        var fill = Ui.Button(null, "PaintBucket24", () => _preview.FillAll()); fill.ToolTip = "Hepsini bu renge boya";
        DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(fill, Dock.Right);
        dock.Children.Add(clear); dock.Children.Add(fill);
        return dock;
    }

    /// <summary>Read-only for now: changing these would have to be saved in the mouse itself.</summary>
    private UIElement MouseInfoSection()
    {
        var battery = Ui.Text("okunuyor…"); var dpi = Ui.Text(""); var polling = Ui.Text(""); var sleep = Ui.Text("");
        var p = new StackPanel();
        p.Children.Add(Ui.Section("Info24", Ui.Text("Fare bilgileri")));
        p.Children.Add(Ui.Row("Pil", battery));
        p.Children.Add(Ui.Row("DPI kademeleri", dpi));
        p.Children.Add(Ui.Row("Tarama hızı", polling));
        p.Children.Add(Ui.Row("Uyku süresi", sleep));
        void Show() => Dispatcher.BeginInvoke(() =>
        {
            if (_host.Mouse.Info is not { } i) { battery.Text = "okunamadı"; return; }
            battery.Text = $"%{i.Battery}" + (i.Charging ? " (şarj oluyor)" : "");
            dpi.Text = string.Join("  ·  ", i.Dpi);
            polling.Text = i.PollingHz > 0 ? $"{i.PollingHz} Hz" : "?";
            sleep.Text = i.Sleep;
        });
        _host.Mouse.InfoChanged += Show;
        Closed += (_, _) => _host.Mouse.InfoChanged -= Show;
        _host.Mouse.RequestInfo();
        return p;
    }

    private UIElement Advanced(Fixture f, FixtureLayout layout)
    {
        var p = new StackPanel();
        void Edit(Action<FixtureLayout> a)
        {
            lock (Engine.Sync) { a(layout); _host.Engine.AllFixtures.FirstOrDefault(x => x.Id == _id)?.ComputePositions(layout); }
            _host.Touch();
        }
        var name = new TextBox { Text = layout.Label ?? f.Name };
        name.TextChanged += (_, _) => Edit(l => l.Label = string.IsNullOrWhiteSpace(name.Text) ? null : name.Text.Trim());
        p.Children.Add(Ui.Row("Görünen ad", name));

        if (_host.OpenRgb.GetMaxFps(f) is int fps)
        {
            var v = Ui.Text(fps.ToString(), 12, 0.7); v.Width = 30; v.TextAlignment = TextAlignment.Right;
            var d = new DockPanel(); DockPanel.SetDock(v, Dock.Right); d.Children.Add(v);
            d.Children.Add(Ui.Slider(5, _host.OpenRgb.GetFpsLimit(f), 1, fps, x => { v.Text = ((int)x).ToString(); _host.OpenRgb.SetMaxFps(f, (int)x); _host.Touch(); }));
            var row = Ui.Row("Kare hızı", d); row.ToolTip = "Işıklar takılıyorsa düşürün.";
            p.Children.Add(row);
        }
        if (f.Kind == FixtureKind.Linear)
        {
            var rings = new ComboBox();
            rings.Items.Add("Şerit");
            for (int i = 1; i <= 8; i++) rings.Items.Add($"{i} fan");
            rings.SelectedIndex = layout.Shape == FixtureShape.Rings ? Math.Clamp(layout.RingCount, 1, 8) : 0;
            rings.SelectionChanged += (_, _) => Edit(l => { l.Shape = rings.SelectedIndex == 0 ? FixtureShape.Line : FixtureShape.Rings; if (rings.SelectedIndex > 0) l.RingCount = rings.SelectedIndex; });
            p.Children.Add(Ui.Row("Tür", rings));
            var rev = new ToggleSwitch { IsChecked = layout.Reverse };
            rev.Checked += (_, _) => Edit(l => l.Reverse = true);
            rev.Unchecked += (_, _) => Edit(l => l.Reverse = false);
            p.Children.Add(Ui.Row("Sırayı ters çevir", rev));
        }
        if (f.Resizable)
        {
            var box = new TextBox { Text = f.LedCount.ToString(), Width = 80 };
            var apply = Ui.Button("Uygula", null, () =>
            {
                if (int.TryParse(box.Text, out int n) && n != f.LedCount) _host.OpenRgb.RequestResize(f, Math.Clamp(n, 0, Math.Max(1, f.MaxLeds)));
            });
            apply.Margin = new Thickness(8, 0, 0, 0);
            var d = new StackPanel { Orientation = Orientation.Horizontal }; d.Children.Add(box); d.Children.Add(apply);
            p.Children.Add(Ui.Row("LED sayısı", d));
        }
        return new Expander { Header = "Gelişmiş", IsExpanded = false, Content = p, Margin = new Thickness(0, 12, 0, 0) };
    }
}

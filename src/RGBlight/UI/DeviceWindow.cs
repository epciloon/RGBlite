using System.Windows;
using System.Windows.Controls;
using RGBlight.Core;
using RGBlight.Devices;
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
    private readonly EffectPanel _fx = new(L.T("Temanın efekti"));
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
        root.Children.Add(Ui.Section("Lightbulb24", Ui.Text(L.T("Işık"))));
        _fx.HorizontalAlignment = HorizontalAlignment.Left; _fx.Width = 500;
        root.Children.Add(_fx);

        root.Children.Add(Ui.Section(keyboard ? "Keyboard24" : "PaintBrush24", Ui.Text(keyboard ? L.T("Tuşlar") : mouse ? L.T("Bölgeler") : L.T("LED'ler"))));
        _preview = new DevicePreview(host, _id) { Height = keyboard ? 325 : mouse ? 300 : 170, Margin = new Thickness(0, 10, 0, 4) };
        root.Children.Add(PaintBar());
        root.Children.Add(_preview);
        root.Children.Add(Ui.Text(L.T("Renk seçip tıklayın ya da sürükleyin. Sağ tık boyayı siler. Boyalı yerlerde efekt görünmez."), 11.5, 0.6));
        if (mouse && host.Mouse != null) root.Children.Add(MouseInfoSection());
        if (keyboard && host.Keyboard != null && f.Id == "orgb:ROG OMNI RECEIVER:Keyboard")
        {
            root.Children.Add(KeyBindingSection());
            root.Children.Add(KeyboardInfoSection());
        }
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
        current.Width = 52; current.Margin = new Thickness(8, 0, 14, 0); current.ToolTip = L.T("Seçili renk — başka renk için tıklayın");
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
        var clear = Ui.Button(null, "Eraser24", () => _preview.ClearAll()); clear.ToolTip = L.T("Boyayı temizle");
        var fill = Ui.Button(null, "PaintBucket24", () => _preview.FillAll()); fill.ToolTip = L.T("Hepsini bu renge boya");
        DockPanel.SetDock(clear, Dock.Right); DockPanel.SetDock(fill, Dock.Right);
        dock.Children.Add(clear); dock.Children.Add(fill);
        return dock;
    }

    /// <summary>Battery and settings. DPI can be changed (saved in the mouse); polling rate and sleep are read-only for now.</summary>
    private UIElement MouseInfoSection()
    {
        var battery = Ui.Text(L.T("okunuyor…")); var polling = Ui.Text(""); var sleep = Ui.Text("");
        var status = Ui.Text("", 11.5, 0.6);
        // One row per level: slider + box. The slider is logarithmic (100…42000): low values, where small
        // steps matter, get most of its length. Nothing is written to the mouse until "Uygula".
        const double LogMin = 2, LogMax = 4.6232; // log10(100), log10(42000)
        static int ToDpi(double s) => Math.Clamp((int)Math.Round(Math.Pow(10, LogMin + (LogMax - LogMin) * s / 1000) / 50) * 50, KerisMouseBackend.MinDpi, KerisMouseBackend.MaxDpi);
        static double ToSlider(int dpi) => 1000 * (Math.Log10(Math.Max(KerisMouseBackend.MinDpi, dpi)) - LogMin) / (LogMax - LogMin);
        var boxes = new TextBox[4];
        var sliders = new Slider[4];
        var rows = new Border[4];
        var dots = new System.Windows.Shapes.Ellipse[4];
        var checks = new Border[4];
        var lastRead = new string[4]; // value last read from the mouse, so a refresh never overwrites your edit
        var dpiPanel = new StackPanel();
        for (int k = 0; k < 4; k++)
        {
            var box = boxes[k] = new TextBox { Width = 82, IsEnabled = false };
            var slider = sliders[k] = new Slider { Minimum = 0, Maximum = 1000, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
            bool fromBox = false, fromSlider = false;
            slider.ValueChanged += (_, e) => { if (fromBox) return; fromSlider = true; box.Text = ToDpi(e.NewValue).ToString(); fromSlider = false; };
            box.TextChanged += (_, _) =>
            {
                if (fromSlider || !int.TryParse(box.Text.Trim(), out int v) || v < KerisMouseBackend.MinDpi || v > KerisMouseBackend.MaxDpi) return;
                fromBox = true; slider.Value = ToSlider(v); fromBox = false;
            };
            var dock = new DockPanel();
            var dot = dots[k] = new System.Windows.Shapes.Ellipse { Width = 14, Height = 14, Margin = new Thickness(0, 0, 8, 0), Fill = System.Windows.Media.Brushes.Gray, ToolTip = L.T("Farenin bu kademede yaktığı renk") };
            var label = Ui.Text($"{k + 1}.", 12, 0.6); label.Width = 18;
            // Round tick: shows the active level, and clicking it switches the mouse to that level.
            int level = k;
            var check = checks[k] = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 8, 0), Cursor = System.Windows.Input.Cursors.Hand,
                BorderThickness = new Thickness(1.5), BorderBrush = MediaColors.Brush(new Rgb(140, 140, 150)), Background = System.Windows.Media.Brushes.Transparent,
                ToolTip = L.T("Fareyi bu kademeye geçir"),
                Child = new System.Windows.Controls.TextBlock { Text = "", FontSize = 12, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = System.Windows.Media.Brushes.White },
            };
            check.MouseLeftButtonUp += (_, _) => { status.Text = L.F("Fare {0}. kademeye geçiriliyor…", level + 1); _host.Mouse.SetActiveLevel(level); };
            DockPanel.SetDock(check, Dock.Left);
            DockPanel.SetDock(dot, Dock.Left); DockPanel.SetDock(label, Dock.Left); DockPanel.SetDock(box, Dock.Right);
            dock.Children.Add(check);
            dock.Children.Add(dot); dock.Children.Add(label); dock.Children.Add(box); dock.Children.Add(slider);
            var row = rows[k] = new Border
            {
                Child = dock, Padding = new Thickness(6, 3, 4, 3), Margin = new Thickness(0, 0, 0, 3), CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(1.5), BorderBrush = System.Windows.Media.Brushes.Transparent,
            };
            dpiPanel.Children.Add(row);
        }
        var apply = Ui.Button(L.T("Uygula"), null, () =>
        {
            var values = new List<int>();
            foreach (var b in boxes)
            {
                if (!b.IsEnabled) continue;
                if (!int.TryParse(b.Text.Trim(), out int v) || v < KerisMouseBackend.MinDpi || v > KerisMouseBackend.MaxDpi)
                {
                    status.Text = L.F("DPI {0}–{1} arasında olmalı.", KerisMouseBackend.MinDpi, KerisMouseBackend.MaxDpi);
                    return;
                }
                values.Add(v / KerisMouseBackend.DpiStep * KerisMouseBackend.DpiStep);
            }
            status.Text = L.T("Fareye yazılıyor…");
            _host.Mouse.SetDpi(values.ToArray());
        });
        apply.HorizontalAlignment = HorizontalAlignment.Left;
        apply.Margin = new Thickness(74, 4, 0, 0);
        dpiPanel.Children.Add(apply);

        var p = new StackPanel();
        p.Children.Add(Ui.Section("Info24", Ui.Text(L.T("Fare ayarları"))));
        p.Children.Add(Ui.Row(L.T("Pil"), battery));
        p.Children.Add(Ui.Row(L.T("DPI kademeleri"), dpiPanel));
        p.Children.Add(Ui.Row("", status));
        p.Children.Add(Ui.Row(L.T("Tarama hızı"), polling));
        p.Children.Add(Ui.Row(L.T("Uyku süresi"), sleep));
        void Show() => Dispatcher.BeginInvoke(() =>
        {
            if (_host.Mouse.Info is not { } i) { battery.Text = L.T("okunamadı"); return; }
            battery.Text = L.Pct(i.Battery) + (i.Charging ? L.T(" (şarj oluyor)") : "");
            for (int k = 0; k < boxes.Length; k++)
            {
                bool used = k < i.Dpi.Length;
                boxes[k].IsEnabled = used;
                rows[k].Visibility = used ? Visibility.Visible : Visibility.Collapsed;
                if (!used) continue;
                string read = i.Dpi[k].ToString();
                if (lastRead[k] == null || boxes[k].Text == lastRead[k]) boxes[k].Text = read; // also moves the slider
                lastRead[k] = read;
                var c = k < i.LevelColors.Length ? i.LevelColors[k] : Rgb.Black;
                dots[k].Fill = MediaColors.Brush(c);
                bool active = k == i.ActiveLevel;
                rows[k].BorderBrush = active ? MediaColors.Brush(c) : System.Windows.Media.Brushes.Transparent;
                rows[k].Background = active ? MediaColors.Brush(c, 40) : System.Windows.Media.Brushes.Transparent;
                rows[k].ToolTip = active ? L.T("Fare şu an bu kademede") : null;
                checks[k].Background = active ? MediaColors.Brush(c) : System.Windows.Media.Brushes.Transparent;
                checks[k].BorderBrush = active ? MediaColors.Brush(c) : MediaColors.Brush(new Rgb(140, 140, 150));
                ((System.Windows.Controls.TextBlock)checks[k].Child).Text = active ? "✓" : "";
            }
            if (status.Text.Contains(L.T("geçiriliyor"))) status.Text = "";
            if (status.Text.StartsWith("Fareye")) status.Text = L.T("Kaydedildi: fare kapatılıp açılınca da kalır. (50'nin katlarına yuvarlanır)");
            polling.Text = i.PollingHz > 0 ? $"{i.PollingHz} Hz" : "?";
            sleep.Text = i.Sleep;
        });
        _host.Mouse.InfoChanged += Show;
        // The DPI button on the mouse changes the level on its own; look again every 2 s while this window is open.
        var refresh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        refresh.Tick += (_, _) => _host.Mouse.RequestInfo();
        refresh.Start();
        Closed += (_, _) => { refresh.Stop(); _host.Mouse.InfoChanged -= Show; };
        _host.Mouse.RequestInfo();
        return p;
    }

    /// <summary>Battery of the wireless keyboard (read every minute).</summary>
    /// <summary>Key bindings: switch on the mode, click a key in the drawing, choose what it should do.
    /// Kept in the app's config and sent to the keyboard after every (re)connect; nothing is saved in the keyboard.</summary>
    private UIElement KeyBindingSection()
    {
        var p = new StackPanel();
        var mode = new ToggleSwitch { Content = L.T("Tuş atama modu (tuşa tıklayınca boyamaz, seçer)") };
        p.Children.Add(Ui.Section("Keyboard24", Ui.Text(L.T("Tuş atama")), mode));

        var selected = Ui.Text(L.T("Modu açıp çizimde bir tuşa tıklayın."), 13);
        var kind = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        foreach (var k in new[] { L.T("Varsayılan (kendisi)"), L.T("Başka bir tuş"), L.T("Medya tuşu"), L.T("Fare tıklaması"), L.T("Kısayol (tuşlar birlikte)") }) kind.Items.Add(k);
        var target = new ComboBox { Width = 260, HorizontalAlignment = HorizontalAlignment.Left };
        var mods = KeyCodes.Modifiers.Select(m => new CheckBox { Content = m.Name, Margin = new Thickness(0, 0, 12, 0), Tag = m.Code }).ToArray();
        var modRow = new WrapPanel(); foreach (var m in mods) modRow.Children.Add(m);
        var status = Ui.Text("", 11.5, 0.6);
        var list = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var targetRow = Ui.Row(L.T("Hedef"), target);
        var modsRow = Ui.Row(L.T("Birlikte basılacak"), modRow);
        int src = 0;

        (string, int)[] Choices() => kind.SelectedIndex switch
        {
            1 or 4 => KeyCodes.Keys, 2 => KeyCodes.Media, 3 => KeyCodes.Mouse, _ => Array.Empty<(string, int)>(),
        };
        void ShowKind()
        {
            target.Items.Clear();
            foreach (var c in Choices()) target.Items.Add(c.Item1);
            targetRow.Visibility = Choices().Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            modsRow.Visibility = kind.SelectedIndex == 4 ? Visibility.Visible : Visibility.Collapsed;
        }
        kind.SelectionChanged += (_, _) => ShowKind();

        void RefreshList()
        {
            list.Children.Clear();
            List<KeyValuePair<string, KeyBinding>> items;
            lock (Engine.Sync) items = _host.Config.KeyBindings.ToList();
            if (items.Count == 0) { list.Children.Add(Ui.Text(L.T("Atanmış tuş yok."), 12, 0.6)); return; }
            foreach (var (key, b) in items.OrderBy(x => KeyCodes.Name(int.Parse(x.Key))))
            {
                int code = int.Parse(key);
                var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
                var remove = Ui.Button(L.T("Kaldır"), "Dismiss24", () => Save(code, null));
                DockPanel.SetDock(remove, Dock.Right);
                row.Children.Add(remove);
                row.Children.Add(Ui.Text($"{KeyCodes.Name(code)}  →  {KeyCodes.Describe(b)}", 13));
                list.Children.Add(row);
            }
        }

        void Save(int code, KeyBinding b)
        {
            lock (Engine.Sync)
            {
                if (b == null) _host.Config.KeyBindings.Remove(code.ToString());
                else _host.Config.KeyBindings[code.ToString()] = b;
            }
            _host.Keyboard.UpdateBindings(b == null ? new[] { code } : null);
            _host.Touch();
            _preview.InvalidateVisual();
            RefreshList();
            status.Text = b == null ? L.F("{0} eski haline döndü.", KeyCodes.Name(code)) : L.F("{0} → {1} gönderildi.", KeyCodes.Name(code), KeyCodes.Describe(b));
        }

        var apply = Ui.Button(L.T("Uygula"), null, () =>
        {
            if (src == 0) { status.Text = L.T("Önce çizimde bir tuş seçin."); return; }
            var choices = Choices();
            KeyBinding b = kind.SelectedIndex switch
            {
                0 => null,
                1 when target.SelectedIndex >= 0 => new KeyBinding { Type = "key", Code = choices[target.SelectedIndex].Item2 },
                2 when target.SelectedIndex >= 0 => new KeyBinding { Type = "media", Code = choices[target.SelectedIndex].Item2 },
                3 when target.SelectedIndex >= 0 => new KeyBinding { Type = "mouse", Code = choices[target.SelectedIndex].Item2 },
                4 when target.SelectedIndex >= 0 => new KeyBinding
                {
                    Type = "combo",
                    Keys = mods.Where(m => m.IsChecked == true).Select(m => (int)m.Tag).Append(choices[target.SelectedIndex].Item2).ToList(),
                },
                _ => new KeyBinding { Code = -1 },
            };
            if (b?.Code == -1) { status.Text = L.T("Bir hedef seçin."); return; }
            if (b != null && b.Type != "combo" && b.Code == src) b = null; // to itself = default
            Save(src, b);
        });
        apply.HorizontalAlignment = HorizontalAlignment.Left;

        var editor = new StackPanel { IsEnabled = false };
        editor.Children.Add(Ui.Row(L.T("Seçili tuş"), selected));
        editor.Children.Add(Ui.Row(L.T("Ne yapsın"), kind));
        editor.Children.Add(targetRow);
        editor.Children.Add(modsRow);
        editor.Children.Add(Ui.Row("", apply));
        p.Children.Add(editor);
        p.Children.Add(Ui.Row("", status));
        p.Children.Add(Ui.Text(L.T("Atanmış tuşlar (çizimde sol altta mavi işaretli):"), 12, 0.75));
        p.Children.Add(list);
        p.Children.Add(Ui.Text(L.T("Atamalar klavyenin hafızasına yazılmaz; uygulama klavye her bağlandığında yeniden gönderir. Uygulama kapalıyken çalışmazlar."), 11.5, 0.55));

        _preview.IsBound = led => led < KeyCodes.ByLed.Length && KeyCodes.ByLed[led] != 0 && _host.Config.KeyBindings.ContainsKey(KeyCodes.ByLed[led].ToString());
        mode.Checked += (_, _) => { _preview.AssignMode = true; editor.IsEnabled = true; };
        mode.Unchecked += (_, _) => { _preview.AssignMode = false; _preview.SelectedLed = -1; editor.IsEnabled = false; _preview.InvalidateVisual(); };
        _preview.KeyPicked += led =>
        {
            src = led < KeyCodes.ByLed.Length ? KeyCodes.ByLed[led] : 0;
            if (src == 0) { selected.Text = L.T("Bu tuşa atama yapılamıyor (Fn ve logo ışığı)."); return; }
            selected.Text = KeyCodes.Name(src);
            KeyBinding cur;
            lock (Engine.Sync) _host.Config.KeyBindings.TryGetValue(src.ToString(), out cur);
            kind.SelectedIndex = cur == null ? 0 : cur.Type switch { "media" => 2, "mouse" => 3, "combo" => 4, _ => 1 };
            ShowKind();
            foreach (var m in mods) m.IsChecked = cur?.Type == "combo" && cur.Keys.Contains((int)m.Tag);
            int want = cur == null ? -1 : cur.Type == "combo" ? cur.Keys.Last() : cur.Code;
            target.SelectedIndex = Array.FindIndex(Choices(), c => c.Item2 == want);
            status.Text = "";
        };
        kind.SelectedIndex = 0;
        RefreshList();
        return p;
    }

    private UIElement KeyboardInfoSection()
    {
        var battery = Ui.Text(L.T("okunuyor…")); var sleep = Ui.Text("");
        var p = new StackPanel();
        p.Children.Add(Ui.Section("Info24", Ui.Text(L.T("Klavye bilgileri"))));
        p.Children.Add(Ui.Row(L.T("Pil"), battery));
        p.Children.Add(Ui.Row(L.T("Uyku süresi"), sleep));
        void Show() => Dispatcher.BeginInvoke(() =>
        {
            if (_host.Keyboard.Info is not { } i) return;
            battery.Text = L.Pct(i.Battery) + (i.Charging ? L.T(" (şarj oluyor)") : "");
            sleep.Text = i.Sleep;
        });
        _host.Keyboard.InfoChanged += Show;
        Closed += (_, _) => _host.Keyboard.InfoChanged -= Show;
        Show();
        _host.Keyboard.RequestInfo();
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
        p.Children.Add(Ui.Row(L.T("Görünen ad"), name));

        if (_host.OpenRgb.GetMaxFps(f) is int fps)
        {
            var v = Ui.Text(fps.ToString(), 12, 0.7); v.Width = 30; v.TextAlignment = TextAlignment.Right;
            var d = new DockPanel(); DockPanel.SetDock(v, Dock.Right); d.Children.Add(v);
            d.Children.Add(Ui.Slider(5, _host.OpenRgb.GetFpsLimit(f), 1, fps, x => { v.Text = ((int)x).ToString(); _host.OpenRgb.SetMaxFps(f, (int)x); _host.Touch(); }));
            var row = Ui.Row(L.T("Kare hızı"), d); row.ToolTip = L.T("Işıklar takılıyorsa düşürün.");
            p.Children.Add(row);
        }
        if (f.Kind == FixtureKind.Linear)
        {
            var rings = new ComboBox();
            rings.Items.Add(L.T("Şerit"));
            for (int i = 1; i <= 8; i++) rings.Items.Add($"{i} fan");
            rings.SelectedIndex = layout.Shape == FixtureShape.Rings ? Math.Clamp(layout.RingCount, 1, 8) : 0;
            rings.SelectionChanged += (_, _) => Edit(l => { l.Shape = rings.SelectedIndex == 0 ? FixtureShape.Line : FixtureShape.Rings; if (rings.SelectedIndex > 0) l.RingCount = rings.SelectedIndex; });
            p.Children.Add(Ui.Row(L.T("Tür"), rings));
            var rev = new ToggleSwitch { IsChecked = layout.Reverse };
            rev.Checked += (_, _) => Edit(l => l.Reverse = true);
            rev.Unchecked += (_, _) => Edit(l => l.Reverse = false);
            p.Children.Add(Ui.Row(L.T("Sırayı ters çevir"), rev));
        }
        if (f.Resizable)
        {
            var box = new TextBox { Text = f.LedCount.ToString(), Width = 80 };
            var apply = Ui.Button(L.T("Uygula"), null, () =>
            {
                if (int.TryParse(box.Text, out int n) && n != f.LedCount) _host.OpenRgb.RequestResize(f, Math.Clamp(n, 0, Math.Max(1, f.MaxLeds)));
            });
            apply.Margin = new Thickness(8, 0, 0, 0);
            var d = new StackPanel { Orientation = Orientation.Horizontal }; d.Children.Add(box); d.Children.Add(apply);
            p.Children.Add(Ui.Row(L.T("LED sayısı"), d));
        }
        return new Expander { Header = L.T("Gelişmiş"), IsExpanded = false, Content = p, Margin = new Thickness(0, 12, 0, 0) };
    }
}

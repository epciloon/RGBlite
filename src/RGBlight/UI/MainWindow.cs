using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using RGBlight.Core;
using Wpf.Ui.Controls;
using MenuItem = System.Windows.Controls.MenuItem;
using TextBlock = System.Windows.Controls.TextBlock;

namespace RGBlight.UI;

/// <summary>One narrow column: theme → effect → brightness → devices. Details live in <see cref="DeviceWindow"/>.</summary>
public sealed class MainWindow : FluentWindow
{
    private readonly AppHost _host;
    private readonly TextBlock _themeTitle = Ui.Text("");
    private readonly UniformGrid _themes = new() { Columns = 4 };
    private readonly EffectPanel _fx = new();
    private readonly ContentControl _brightness = new();
    private readonly TextBlock _brightnessText = Ui.Text("", 13, 0.8);
    private readonly UniformGrid _devices = new() { Columns = 3 };
    private readonly TextBlock _status = Ui.Text("", 11.5, 0.6);
    private readonly Dictionary<string, DeviceWindow> _open = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private LayoutWindow _layout;

    public MainWindow(AppHost host)
    {
        _host = host;
        Width = 500;
        SizeToContent = SizeToContent.Height;
        MaxHeight = SystemParameters.WorkArea.Height - 20;
        ResizeMode = ResizeMode.CanMinimize;

        var root = new StackPanel();
        var more = Ui.Button(null, "MoreHorizontal24", () => { });
        more.Margin = new Thickness(0); more.ToolTip = L.T("Temaları düzenle");
        more.ContextMenu = new ContextMenu();
        void Menu(string t, Action a) { var m = new MenuItem { Header = t }; m.Click += (_, _) => a(); more.ContextMenu.Items.Add(m); }
        Menu(L.T("Yeni tema"), NewTheme); Menu(L.T("Kopyala"), CopyTheme); Menu(L.T("Yeniden adlandır"), RenameTheme); Menu(L.T("Sil"), DeleteTheme);
        more.Click += (_, _) => { more.ContextMenu.PlacementTarget = more; more.ContextMenu.IsOpen = true; };
        root.Children.Add(Ui.Section("Color24", _themeTitle, more));
        root.Children.Add(_themes);

        root.Children.Add(Ui.Section("Sparkle24", Ui.Text(L.T("Efekt"))));
        root.Children.Add(_fx);

        root.Children.Add(Ui.Section("WeatherSunny24", Ui.Text(L.T("Parlaklık")), _brightnessText));
        root.Children.Add(_brightness);

        root.Children.Add(Ui.Section("DeveloperBoard24", Ui.Text(L.T("Cihazlar"))));
        root.Children.Add(_devices);

        var checks = new DockPanel { Margin = new Thickness(0, 10, 0, 8), LastChildFill = false };
        var auto = new CheckBox { Content = L.T("Windows ile başlat"), IsChecked = host.Config.AutoStart && Startup.TaskInstalled, IsEnabled = Startup.TaskInstalled };
        auto.Click += (_, _) => { host.Config.AutoStart = auto.IsChecked == true; host.Touch(); };
        var pause = new CheckBox { Content = L.T("Duraklat"), IsChecked = host.Engine.Paused };
        pause.Click += (_, _) => { if (host.Engine.Paused != (pause.IsChecked == true)) host.TogglePause(); };
        DockPanel.SetDock(pause, Dock.Right);
        checks.Children.Add(auto); checks.Children.Add(pause);
        root.Children.Add(checks);

        var buttons = new UniformGrid { Columns = 2 };
        buttons.Children.Add(Ui.Button(L.T("Yerleşim"), "ArrowMove24", OpenLayout));
        buttons.Children.Add(Ui.Button(L.T("Çıkış"), "Power24", host.Exit));
        root.Children.Add(buttons);
        _status.Margin = new Thickness(2, 10, 0, 0);
        root.Children.Add(_status);
        Ui.Frame(this, Logo.AppName, root);

        _fx.Changed += () => _host.Touch();
        _host.ThemeSwitched += Reload;
        _host.Engine.FixturesChanged += OnFixtures;
        if (_host.Keyboard != null) _host.Keyboard.InfoChanged += OnFixtures; // battery on the tiles
        if (_host.Mouse != null) _host.Mouse.InfoChanged += OnFixtures;
        _timer.Tick += (_, _) => ShowStatus();
        _timer.Start();
        Closed += (_, _) =>
        {
            _timer.Stop();
            _host.ThemeSwitched -= Reload;
            _host.Engine.FixturesChanged -= OnFixtures;
            if (_host.Keyboard != null) _host.Keyboard.InfoChanged -= OnFixtures;
            if (_host.Mouse != null) _host.Mouse.InfoChanged -= OnFixtures;
            foreach (var w in _open.Values.ToList()) w.Close();
            _layout?.Close();
            lock (Engine.Sync) _host.Config.Save();
        };
        // Like other tray tools: bottom right, next to the clock.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Loaded += (_, _) =>
        {
            var a = SystemParameters.WorkArea;
            Left = a.Right - ActualWidth - 12;
            Top = Math.Max(a.Top, a.Bottom - ActualHeight - 12);
        };
        Reload();
        BuildDevices();
        ShowStatus();
    }

    private Theme Current { get { lock (Engine.Sync) return _host.Config.CurrentTheme; } }

    private void Reload()
    {
        var cur = Current;
        _themeTitle.Text = L.T("Tema: ") + cur.Name;
        _themes.Children.Clear();
        foreach (var t in _host.Config.Themes.ToList())
        {
            string name = t.Name;
            var p = new StackPanel();
            p.Children.Add(new EffectPreview { Spec = t.Global, Dots = 7, Height = 16, Margin = new Thickness(0, 2, 0, 6) });
            var label = Ui.Text(name, 12.5);
            label.TextAlignment = TextAlignment.Center; label.TextWrapping = TextWrapping.NoWrap; label.TextTrimming = TextTrimming.CharacterEllipsis;
            p.Children.Add(label);
            var tile = Ui.Tile(p, () => _host.SetTheme(name), t == cur);
            EnableReorder(tile, t);
            tile.ToolTip = name;
            _themes.Children.Add(tile);
        }
        _fx.Bind(cur.Global);
        _brightnessText.Text = L.Pct(cur.Brightness);
        _brightness.Content = Ui.Slider(0, 100, 1, cur.Brightness, v =>
        {
            lock (Engine.Sync) cur.Brightness = (int)v;
            _brightnessText.Text = L.Pct((int)v);
            _host.Touch();
        });
    }

    /// <summary>Drag a theme card onto another to move it there. A plain click still selects the theme.</summary>
    private void EnableReorder(Border tile, Theme theme)
    {
        Point? down = null;
        var normal = tile.BorderBrush;
        tile.AllowDrop = true;
        tile.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(this);
        tile.PreviewMouseLeftButtonUp += (_, _) => down = null;
        tile.MouseMove += (_, e) =>
        {
            if (down is not Point start || e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
            var d = e.GetPosition(this) - start;
            if (Math.Abs(d.X) < 8 && Math.Abs(d.Y) < 8) return;
            down = null;
            tile.Opacity = 0.5;
            DragDrop.DoDragDrop(tile, new DataObject(typeof(Theme), theme), DragDropEffects.Move);
            tile.Opacity = 1;
        };
        tile.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(typeof(Theme)) ? DragDropEffects.Move : DragDropEffects.None;
            if (e.Effects == DragDropEffects.Move) tile.BorderBrush = Ui.Accent; // where it will land
            e.Handled = true;
        };
        tile.DragLeave += (_, _) => tile.BorderBrush = normal;
        tile.Drop += (_, e) =>
        {
            tile.BorderBrush = normal;
            if (e.Data.GetData(typeof(Theme)) is not Theme moved || moved == theme) return;
            lock (Engine.Sync)
            {
                var list = _host.Config.Themes;
                int to = list.IndexOf(theme);
                list.Remove(moved);
                list.Insert(Math.Min(to, list.Count), moved);
            }
            _host.Touch();
            Reload();
        };
    }

    private void OnFixtures() => Dispatcher.BeginInvoke(BuildDevices);

    private void BuildDevices()
    {
        _devices.Children.Clear();
        List<(Fixture F, string Label)> list;
        lock (Engine.Sync)
            list = _host.Engine.AllFixtures.Where(f => _host.Config.Layout.TryGetValue(f.Id, out var l) && !l.Hidden)
                .Select(f => (f, _host.Config.Layout[f.Id].Label ?? f.Name)).ToList();
        static int Order(Fixture f) => f.Kind switch { FixtureKind.Matrix => 0, FixtureKind.Mouse => 1, FixtureKind.Linear => 2, _ => 3 };
        // The single motherboard LED has no tile (user's choice); it still follows the theme.
        list.RemoveAll(x => x.F.Id.EndsWith(":LED_C"));
        foreach (var (f, label) in list.OrderBy(x => Order(x.F)))
        {
            var p = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
            string icon = f.Kind switch
            {
                FixtureKind.Matrix => "Keyboard24", FixtureKind.Mouse => "CursorClick24", FixtureKind.Single => "Lightbulb24",
                _ => f.Id.Contains("DRAM") ? "Memory16" : "WeatherSunny24",
            };
            var ic = Ui.Icon(icon, 24); ic.HorizontalAlignment = HorizontalAlignment.Center;
            p.Children.Add(ic);
            var t = Ui.Text(label, 12.5); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 5, 0, 0);
            string battery = f.Kind == FixtureKind.Matrix && f.Id == "orgb:ROG OMNI RECEIVER:Keyboard" && _host.Keyboard?.Info is { } ki ? " · " + L.Pct(ki.Battery)
                           : f.Kind == FixtureKind.Mouse && _host.Mouse?.Info is { } mi ? " · " + L.Pct(mi.Battery) : "";
            t.Text += battery;
            p.Children.Add(t);
            _devices.Children.Add(Ui.Tile(p, () => OpenDevice(f)));
        }
    }

    private void OpenDevice(Fixture f)
    {
        if (_open.TryGetValue(f.Id, out var w)) { w.Activate(); return; }
        w = new DeviceWindow(_host, f) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual };
        _open[f.Id] = w;
        w.Loaded += (_, _) =>
        {
            var a = SystemParameters.WorkArea;
            w.Left = Math.Max(a.Left, Left - w.ActualWidth - 10);
            w.Top = Math.Max(a.Top, Math.Min(Top, a.Bottom - w.ActualHeight - 12));
        };
        w.Closed += (_, _) => { _open.Remove(f.Id); BuildDevices(); };
        w.Show();
    }

    /// <summary>Opens every device window (developer aid: RGBlight.exe --editor --all).</summary>
    public void OpenAll()
    {
        foreach (var f in _host.Engine.AllFixtures.ToList()) OpenDevice(f);
    }

    private void OpenLayout()
    {
        if (_layout != null) { _layout.Activate(); return; }
        _layout = new LayoutWindow(_host) { Owner = this, WindowStartupLocation = WindowStartupLocation.CenterScreen };
        _layout.Closed += (_, _) => _layout = null;
        _layout.Show();
    }

    private void ShowStatus() => _status.Text = string.Join("   ·   ", _host.Engine.Backends.Select(b => $"{b.Name}: {b.Status}"));

    // ---- theme management ------------------------------------------------------------------------
    private string Unique(string s)
    {
        string n = s.Trim();
        for (int i = 2; _host.Config.Themes.Any(t => t.Name == n); i++) n = $"{s.Trim()} {i}";
        return n;
    }

    private void Add(Theme t) { lock (Engine.Sync) _host.Config.Themes.Add(t); _host.SetTheme(t.Name); }

    private void NewTheme()
    {
        if (Ui.Ask(this, L.T("Yeni tema"), Unique(L.T("Yeni tema"))) is string n)
            Add(new Theme { Name = Unique(n), Global = new EffectSpec { Colors = new List<string> { "#00A0FF" } } });
    }

    private void CopyTheme() { var c = Current; Add(c.Clone(Unique(c.Name + L.T(" kopya")))); }

    private void RenameTheme()
    {
        var c = Current;
        if (Ui.Ask(this, L.T("Yeniden adlandır"), c.Name) is not string n || n == c.Name) return;
        lock (Engine.Sync) { c.Name = Unique(n); _host.Config.ActiveTheme = c.Name; }
        _host.SetTheme(c.Name);
    }

    private async void DeleteTheme()
    {
        if (_host.Config.Themes.Count <= 1) return;
        var c = Current;
        var box = new Wpf.Ui.Controls.MessageBox { Title = L.T("Temayı sil"), Content = L.F("\"{0}\" teması silinsin mi?", c.Name), PrimaryButtonText = L.T("Sil"), CloseButtonText = L.T("Vazgeç") };
        if (await box.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary) return;
        lock (Engine.Sync) _host.Config.Themes.Remove(c);
        _host.SetTheme(_host.Config.Themes[0].Name);
    }
}

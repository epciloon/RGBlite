using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RGBlight.Core;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace RGBlight.UI;

public sealed class ThemeItem
{
    public Theme Theme { get; init; }
    public string Name => Theme.Name;
    public EffectSpec Global => Theme.Global;
}

public sealed class StatusItem
{
    public string Text { get; init; }
    public Brush Dot { get; init; }
}

public partial class MainWindow : FluentWindow
{
    private static readonly (FixtureShape Shape, string Label)[] Shapes =
    {
        (FixtureShape.Auto, "Otomatik"), (FixtureShape.Line, "Şerit"), (FixtureShape.Rings, "Fan halkaları"),
        (FixtureShape.Grid, "Izgara (klavye)"), (FixtureShape.Mouse, "Fare"), (FixtureShape.Single, "Tek nokta"),
    };

    private readonly AppHost _host;
    private readonly AppConfig _cfg;
    private readonly Engine _engine;
    private readonly SceneView _scene;
    private readonly EffectPanel _globalFx = new();
    private readonly EffectPanel _deviceFx = new();
    private readonly ObservableCollection<ThemeItem> _themes = new();
    private readonly ObservableCollection<StatusItem> _status = new();
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };
    private readonly DispatcherTimer _statusTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _loading;

    public MainWindow(AppHost host)
    {
        _host = host;
        _cfg = host.Config;
        _engine = host.Engine;
        InitializeComponent();
        Loaded += (_, _) => ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.Mica);

        _scene = new SceneView(_cfg, _engine);
        SceneHost.Child = _scene;
        GlobalFxHost.Content = _globalFx;
        DeviceFxHost.Content = _deviceFx;
        ThemeList.ItemsSource = _themes;
        StatusList.ItemsSource = _status;
        foreach (var s in Shapes) ShapeCombo.Items.Add(s.Label);
        for (int i = 1; i <= 8; i++) RingCombo.Items.Add(i.ToString());
        PaintSwatch.Background = MediaColors.Brush(_scene.PaintColor);

        WireEvents();
        LoadThemes();
        LoadFixture();
        RefreshStatus();
        _statusTimer.Start();
    }

    private void WireEvents()
    {
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); lock (Engine.Sync) _cfg.Save(); };
        _statusTimer.Tick += (_, _) => RefreshStatus();
        _host.ThemeSwitched += OnExternalThemeSwitch;
        _engine.FixturesChanged += OnFixturesChanged;
        Closed += (_, _) =>
        {
            _host.ThemeSwitched -= OnExternalThemeSwitch;
            _engine.FixturesChanged -= OnFixturesChanged;
            _statusTimer.Stop();
            _saveTimer.Stop();
            lock (Engine.Sync) _cfg.Save();
        };

        // themes
        ThemeList.SelectionChanged += (_, _) =>
        {
            if (_loading || ThemeList.SelectedItem is not ThemeItem item) return;
            lock (Engine.Sync) _cfg.ActiveTheme = item.Name;
            ThemeChanged(reloadUi: true);
        };
        NewThemeButton.Click += (_, _) => NewTheme();
        CopyThemeButton.Click += (_, _) => CopyTheme();
        RenameThemeButton.Click += (_, _) => RenameTheme();
        DeleteThemeButton.Click += (_, _) => DeleteTheme();
        BrightnessSlider.ValueChanged += (_, e) =>
        {
            BrightnessValue.Text = $"%{(int)e.NewValue}";
            if (_loading) return;
            lock (Engine.Sync) _cfg.CurrentTheme.Brightness = (int)e.NewValue;
            ThemeChanged();
        };
        PauseSwitch.IsChecked = _engine.Paused;
        PauseSwitch.Checked += (_, _) => { if (!_engine.Paused) _host.TogglePause(); };
        PauseSwitch.Unchecked += (_, _) => { if (_engine.Paused) _host.TogglePause(); };
        _globalFx.Changed += () => { ThemeChanged(); ThemeList.Items.Refresh(); };

        // scene tools
        RoutedEventHandler tool = (_, _) => _scene.Tool = ToolPaint.IsChecked == true ? SceneTool.Paint : ToolErase.IsChecked == true ? SceneTool.Erase : SceneTool.Move;
        ToolMove.Checked += tool; ToolPaint.Checked += tool; ToolErase.Checked += tool;
        PaintSwatch.MouseLeftButtonUp += (_, _) =>
        {
            var c = ColorPickerWindow.Pick(this, _scene.PaintColor, x => PaintSwatch.Background = MediaColors.Brush(x));
            _scene.PaintColor = c;
            PaintSwatch.Background = MediaColors.Brush(c);
            ToolPaint.IsChecked = true;
        };
        BrushSlider.ValueChanged += (_, e) => _scene.BrushRadius = (float)(e.NewValue / 10);
        ClearPaintButton.Click += (_, _) => { ClearPaintButton.ContextMenu.PlacementTarget = ClearPaintButton; ClearPaintButton.ContextMenu.IsOpen = true; };
        ClearSelectedPaint.Click += (_, _) => ClearPaint(selectedOnly: true);
        ClearAllPaint.Click += (_, _) => ClearPaint(selectedOnly: false);
        PageEffect.Checked += (_, _) => { EffectPage.Visibility = Visibility.Visible; DevicePage.Visibility = Visibility.Collapsed; };
        PageDevice.Checked += (_, _) => { EffectPage.Visibility = Visibility.Collapsed; DevicePage.Visibility = Visibility.Visible; };
        _scene.SelectionChanged += () => { LoadFixture(); if (_scene.SelectedId != null && _scene.Tool == SceneTool.Move) PageDevice.IsChecked = true; };
        _scene.LayoutEdited += () => { ScheduleSave(); LoadFixture(); };
        _scene.PaintEdited += ScheduleSave;

        // device inspector
        DeviceLabel.TextChanged += (_, _) => EditLayout(l => l.Label = string.IsNullOrWhiteSpace(DeviceLabel.Text) ? null : DeviceLabel.Text);
        ShapeCombo.SelectionChanged += (_, _) => { if (ShapeCombo.SelectedIndex >= 0) EditLayout(l => l.Shape = Shapes[ShapeCombo.SelectedIndex].Shape); UpdateRingVisibility(); };
        RingCombo.SelectionChanged += (_, _) => { if (RingCombo.SelectedIndex >= 0) EditLayout(l => l.RingCount = RingCombo.SelectedIndex + 1); };
        ReverseSwitch.Checked += (_, _) => EditLayout(l => l.Reverse = true);
        ReverseSwitch.Unchecked += (_, _) => EditLayout(l => l.Reverse = false);
        ApplyLedButton.Click += (_, _) => ApplyLedCount();
        FpsSlider.ValueChanged += (_, e) =>
        {
            FpsValue.Text = ((int)e.NewValue).ToString();
            if (_loading || SelectedFixture is not Fixture f) return;
            _host.OpenRgb.SetMaxFps(f, (int)e.NewValue);
            ScheduleSave();
        };
        OwnFxSwitch.Checked += (_, _) => SetOwnFx(true);
        OwnFxSwitch.Unchecked += (_, _) => SetOwnFx(false);
        _deviceFx.Changed += () => ThemeChanged();
    }

    // ---- themes ----------------------------------------------------------------------------------
    private void LoadThemes()
    {
        _loading = true;
        try
        {
            Theme cur;
            lock (Engine.Sync) cur = _cfg.CurrentTheme;
            _themes.Clear();
            foreach (var t in _cfg.Themes) _themes.Add(new ThemeItem { Theme = t });
            ThemeList.SelectedItem = _themes.FirstOrDefault(x => x.Theme == cur);
            BrightnessSlider.Value = Math.Clamp(cur.Brightness, 0, 100);
            BrightnessValue.Text = $"%{cur.Brightness}";
            _globalFx.Bind(cur.Global);
        }
        finally { _loading = false; }
    }

    private void OnExternalThemeSwitch() => Dispatcher.BeginInvoke(() => { LoadThemes(); LoadFixture(); });
    private void OnFixturesChanged() => Dispatcher.BeginInvoke(LoadFixture);

    private void ThemeChanged(bool reloadUi = false)
    {
        _engine.Invalidate();
        ScheduleSave();
        if (reloadUi) { LoadThemes(); LoadFixture(); }
    }

    private void NewTheme()
    {
        var name = Ask("Yeni tema", "Tema adı", UniqueName("Yeni tema"));
        if (name == null) return;
        lock (Engine.Sync)
        {
            var t = new Theme { Name = UniqueName(name), Global = new EffectSpec { Type = EffectType.Static, Colors = new List<string> { "#00A0FF" } } };
            _cfg.Themes.Add(t);
            _cfg.ActiveTheme = t.Name;
        }
        ThemeChanged(reloadUi: true);
    }

    private void CopyTheme()
    {
        lock (Engine.Sync)
        {
            var cur = _cfg.CurrentTheme;
            var copy = cur.Clone(UniqueName(cur.Name + " kopya"));
            _cfg.Themes.Add(copy);
            _cfg.ActiveTheme = copy.Name;
        }
        ThemeChanged(reloadUi: true);
    }

    private void RenameTheme()
    {
        string cur;
        lock (Engine.Sync) cur = _cfg.CurrentTheme.Name;
        var name = Ask("Yeniden adlandır", "Tema adı", cur);
        if (string.IsNullOrWhiteSpace(name) || name == cur) return;
        lock (Engine.Sync)
        {
            var t = _cfg.CurrentTheme;
            t.Name = UniqueName(name);
            _cfg.ActiveTheme = t.Name;
        }
        ThemeChanged(reloadUi: true);
    }

    private async void DeleteTheme()
    {
        if (_cfg.Themes.Count <= 1) return;
        string cur;
        lock (Engine.Sync) cur = _cfg.CurrentTheme.Name;
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Title = "Temayı sil", Content = $"\"{cur}\" teması silinsin mi?",
            PrimaryButtonText = "Sil", CloseButtonText = "Vazgeç",
        };
        if (await box.ShowDialogAsync() != Wpf.Ui.Controls.MessageBoxResult.Primary) return;
        lock (Engine.Sync)
        {
            _cfg.Themes.RemoveAll(t => t.Name == cur);
            _cfg.ActiveTheme = _cfg.Themes[0].Name;
        }
        ThemeChanged(reloadUi: true);
    }

    private string UniqueName(string baseName)
    {
        string n = baseName.Trim();
        for (int i = 2; _cfg.Themes.Any(t => t.Name == n); i++) n = $"{baseName.Trim()} {i}";
        return n;
    }

    /// <summary>Small modal text prompt in the app's style.</summary>
    private string Ask(string title, string label, string initial)
    {
        var box = new Wpf.Ui.Controls.TextBox { Text = initial, MinWidth = 280 };
        var ok = new Wpf.Ui.Controls.Button { Content = "Tamam", Appearance = ControlAppearance.Primary, IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Wpf.Ui.Controls.Button { Content = "Vazgeç", IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(20) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = label, Margin = new Thickness(0, 0, 0, 8), Opacity = 0.8 });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var dlg = new FluentWindow
        {
            Title = title, Owner = this, Content = panel, SizeToContent = SizeToContent.WidthAndHeight,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            ExtendsContentIntoTitleBar = true, WindowBackdropType = WindowBackdropType.Mica, ShowInTaskbar = false,
        };
        ok.Click += (_, _) => dlg.DialogResult = true;
        dlg.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }

    // ---- selected device -------------------------------------------------------------------------
    private Fixture SelectedFixture
    {
        get { lock (Engine.Sync) return _engine.AllFixtures.FirstOrDefault(f => f.Id == _scene.SelectedId); }
    }

    private void LoadFixture()
    {
        var f = SelectedFixture;
        _loading = true;
        try
        {
            DevicePanel.Visibility = f == null ? Visibility.Collapsed : Visibility.Visible;
            if (f == null)
            {
                DeviceTitle.Text = "Cihaz seçilmedi";
                DeviceSub.Text = "Ayarlarını görmek için sahnede bir cihaza tıklayın.";
                _deviceFx.Bind(null);
                return;
            }
            FixtureLayout l;
            FixtureTheme ft;
            lock (Engine.Sync)
            {
                l = _cfg.Layout[f.Id];
                ft = _cfg.CurrentTheme.For(f.Id);
            }
            DeviceTitle.Text = l.Label ?? f.Name;
            DeviceSub.Text = $"{f.Name} · {f.LedCount} LED";
            DeviceLabel.Text = l.Label ?? "";
            ShapeCombo.SelectedIndex = Math.Max(0, Array.FindIndex(Shapes, s => s.Shape == l.Shape));
            RingCombo.SelectedIndex = Math.Clamp(l.RingCount, 1, 8) - 1;
            ReverseSwitch.IsChecked = l.Reverse;
            LedRow.Visibility = f.Resizable ? Visibility.Visible : Visibility.Collapsed;
            LedCountBox.Text = f.LedCount.ToString();
            var fps = _host.OpenRgb.GetMaxFps(f);
            FpsRow.Visibility = fps.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (fps.HasValue) { FpsSlider.Value = fps.Value; FpsValue.Text = fps.Value.ToString(); }
            OwnFxSwitch.IsChecked = ft.UseOwnEffect;
            _deviceFx.Bind(ft.Effect);
            _deviceFx.Visibility = ft.UseOwnEffect ? Visibility.Visible : Visibility.Collapsed;
            UpdateRingVisibility();
        }
        finally { _loading = false; }
    }

    private void UpdateRingVisibility()
    {
        var shape = ShapeCombo.SelectedIndex >= 0 ? Shapes[ShapeCombo.SelectedIndex].Shape : FixtureShape.Auto;
        RingRow.Visibility = shape == FixtureShape.Rings ? Visibility.Visible : Visibility.Collapsed;
    }

    private void EditLayout(Action<FixtureLayout> edit)
    {
        if (_loading) return;
        var f = SelectedFixture;
        if (f == null) return;
        lock (Engine.Sync)
        {
            var l = _cfg.Layout[f.Id];
            edit(l);
            f.ComputePositions(l);
        }
        _engine.Invalidate();
        ScheduleSave();
    }

    private void SetOwnFx(bool on)
    {
        if (_loading || _scene.SelectedId == null) return;
        lock (Engine.Sync)
        {
            var ft = _cfg.CurrentTheme.For(_scene.SelectedId);
            ft.UseOwnEffect = on;
            // Start from the theme's effect the first time, so the device doesn't jump to plain white.
            if (on && ft.Effect.Type == EffectType.Static && ft.Effect.Colors.Count == 1 && ft.Effect.Colors[0] == "#FFFFFF")
                ft.Effect = _cfg.CurrentTheme.Global.Clone();
            _deviceFx.Bind(ft.Effect);
        }
        _deviceFx.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ThemeChanged();
    }

    private void ApplyLedCount()
    {
        var f = SelectedFixture;
        if (f == null || !f.Resizable || !int.TryParse(LedCountBox.Text, out int n)) return;
        n = Math.Clamp(n, 0, Math.Max(1, f.MaxLeds));
        if (n == f.LedCount) return;
        _host.OpenRgb.RequestResize(f, n);
        DeviceSub.Text = "LED sayısı uygulanıyor, OpenRGB yeniden başlatılıyor…";
    }

    private void ClearPaint(bool selectedOnly)
    {
        lock (Engine.Sync)
        {
            foreach (var kv in _cfg.CurrentTheme.Fixtures)
                if (!selectedOnly || kv.Key == _scene.SelectedId) kv.Value.Painted.Clear();
        }
        ThemeChanged();
    }

    private void RefreshStatus()
    {
        _status.Clear();
        foreach (var b in _engine.Backends)
        {
            bool ok = b.Status.StartsWith("Bağlı");
            _status.Add(new StatusItem
            {
                Text = $"{b.Name}: {b.Status}",
                Dot = new SolidColorBrush(ok ? Color.FromRgb(74, 222, 128) : Color.FromRgb(251, 191, 36)),
            });
        }
    }

    private void ScheduleSave() { _saveTimer.Stop(); _saveTimer.Start(); }
}

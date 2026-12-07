using System.Drawing.Drawing2D;
using RGBlight.Core;
using RGBlight.Devices;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace RGBlight.UI;

/// <summary>Owns config, engine, backends and the tray icon for the app's lifetime; opens the main window on demand.</summary>
public sealed class AppHost : IDisposable
{
    private readonly System.Windows.Application _app;
    public AppConfig Config { get; }
    public Engine Engine { get; }
    public OpenRgbBackend OpenRgb { get; }
    public KerisMouseBackend Mouse { get; }
    public ScopeKeyboardBackend Keyboard { get; }
    private readonly WF.NotifyIcon _tray;
    private readonly WF.ContextMenuStrip _menu = new() { Renderer = new DarkMenuRenderer(), ShowImageMargin = false };
    private MainWindow _window;

    /// <summary>Raised on the UI thread when the active theme changes from outside the window (tray).</summary>
    public event Action ThemeSwitched;

    public AppHost(System.Windows.Application app)
    {
        _app = app;
        Config = AppConfig.Load();
        OpenRgb = new OpenRgbBackend(Config);
        var backends = new List<ILightBackend> { OpenRgb };
        if (Config.DirectKeyboard)
        {
            var keyboard = Keyboard = new ScopeKeyboardBackend();
            backends.Add(keyboard);
            keyboard.Bindings = () =>
            {
                lock (Engine.Sync)
                    return Config.KeyBindings.Where(kv => int.TryParse(kv.Key, out _)).ToDictionary(kv => int.Parse(kv.Key), kv => kv.Value);
            };
            OpenRgb.FixturesChanged += keyboard.Release;
        }
        if (Config.EnableMouse) backends.Add(Mouse = new KerisMouseBackend());
        Engine = new Engine(Config, backends);

        _tray = new WF.NotifyIcon { Icon = MakeIcon(), Text = "RGBlight", Visible = true, ContextMenuStrip = _menu };
        _tray.MouseClick += (_, e) => { if (e.Button == WF.MouseButtons.Left) OpenWindow(); };
        _menu.Opening += (_, _) => BuildMenu();
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); lock (Engine.Sync) Config.Save(); };
        BuildMenu();
    }

    public void Start(bool openWindow)
    {
        Engine.Start();
        if (openWindow) OpenWindow();
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        _menu.Items.Add(new WF.ToolStripMenuItem("RGBlight") { Enabled = false, Font = new SD.Font("Segoe UI Semibold", 9.5f) });
        foreach (var b in Engine.Backends)
            _menu.Items.Add(new WF.ToolStripMenuItem($"{b.Name}: {b.Status}") { Enabled = false });
        _menu.Items.Add(new WF.ToolStripSeparator());

        string active;
        lock (Engine.Sync) active = Config.CurrentTheme.Name;
        foreach (var name in Config.Themes.Select(t => t.Name).ToList())
        {
            var item = new WF.ToolStripMenuItem((name == active ? "●  " : "     ") + name);
            item.Click += (_, _) => SetTheme(name);
            _menu.Items.Add(item);
        }
        _menu.Items.Add(new WF.ToolStripSeparator());
        _menu.Items.Add("Aç…", null, (_, _) => OpenWindow());
        bool task = Startup.TaskInstalled;
        var auto = new WF.ToolStripMenuItem((task && Config.AutoStart ? "✓  " : "     ") + (task ? "Windows ile başlat" : "Windows ile başlat (kurulmamış)")) { Enabled = task };
        auto.Click += (_, _) => { Config.AutoStart = !Config.AutoStart; Config.Save(); };
        _menu.Items.Add(auto);
        _menu.Items.Add(Engine.Paused ? "Efektleri sürdür" : "Efektleri duraklat", null, (_, _) => TogglePause());
        _menu.Items.Add(new WF.ToolStripSeparator());
        _menu.Items.Add("Çıkış", null, (_, _) => Exit());
    }

    private readonly System.Windows.Threading.DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(800) };

    /// <summary>Call after any edit: redraws the lights now and saves shortly after the last change.</summary>
    public void Touch()
    {
        Engine.Invalidate();
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    public void TogglePause()
    {
        Engine.Paused = !Engine.Paused;
        Engine.Invalidate();
    }

    public void SetTheme(string name)
    {
        lock (Engine.Sync) Config.ActiveTheme = name;
        Config.Save();
        Engine.Invalidate();
        ThemeSwitched?.Invoke();
    }

    public void OpenWindow()
    {
        if (_window == null)
        {
            _window = new MainWindow(this);
            _window.Closed += (_, _) => { _window = null; GC.Collect(); };
            _window.Show();
        }
        else
        {
            if (_window.WindowState == System.Windows.WindowState.Minimized) _window.WindowState = System.Windows.WindowState.Normal;
            _window.Activate();
        }
    }

    public void OpenAllDevices() => _window?.OpenAll();

    public void Exit()
    {
        _window?.Close();
        _app.Shutdown();
    }

    public void Dispose()
    {
        _tray.Visible = false;
        _tray.Dispose();
        Engine.Dispose();
        Config.Save();
    }

    /// <summary>Draws a small rainbow ring icon so we don't need an .ico file.</summary>
    private static SD.Icon MakeIcon()
    {
        using var bmp = new SD.Bitmap(32, 32);
        using (var g = SD.Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < 12; i++)
            {
                using var pen = new SD.Pen(Rgb.FromHsv(i / 12.0, 1, 1).ToColor(), 5f);
                g.DrawArc(pen, 4, 4, 24, 24, i * 30 - 90, 31);
            }
        }
        return SD.Icon.FromHandle(bmp.GetHicon());
    }

    /// <summary>Dark, flat tray menu that fits the Windows 11 look.</summary>
    private sealed class DarkMenuRenderer : WF.ToolStripProfessionalRenderer
    {
        private static readonly SD.Color Bg = SD.Color.FromArgb(32, 32, 36), Hover = SD.Color.FromArgb(58, 58, 66), Fg = SD.Color.FromArgb(235, 235, 240);
        public DarkMenuRenderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(WF.ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Fg : SD.Color.FromArgb(140, 140, 150);
            base.OnRenderItemText(e);
        }

        private sealed class Colors : WF.ProfessionalColorTable
        {
            public override SD.Color ToolStripDropDownBackground => Bg;
            public override SD.Color MenuBorder => SD.Color.FromArgb(60, 60, 68);
            public override SD.Color MenuItemBorder => Hover;
            public override SD.Color MenuItemSelected => Hover;
            public override SD.Color MenuItemSelectedGradientBegin => Hover;
            public override SD.Color MenuItemSelectedGradientEnd => Hover;
            public override SD.Color ImageMarginGradientBegin => Bg;
            public override SD.Color ImageMarginGradientMiddle => Bg;
            public override SD.Color ImageMarginGradientEnd => Bg;
            public override SD.Color SeparatorDark => SD.Color.FromArgb(60, 60, 68);
            public override SD.Color SeparatorLight => Bg;
        }
    }
}

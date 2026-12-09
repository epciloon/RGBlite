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

        _tray = new WF.NotifyIcon { Icon = Logo.TrayIcon(), Text = Logo.AppName, Visible = true, ContextMenuStrip = _menu };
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
        _menu.Items.Add(new WF.ToolStripMenuItem(Logo.AppName) { Enabled = false, Font = new SD.Font("Segoe UI Semibold", 9.5f) });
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
        _menu.Items.Add(L.T("Aç…"), null, (_, _) => OpenWindow());
        bool task = Startup.TaskInstalled;
        var auto = new WF.ToolStripMenuItem((task && Config.AutoStart ? "✓  " : "     ") + (task ? L.T("Windows ile başlat") : L.T("Windows ile başlat (kurulmamış)"))) { Enabled = task };
        auto.Click += (_, _) => { Config.AutoStart = !Config.AutoStart; Config.Save(); };
        _menu.Items.Add(auto);
        _menu.Items.Add(Engine.Paused ? L.T("Efektleri sürdür") : L.T("Efektleri duraklat"), null, (_, _) => TogglePause());
        // Always shown in both languages, so it can be found whatever the current one is.
        var lang = new WF.ToolStripMenuItem(L.English ? "Language / Dil" : "Dil / Language");
        foreach (var (code, text) in new[] { ("auto", L.T("Otomatik (Windows dili)")), ("tr", "Türkçe"), ("en", "English") })
        {
            var item = new WF.ToolStripMenuItem((Config.Language == code ? "●  " : "     ") + text);
            item.Click += (_, _) => SetLanguage(code);
            lang.DropDownItems.Add(item);
        }
        _menu.Items.Add(lang);
        _menu.Items.Add(new WF.ToolStripSeparator());
        _menu.Items.Add(L.T("Çıkış"), null, (_, _) => Exit());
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

    /// <summary>Saves the language and restarts the app (texts are chosen once at startup).</summary>
    private void SetLanguage(string code)
    {
        if (Config.Language == code) return;
        Config.Language = code;
        lock (Engine.Sync) Config.Save();
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, "--restart --editor") { UseShellExecute = false }); }
        catch (Exception ex) { Log.Error("Restart failed", ex); return; }
        Exit();
    }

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

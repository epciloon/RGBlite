using System.Drawing.Drawing2D;
using RGBlight.Core;
using RGBlight.Devices;

namespace RGBlight.UI;

/// <summary>Tray icon + menu. Owns config, engine and backends for the app's lifetime.</summary>
public sealed class TrayApp : ApplicationContext
{
    private readonly AppConfig _cfg;
    private readonly Engine _engine;
    private readonly OpenRgbBackend _openRgb;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private EditorForm _editor;

    public TrayApp(bool openEditor)
    {
        _cfg = AppConfig.Load();
        _openRgb = new OpenRgbBackend(_cfg);
        var backends = new List<ILightBackend> { _openRgb };
        if (_cfg.EnableMouse) backends.Add(new KerisMouseBackend());
        _engine = new Engine(_cfg, backends);

        _tray = new NotifyIcon
        {
            Icon = MakeIcon(),
            Text = "RGBlight",
            Visible = true,
            ContextMenuStrip = _menu,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) OpenEditor(); };
        _menu.Opening += (_, _) => BuildMenu();
        BuildMenu();

        _engine.Start();
        if (openEditor) OpenEditor();
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        var header = new ToolStripMenuItem("RGBlight") { Enabled = false };
        _menu.Items.Add(header);
        foreach (var b in _engine.Backends)
            _menu.Items.Add(new ToolStripMenuItem($"{b.Name}: {b.Status}") { Enabled = false });
        _menu.Items.Add(new ToolStripSeparator());

        string active;
        lock (Engine.Sync) active = _cfg.CurrentTheme.Name;
        foreach (var t in _cfg.Themes.ToList())
        {
            var name = t.Name;
            var item = new ToolStripMenuItem(name) { Checked = name == active };
            item.Click += (_, _) => SetTheme(name);
            _menu.Items.Add(item);
        }
        _menu.Items.Add(new ToolStripSeparator());

        _menu.Items.Add("Düzenleyici…", null, (_, _) => OpenEditor());
        var pause = new ToolStripMenuItem("Efektleri duraklat") { Checked = _engine.Paused };
        pause.Click += (_, _) => { _engine.Paused = !_engine.Paused; _engine.Invalidate(); };
        _menu.Items.Add(pause);
        var autostart = new ToolStripMenuItem("Windows ile başlat") { Checked = SafeStartupEnabled() };
        autostart.Click += (_, _) =>
        {
            try { Startup.Set(!Startup.IsEnabled); }
            catch (Exception ex) { Log.Error("Autostart toggle failed", ex); }
        };
        _menu.Items.Add(autostart);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Çıkış", null, (_, _) => ExitThread());
    }

    private static bool SafeStartupEnabled() { try { return Startup.IsEnabled; } catch { return false; } }

    public void SetTheme(string name)
    {
        lock (Engine.Sync) _cfg.ActiveTheme = name;
        _cfg.Save();
        _engine.Invalidate();
        _editor?.OnThemeChangedExternally();
    }

    private void OpenEditor()
    {
        if (_editor == null || _editor.IsDisposed)
        {
            _editor = new EditorForm(_cfg, _engine, _openRgb);
            _editor.Show();
        }
        else
        {
            if (_editor.WindowState == FormWindowState.Minimized) _editor.WindowState = FormWindowState.Normal;
            _editor.Activate();
        }
    }

    protected override void ExitThreadCore()
    {
        _editor?.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _engine.Dispose();
        _cfg.Save();
        base.ExitThreadCore();
    }

    /// <summary>Draws a small rainbow ring icon so we don't need an .ico file.</summary>
    private static Icon MakeIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = 0; i < 12; i++)
            {
                using var pen = new Pen(Rgb.FromHsv(i / 12.0, 1, 1).ToColor(), 5f);
                g.DrawArc(pen, 4, 4, 24, 24, i * 30 - 90, 31);
            }
        }
        return Icon.FromHandle(bmp.GetHicon());
    }
}

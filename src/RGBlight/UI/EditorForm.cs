using RGBlight.Core;
using RGBlight.Devices;

namespace RGBlight.UI;

/// <summary>Theme / layout / per-LED editor. Every change is applied live to the hardware.</summary>
public sealed class EditorForm : Form
{
    private readonly AppConfig _cfg;
    private readonly Engine _engine;
    private readonly OpenRgbBackend _openRgb;
    private readonly ScenePanel _scene;
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 800 };
    private readonly System.Windows.Forms.Timer _statusTimer = new() { Interval = 1000 };

    // theme
    private readonly ComboBox _themes = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190 };
    private readonly TrackBar _brightness = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, Width = 280 };
    private readonly EffectEditor _globalFx = new();

    // tools
    private readonly RadioButton _toolMove = new() { Text = "Taşı / boyutlandır", AutoSize = true, Checked = true };
    private readonly RadioButton _toolPaint = new() { Text = "Boya", AutoSize = true };
    private readonly RadioButton _toolErase = new() { Text = "Boyayı sil", AutoSize = true };
    private readonly Button _paintColor = new() { Width = 60, Height = 26, FlatStyle = FlatStyle.Flat, BackColor = System.Drawing.Color.Red };
    private readonly TrackBar _brush = new() { Minimum = 5, Maximum = 80, Value = 15, TickFrequency = 10, Width = 200 };

    // selected fixture
    private readonly GroupBox _fixtureBox = new() { Text = "Seçili cihaz", AutoSize = true, Width = 320 };
    private readonly Label _fixtureName = new() { AutoSize = true, MaximumSize = new Size(300, 0), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    private readonly TextBox _label = new() { Width = 200 };
    private readonly CheckBox _ownFx = new() { Text = "Bu cihaz kendi efektini kullansın", AutoSize = true };
    private readonly EffectEditor _fixtureFx = new();
    private readonly ComboBox _shape = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly NumericUpDown _rings = new() { Minimum = 1, Maximum = 12, Width = 60 };
    private readonly CheckBox _reverse = new() { Text = "LED sırasını ters çevir", AutoSize = true };
    private readonly NumericUpDown _ledCount = new() { Minimum = 0, Maximum = 1024, Width = 70 };
    private readonly Button _applyLeds = new() { Text = "LED sayısını uygula", AutoSize = true };
    private readonly Panel _ledRow = new() { AutoSize = true };
    private readonly Label _status = new() { AutoSize = true, MaximumSize = new Size(320, 0), ForeColor = System.Drawing.Color.DimGray };

    private static readonly (FixtureShape Shape, string Label)[] Shapes =
    {
        (FixtureShape.Auto, "Otomatik"), (FixtureShape.Line, "Şerit"), (FixtureShape.Rings, "Fan halkaları"),
        (FixtureShape.Grid, "Izgara"), (FixtureShape.Mouse, "Fare"), (FixtureShape.Single, "Tek nokta"),
    };

    private bool _loading;

    public EditorForm(AppConfig cfg, Engine engine, OpenRgbBackend openRgb)
    {
        _cfg = cfg;
        _engine = engine;
        _openRgb = openRgb;
        Text = "RGBlight — Düzenleyici";
        Size = new Size(1360, 820);
        MinimumSize = new Size(1000, 600);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9f);

        _scene = new ScenePanel(cfg, engine) { Dock = DockStyle.Fill };
        var side = BuildSidePanel();
        side.Dock = DockStyle.Right;
        side.Width = 350;
        Controls.Add(_scene);
        Controls.Add(side);

        _scene.SelectionChanged += LoadFixture;
        _scene.LayoutEdited += () => { ScheduleSave(); LoadFixture(); };
        _scene.PaintEdited += ScheduleSave;
        _engine.FixturesChanged += () => { if (IsHandleCreated) BeginInvoke(new Action(() => { LoadFixture(); _scene.Invalidate(); })); };

        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); lock (Engine.Sync) _cfg.Save(); };
        _statusTimer.Tick += (_, _) => _status.Text = string.Join(Environment.NewLine, _engine.Backends.Select(b => $"{b.Name}: {b.Status}"));
        _statusTimer.Start();

        LoadThemes();
        LoadFixture();
    }

    // ---------------------------------------------------------------------------------------
    private Control BuildSidePanel()
    {
        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(8) };

        // Theme
        var themeBox = Group("Tema");
        var themeButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new Size(310, 0) };
        themeButtons.Controls.Add(Btn("Yeni", NewTheme));
        themeButtons.Controls.Add(Btn("Kopyala", CopyTheme));
        themeButtons.Controls.Add(Btn("Yeniden adlandır", RenameTheme));
        themeButtons.Controls.Add(Btn("Sil", DeleteTheme));
        AddRows(themeBox, _themes, themeButtons, new Label { Text = "Parlaklık", AutoSize = true }, _brightness);
        _themes.SelectedIndexChanged += (_, _) =>
        {
            if (_loading || _themes.SelectedItem is not string name) return;
            lock (Engine.Sync) _cfg.ActiveTheme = name;
            ThemeChanged(reloadUi: true);
        };
        _brightness.ValueChanged += (_, _) =>
        {
            if (_loading) return;
            lock (Engine.Sync) _cfg.CurrentTheme.Brightness = _brightness.Value;
            ThemeChanged();
        };

        // Global effect
        var fxBox = Group("Genel efekt (tüm cihazlar)");
        AddRows(fxBox, _globalFx);
        _globalFx.Changed += () => ThemeChanged();

        // Tools
        var toolBox = Group("Araç");
        var colorRow = new FlowLayoutPanel { AutoSize = true };
        colorRow.Controls.Add(new Label { Text = "Boya rengi:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        colorRow.Controls.Add(_paintColor);
        AddRows(toolBox, _toolMove, _toolPaint, _toolErase, colorRow,
            new Label { Text = "Fırça boyutu", AutoSize = true }, _brush,
            Btn("Seçili cihazın boyasını temizle", () => ClearPaint(selectedOnly: true)),
            Btn("Tüm boyayı temizle", () => ClearPaint(selectedOnly: false)),
            new Label { Text = "İpucu: Boya modunda sağ tık da siler.", AutoSize = true, ForeColor = System.Drawing.Color.DimGray });
        EventHandler toolChanged = (_, _) => _scene.Tool = _toolPaint.Checked ? SceneTool.Paint : _toolErase.Checked ? SceneTool.Erase : SceneTool.Move;
        _toolMove.CheckedChanged += toolChanged; _toolPaint.CheckedChanged += toolChanged; _toolErase.CheckedChanged += toolChanged;
        _paintColor.Click += (_, _) =>
        {
            using var dlg = new ColorDialog { Color = _paintColor.BackColor, FullOpen = true };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            _paintColor.BackColor = dlg.Color;
            _scene.PaintColor = Rgb.FromColor(dlg.Color);
            _toolPaint.Checked = true;
        };
        _brush.ValueChanged += (_, _) => _scene.BrushRadius = _brush.Value / 10f;

        // Selected fixture
        foreach (var s in Shapes) _shape.Items.Add(s.Label);
        var ringRow = Row(new Label { Text = "Fan sayısı:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _rings);
        var shapeRow = Row(new Label { Text = "Yerleşim:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _shape);
        var labelRow = Row(new Label { Text = "Ad:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _label);
        var ledFlow = Row(new Label { Text = "LED sayısı:", AutoSize = true, Margin = new Padding(0, 6, 4, 0) }, _ledCount, _applyLeds);
        _ledRow.Controls.Add(ledFlow);
        AddRows(_fixtureBox, _fixtureName, labelRow, shapeRow, ringRow, _reverse, _ledRow, _ownFx, _fixtureFx);

        _label.TextChanged += (_, _) => EditLayout(l => l.Label = string.IsNullOrWhiteSpace(_label.Text) ? null : _label.Text);
        _shape.SelectedIndexChanged += (_, _) => EditLayout(l => l.Shape = Shapes[_shape.SelectedIndex].Shape);
        _rings.ValueChanged += (_, _) => EditLayout(l => l.RingCount = (int)_rings.Value);
        _reverse.CheckedChanged += (_, _) => EditLayout(l => l.Reverse = _reverse.Checked);
        _ownFx.CheckedChanged += (_, _) =>
        {
            if (_loading || _scene.SelectedId == null) return;
            lock (Engine.Sync)
            {
                var ft = _cfg.CurrentTheme.For(_scene.SelectedId);
                ft.UseOwnEffect = _ownFx.Checked;
                if (_ownFx.Checked && ft.Effect.Type == EffectType.Static && ft.Effect.Colors.Count == 1 && ft.Effect.Colors[0] == "#FFFFFF")
                    ft.Effect = _cfg.CurrentTheme.Global.Clone();
                _fixtureFx.Bind(ft.Effect);
            }
            _fixtureFx.Enabled = _ownFx.Checked;
            ThemeChanged();
        };
        _fixtureFx.Changed += () => ThemeChanged();
        _applyLeds.Click += (_, _) => ApplyLedCount();

        flow.Controls.AddRange(new Control[] { themeBox, fxBox, toolBox, _fixtureBox, _status });
        return flow;
    }

    private static GroupBox Group(string text) => new() { Text = text, AutoSize = true, Width = 320, Padding = new Padding(6) };
    private static FlowLayoutPanel Row(params Control[] cs) { var r = new FlowLayoutPanel { AutoSize = true, WrapContents = false }; r.Controls.AddRange(cs); return r; }
    private static Button Btn(string text, Action a) { var b = new Button { Text = text, AutoSize = true }; b.Click += (_, _) => a(); return b; }
    private static void AddRows(GroupBox box, params Control[] cs)
    {
        var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Dock = DockStyle.Fill };
        f.Controls.AddRange(cs);
        box.Controls.Add(f);
    }

    // ---- themes ---------------------------------------------------------------------------
    private void LoadThemes()
    {
        _loading = true;
        try
        {
            Theme cur;
            lock (Engine.Sync) cur = _cfg.CurrentTheme;
            _themes.Items.Clear();
            foreach (var t in _cfg.Themes) _themes.Items.Add(t.Name);
            _themes.SelectedItem = cur.Name;
            _brightness.Value = Math.Clamp(cur.Brightness, 0, 100);
            _globalFx.Bind(cur.Global);
        }
        finally { _loading = false; }
    }

    /// <summary>Called by the tray when the theme is switched from the menu.</summary>
    public void OnThemeChangedExternally() { if (!IsDisposed) { LoadThemes(); LoadFixture(); } }

    private void ThemeChanged(bool reloadUi = false)
    {
        _engine.Invalidate();
        ScheduleSave();
        if (reloadUi) { LoadThemes(); LoadFixture(); }
    }

    private void NewTheme()
    {
        var name = Prompt.Ask(this, "Yeni tema adı:", UniqueName("Yeni tema"));
        if (name == null) return;
        lock (Engine.Sync)
        {
            _cfg.Themes.Add(new Theme { Name = UniqueName(name), Global = new EffectSpec { Type = EffectType.Static, Colors = { } } });
            _cfg.Themes[^1].Global.Colors = new List<string> { "#00A0FF" };
            _cfg.ActiveTheme = _cfg.Themes[^1].Name;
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
        var name = Prompt.Ask(this, "Tema adı:", cur);
        if (string.IsNullOrWhiteSpace(name) || name == cur) return;
        lock (Engine.Sync)
        {
            var t = _cfg.CurrentTheme;
            t.Name = UniqueName(name);
            _cfg.ActiveTheme = t.Name;
        }
        ThemeChanged(reloadUi: true);
    }

    private void DeleteTheme()
    {
        if (_cfg.Themes.Count <= 1) return;
        string cur;
        lock (Engine.Sync) cur = _cfg.CurrentTheme.Name;
        if (MessageBox.Show(this, $"\"{cur}\" teması silinsin mi?", "RGBlight", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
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

    // ---- selected fixture -----------------------------------------------------------------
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
            _fixtureBox.Enabled = f != null;
            if (f == null)
            {
                _fixtureName.Text = "Sahnede bir cihaza tıklayın.";
                _fixtureFx.Bind(null);
                return;
            }
            FixtureLayout l;
            FixtureTheme ft;
            lock (Engine.Sync)
            {
                l = _cfg.Layout[f.Id];
                ft = _cfg.CurrentTheme.For(f.Id);
            }
            _fixtureName.Text = $"{f.Name}\n{f.LedCount} LED";
            _label.Text = l.Label ?? "";
            _shape.SelectedIndex = Math.Max(0, Array.FindIndex(Shapes, s => s.Shape == l.Shape));
            _rings.Value = Math.Clamp(l.RingCount, 1, 12);
            _reverse.Checked = l.Reverse;
            _ledRow.Visible = f.Resizable;
            _ledCount.Maximum = Math.Max(1, f.MaxLeds);
            _ledCount.Value = Math.Clamp(f.LedCount, 0, (int)_ledCount.Maximum);
            _ownFx.Checked = ft.UseOwnEffect;
            _fixtureFx.Bind(ft.Effect);
            _fixtureFx.Enabled = ft.UseOwnEffect;
        }
        finally { _loading = false; }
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

    private void ApplyLedCount()
    {
        var f = SelectedFixture;
        if (f == null || !f.Resizable) return;
        int n = (int)_ledCount.Value;
        if (n == f.LedCount) return;
        _openRgb.RequestResize(f, n);
        _status.Text = "LED sayısı uygulanıyor, OpenRGB yeniden başlatılıyor…";
    }

    private void ClearPaint(bool selectedOnly)
    {
        lock (Engine.Sync)
        {
            var theme = _cfg.CurrentTheme;
            foreach (var kv in theme.Fixtures)
                if (!selectedOnly || kv.Key == _scene.SelectedId) kv.Value.Painted.Clear();
        }
        ThemeChanged();
    }

    private void ScheduleSave() { _saveTimer.Stop(); _saveTimer.Start(); }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _saveTimer.Stop();
        _statusTimer.Stop();
        lock (Engine.Sync) _cfg.Save();
        base.OnFormClosed(e);
    }
}

/// <summary>Minimal text input dialog.</summary>
internal static class Prompt
{
    public static string Ask(IWin32Window owner, string question, string initial)
    {
        using var f = new Form { Text = "RGBlight", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false, ClientSize = new Size(320, 110), Font = new Font("Segoe UI", 9f) };
        var lbl = new Label { Text = question, Left = 12, Top = 12, AutoSize = true };
        var box = new TextBox { Left = 12, Top = 36, Width = 296, Text = initial };
        var ok = new Button { Text = "Tamam", DialogResult = DialogResult.OK, Left = 152, Top = 72, Width = 75 };
        var cancel = new Button { Text = "İptal", DialogResult = DialogResult.Cancel, Left = 233, Top = 72, Width = 75 };
        f.Controls.AddRange(new Control[] { lbl, box, ok, cancel });
        f.AcceptButton = ok; f.CancelButton = cancel;
        return f.ShowDialog(owner) == DialogResult.OK && !string.IsNullOrWhiteSpace(box.Text) ? box.Text.Trim() : null;
    }
}

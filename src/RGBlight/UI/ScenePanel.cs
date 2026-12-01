using System.Drawing.Drawing2D;
using RGBlight.Core;

namespace RGBlight.UI;

public enum SceneTool { Move, Paint, Erase }

/// <summary>
/// Live 2-D view of all fixtures. Move tool: drag a block to move it, drag its bottom-right corner to resize.
/// Paint/Erase tools: brush colors onto individual LEDs of the active theme.
/// </summary>
public sealed class ScenePanel : Control
{
    public const float SceneW = 100f, SceneH = 60f;

    private readonly AppConfig _cfg;
    private readonly Engine _engine;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 33 };

    public SceneTool Tool { get; set; } = SceneTool.Move;
    public Rgb PaintColor { get; set; } = new(255, 0, 0);
    /// <summary>Brush radius in scene units.</summary>
    public float BrushRadius { get; set; } = 1.5f;
    public string SelectedId { get; private set; }

    public event Action SelectionChanged;
    public event Action LayoutEdited;   // fired when a drag ends
    public event Action PaintEdited;

    private enum Drag { None, Move, Resize, Paint }
    private Drag _drag;
    private PointF _dragStart;
    private FixtureLayout _dragLayout;
    private (double X, double Y, double W, double H) _dragOrig;
    private PointF _cursor;

    public ScenePanel(AppConfig cfg, Engine engine)
    {
        _cfg = cfg;
        _engine = engine;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = System.Drawing.Color.FromArgb(18, 18, 22);
        _timer.Tick += (_, _) => Invalidate();
        _timer.Start();
    }

    public void Select(string id)
    {
        SelectedId = id;
        SelectionChanged?.Invoke();
        Invalidate();
    }

    // ---- coordinate transform -------------------------------------------------------------
    private float Zoom => Math.Min((Width - 20) / SceneW, (Height - 20) / SceneH);
    private PointF Origin => new((Width - SceneW * Zoom) / 2, (Height - SceneH * Zoom) / 2);
    private PointF ToScreen(float x, float y) { var o = Origin; return new PointF(o.X + x * Zoom, o.Y + y * Zoom); }
    private PointF ToScene(Point p) { var o = Origin; return new PointF((p.X - o.X) / Zoom, (p.Y - o.Y) / Zoom); }

    private List<(Fixture F, FixtureLayout L, Rgb[] C, HashSet<int> Painted)> Snapshot()
    {
        var list = new List<(Fixture, FixtureLayout, Rgb[], HashSet<int>)>();
        lock (Engine.Sync)
        {
            var theme = _cfg.CurrentTheme;
            foreach (var f in _engine.AllFixtures)
            {
                if (!_cfg.Layout.TryGetValue(f.Id, out var l) || l.Hidden) continue;
                var painted = theme.Fixtures.TryGetValue(f.Id, out var ft) ? new HashSet<int>(ft.Painted.Keys) : new HashSet<int>();
                list.Add((f, l, f.Colors == null ? Array.Empty<Rgb>() : (Rgb[])f.Colors.Clone(), painted));
            }
        }
        return list;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float s = Zoom;

        // scene background
        var o = Origin;
        using (var bg = new SolidBrush(System.Drawing.Color.FromArgb(26, 26, 32)))
            g.FillRectangle(bg, o.X, o.Y, SceneW * s, SceneH * s);
        using (var gridPen = new Pen(System.Drawing.Color.FromArgb(34, 34, 42)))
            for (int x = 10; x < SceneW; x += 10) { var a = ToScreen(x, 0); g.DrawLine(gridPen, a.X, a.Y, a.X, a.Y + SceneH * s); }

        using var font = new Font("Segoe UI", 8.5f);
        using var labelBrush = new SolidBrush(System.Drawing.Color.FromArgb(170, 170, 185));
        foreach (var (f, l, colors, painted) in Snapshot())
        {
            var p = ToScreen((float)l.X, (float)l.Y);
            var rect = new RectangleF(p.X, p.Y, (float)l.W * s, (float)l.H * s);
            bool sel = f.Id == SelectedId;
            using (var fill = new SolidBrush(System.Drawing.Color.FromArgb(sel ? 50 : 34, 255, 255, 255)))
                g.FillRectangle(fill, rect);
            using (var border = new Pen(sel ? System.Drawing.Color.FromArgb(120, 170, 255) : System.Drawing.Color.FromArgb(60, 60, 72), sel ? 2f : 1f))
                g.DrawRectangle(border, rect.X, rect.Y, rect.Width, rect.Height);
            g.DrawString(l.Label ?? f.Name, font, labelBrush, rect.X, rect.Y - 15);
            if (sel && Tool == SceneTool.Move)
                g.FillRectangle(Brushes.White, rect.Right - 5, rect.Bottom - 5, 7, 7);

            // LEDs
            int n = Math.Min(f.Positions.Length, colors.Length);
            float r = LedRadius(f, l, s);
            for (int i = 0; i < n; i++)
            {
                var c = colors[i];
                var lp = ToScreen(f.Positions[i].X, f.Positions[i].Y);
                // dim LEDs are drawn as a faint outline so the layout stays visible
                using var b = new SolidBrush(c.ToColor());
                g.FillEllipse(b, lp.X - r, lp.Y - r, 2 * r, 2 * r);
                if (painted.Contains(i))
                    g.DrawEllipse(Pens.White, lp.X - r - 1, lp.Y - r - 1, 2 * r + 2, 2 * r + 2);
                else if (c.R + c.G + c.B < 40)
                    using (var dim = new Pen(System.Drawing.Color.FromArgb(70, 70, 80))) g.DrawEllipse(dim, lp.X - r, lp.Y - r, 2 * r, 2 * r);
            }
            if (f.LedCount == 0)
                g.DrawString("LED sayÄ±sÄ± ayarlanmamÄ±ÅŸ", font, Brushes.Orange, rect.X + 3, rect.Y + 3);
        }

        // brush preview
        if (Tool != SceneTool.Move && ClientRectangle.Contains(PointToClient(Cursor.Position)))
        {
            var c = ToScreen(_cursor.X, _cursor.Y);
            float br = BrushRadius * s;
            using var pen = new Pen(Tool == SceneTool.Erase ? System.Drawing.Color.Gray : PaintColor.ToColor(), 1.5f) { DashStyle = DashStyle.Dash };
            g.DrawEllipse(pen, c.X - br, c.Y - br, 2 * br, 2 * br);
        }
    }

    private static float LedRadius(Fixture f, FixtureLayout l, float s)
    {
        if (f.LedCount <= 0) return 3;
        double area = l.W * l.H / f.LedCount;               // scene unitsÂ² per LED
        float r = (float)(Math.Sqrt(area) * 0.38 * s);
        return Math.Clamp(r, 2f, 12f);
    }

    // ---- mouse interaction ----------------------------------------------------------------
    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        var sp = ToScene(e.Location);
        _cursor = sp;
        if (Tool == SceneTool.Move)
        {
            var hit = HitFixture(sp);
            Select(hit?.Id);
            if (hit == null) return;
            _dragLayout = _cfg.Layout[hit.Id];
            _dragOrig = (_dragLayout.X, _dragLayout.Y, _dragLayout.W, _dragLayout.H);
            _dragStart = sp;
            bool corner = Math.Abs(sp.X - (_dragLayout.X + _dragLayout.W)) < 2 && Math.Abs(sp.Y - (_dragLayout.Y + _dragLayout.H)) < 2;
            _drag = corner ? Drag.Resize : Drag.Move;
        }
        else
        {
            _drag = Drag.Paint;
            var hit = HitFixture(sp);
            if (hit != null && hit.Id != SelectedId) Select(hit.Id);
            PaintAt(sp, e.Button == MouseButtons.Right || Tool == SceneTool.Erase);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var sp = ToScene(e.Location);
        _cursor = sp;
        if (_drag == Drag.Paint) { PaintAt(sp, e.Button == MouseButtons.Right || Tool == SceneTool.Erase); return; }
        if (_drag is Drag.Move or Drag.Resize && _dragLayout != null)
        {
            float dx = sp.X - _dragStart.X, dy = sp.Y - _dragStart.Y;
            lock (Engine.Sync)
            {
                if (_drag == Drag.Move)
                {
                    _dragLayout.X = Math.Clamp(Math.Round(_dragOrig.X + dx, 1), -5, SceneW - 1);
                    _dragLayout.Y = Math.Clamp(Math.Round(_dragOrig.Y + dy, 1), -5, SceneH - 1);
                }
                else
                {
                    _dragLayout.W = Math.Max(2, Math.Round(_dragOrig.W + dx, 1));
                    _dragLayout.H = Math.Max(2, Math.Round(_dragOrig.H + dy, 1));
                }
                var f = _engine.AllFixtures.FirstOrDefault(x => x.Id == SelectedId);
                f?.ComputePositions(_dragLayout);
            }
            _engine.Invalidate();
        }
        else
        {
            Cursor = Tool != SceneTool.Move ? Cursors.Cross : HitFixture(sp) != null ? Cursors.SizeAll : Cursors.Default;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var was = _drag;
        _drag = Drag.None;
        _dragLayout = null;
        if (was is Drag.Move or Drag.Resize) LayoutEdited?.Invoke();
        if (was == Drag.Paint) PaintEdited?.Invoke();
    }

    private Fixture HitFixture(PointF sp)
    {
        lock (Engine.Sync)
        {
            return _engine.AllFixtures.LastOrDefault(f =>
                _cfg.Layout.TryGetValue(f.Id, out var l) && !l.Hidden &&
                sp.X >= l.X - 1 && sp.X <= l.X + l.W + 1 && sp.Y >= l.Y - 1 && sp.Y <= l.Y + l.H + 1);
        }
    }

    private void PaintAt(PointF sp, bool erase)
    {
        bool changed = false;
        lock (Engine.Sync)
        {
            var theme = _cfg.CurrentTheme;
            float r2 = BrushRadius * BrushRadius;
            foreach (var f in _engine.AllFixtures)
            {
                if (_cfg.Layout.TryGetValue(f.Id, out var l) && l.Hidden) continue;
                for (int i = 0; i < f.Positions.Length; i++)
                {
                    float dx = f.Positions[i].X - sp.X, dy = f.Positions[i].Y - sp.Y;
                    if (dx * dx + dy * dy > r2) continue;
                    var ft = theme.For(f.Id);
                    if (erase) changed |= ft.Painted.Remove(i);
                    else
                    {
                        string hex = PaintColor.ToHex();
                        if (!ft.Painted.TryGetValue(i, out var old) || old != hex) { ft.Painted[i] = hex; changed = true; }
                    }
                }
            }
        }
        if (changed) _engine.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}


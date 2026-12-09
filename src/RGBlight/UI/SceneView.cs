using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using RGBlight.Core;
using PointF = System.Drawing.PointF;

namespace RGBlight.UI;

public enum SceneTool { Move, Paint, Erase }

/// <summary>
/// Live 2-D view of every fixture with glowing LEDs. Move tool: drag a block to move it, drag its
/// bottom-right handle to resize. Paint/Erase tools: brush colors onto individual LEDs of the active theme.
/// </summary>
public sealed class SceneView : FrameworkElement
{
    public const float SceneW = 100f, SceneH = 60f;
    private static readonly Stopwatch Clock = Stopwatch.StartNew();

    private readonly AppConfig _cfg;
    private readonly Engine _engine;
    private long _lastFrame;

    public SceneTool Tool { get; set; } = SceneTool.Move;
    public Rgb PaintColor { get; set; } = new(255, 0, 80);
    public float BrushRadius { get; set; } = 1.5f;
    public string SelectedId { get; private set; }

    public event Action SelectionChanged;
    public event Action LayoutEdited;
    public event Action PaintEdited;

    private enum Drag { None, Move, Resize, Paint }
    private Drag _drag;
    private PointF _dragStart, _cursor;
    private bool _cursorInside;
    private FixtureLayout _dragLayout;
    private (double X, double Y, double W, double H) _dragOrig;

    private static readonly Brush SceneBg = Frozen(new SolidColorBrush(Color.FromRgb(20, 20, 26)));
    private static readonly Pen GridPen = FrozenPen(Color.FromArgb(18, 255, 255, 255), 1);
    private static readonly Brush BlockFill = Frozen(new SolidColorBrush(Color.FromArgb(14, 255, 255, 255)));
    private static readonly Brush BlockFillSel = Frozen(new SolidColorBrush(Color.FromArgb(28, 120, 170, 255)));
    private static readonly Pen BlockPen = FrozenPen(Color.FromArgb(40, 255, 255, 255), 1);
    private static readonly Pen BlockPenSel = FrozenPen(Color.FromRgb(96, 165, 250), 1.6);
    private static readonly Brush LabelBrush = Frozen(new SolidColorBrush(Color.FromArgb(170, 230, 230, 240)));
    private static readonly Brush OffLed = Frozen(new SolidColorBrush(Color.FromRgb(46, 46, 54)));
    private static readonly Pen PaintedPen = FrozenPen(Color.FromArgb(220, 255, 255, 255), 1.2);
    private static readonly Typeface Font = new("Segoe UI Variable Text, Segoe UI");

    public SceneView(AppConfig cfg, Engine engine)
    {
        _cfg = cfg;
        _engine = engine;
        Focusable = true;
        ClipToBounds = true;
        Loaded += (_, _) => CompositionTarget.Rendering += OnFrame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    private static T Frozen<T>(T f) where T : Freezable { f.Freeze(); return f; }
    private static Pen FrozenPen(Color c, double w) => Frozen(new Pen(Frozen(new SolidColorBrush(c)), w));

    private void OnFrame(object sender, EventArgs e)
    {
        long now = Clock.ElapsedMilliseconds;
        if (now - _lastFrame < 33 || !IsVisible) return;
        _lastFrame = now;
        InvalidateVisual();
    }

    public void Select(string id)
    {
        SelectedId = id;
        SelectionChanged?.Invoke();
        InvalidateVisual();
    }

    // ---- coordinates --------------------------------------------------------------------------
    private double Zoom => Math.Max(0.1, Math.Min((ActualWidth - 32) / SceneW, (ActualHeight - 32) / SceneH));
    private Point Origin => new((ActualWidth - SceneW * Zoom) / 2, (ActualHeight - SceneH * Zoom) / 2);
    private Point ToScreen(double x, double y) { var o = Origin; return new Point(o.X + x * Zoom, o.Y + y * Zoom); }
    private PointF ToScene(Point p) { var o = Origin; return new PointF((float)((p.X - o.X) / Zoom), (float)((p.Y - o.Y) / Zoom)); }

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

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double z = Zoom;
        var o = Origin;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); // hit-testable background
        dc.DrawRoundedRectangle(SceneBg, null, new Rect(o.X, o.Y, SceneW * z, SceneH * z), 10, 10);
        for (int gx = 10; gx < SceneW; gx += 10) dc.DrawLine(GridPen, ToScreen(gx, 0), ToScreen(gx, SceneH));
        for (int gy = 10; gy < SceneH; gy += 10) dc.DrawLine(GridPen, ToScreen(0, gy), ToScreen(SceneW, gy));

        foreach (var (f, l, colors, painted) in Snapshot())
        {
            var p = ToScreen(l.X, l.Y);
            var rect = new Rect(p.X, p.Y, Math.Max(1, l.W * z), Math.Max(1, l.H * z));
            bool sel = f.Id == SelectedId;
            dc.DrawRoundedRectangle(sel ? BlockFillSel : BlockFill, sel ? BlockPenSel : BlockPen, rect, 6, 6);

            var label = new FormattedText(l.Label ?? f.Name, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, LabelBrush, dpi);
            dc.DrawText(label, new Point(rect.X + 2, rect.Y - 16));
            if (sel && Tool == SceneTool.Move)
                dc.DrawRoundedRectangle(Brushes.White, null, new Rect(rect.Right - 5, rect.Bottom - 5, 9, 9), 2, 2);

            int n = Math.Min(f.Positions.Length, colors.Length);
            double r = LedRadius(f, l, z);
            for (int i = 0; i < n; i++)
            {
                var c = colors[i];
                var lp = ToScreen(f.Positions[i].X, f.Positions[i].Y);
                bool lit = c.R + c.G + c.B >= 30;
                if (lit)
                {
                    var glow = new RadialGradientBrush(Color.FromArgb(120, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
                    glow.Freeze();
                    dc.DrawEllipse(glow, null, lp, r * 2.6, r * 2.6);
                }
                dc.DrawEllipse(lit ? MediaColors.Brush(c) : OffLed, painted.Contains(i) ? PaintedPen : null, lp, r, r);
            }
            if (f.LedCount == 0)
            {
                var warn = new FormattedText(L.T("LED sayısı ayarlanmamış"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 11, Brushes.Orange, dpi);
                dc.DrawText(warn, new Point(rect.X + 4, rect.Y + 4));
            }
        }

        if (Tool != SceneTool.Move && _cursorInside)
        {
            var c = ToScreen(_cursor.X, _cursor.Y);
            var pen = new Pen(Tool == SceneTool.Erase ? Brushes.Gray : MediaColors.Brush(PaintColor), 1.5) { DashStyle = DashStyles.Dash };
            dc.DrawEllipse(null, pen, c, BrushRadius * z, BrushRadius * z);
        }
    }

    private static double LedRadius(Fixture f, FixtureLayout l, double z)
    {
        if (f.LedCount <= 0) return 3;
        double area = l.W * l.H / f.LedCount;
        return Math.Clamp(Math.Sqrt(area) * 0.34 * z, 2.5, 11);
    }

    // ---- interaction --------------------------------------------------------------------------
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var sp = ToScene(e.GetPosition(this));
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
            PaintAt(sp, e.ChangedButton == MouseButton.Right || Tool == SceneTool.Erase);
        }
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var sp = ToScene(e.GetPosition(this));
        _cursor = sp;
        _cursorInside = true;
        if (_drag == Drag.Paint) { PaintAt(sp, e.RightButton == MouseButtonState.Pressed || Tool == SceneTool.Erase); return; }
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
                    _dragLayout.W = Math.Max(1.5, Math.Round(_dragOrig.W + dx, 1));
                    _dragLayout.H = Math.Max(1.5, Math.Round(_dragOrig.H + dy, 1));
                }
                _engine.AllFixtures.FirstOrDefault(x => x.Id == SelectedId)?.ComputePositions(_dragLayout);
            }
            _engine.Invalidate();
        }
        else
        {
            Cursor = Tool != SceneTool.Move ? Cursors.Cross : HitFixture(sp) != null ? Cursors.SizeAll : Cursors.Arrow;
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e) { _cursorInside = false; }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        var was = _drag;
        _drag = Drag.None;
        _dragLayout = null;
        ReleaseMouseCapture();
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
            string hex = PaintColor.ToHex();
            foreach (var f in _engine.AllFixtures)
            {
                if (_cfg.Layout.TryGetValue(f.Id, out var l) && l.Hidden) continue;
                for (int i = 0; i < f.Positions.Length; i++)
                {
                    float dx = f.Positions[i].X - sp.X, dy = f.Positions[i].Y - sp.Y;
                    if (dx * dx + dy * dy > r2) continue;
                    var ft = theme.For(f.Id);
                    if (erase) changed |= ft.Painted.Remove(i);
                    else if (!ft.Painted.TryGetValue(i, out var old) || old != hex) { ft.Painted[i] = hex; changed = true; }
                }
            }
        }
        if (changed) _engine.Invalidate();
    }
}

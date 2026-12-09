using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using RGBlight.Core;

namespace RGBlight.UI;

/// <summary>
/// Drawing of one device with live colors: real key layout for the keyboard, an outline for the mouse,
/// rings for fans, dots for everything else. Click or drag paints, right button erases.
/// </summary>
public sealed class DevicePreview : FrameworkElement
{
    private sealed record Part(Geometry Shape, int[] Leds, string Label, Point Center);

    private readonly AppHost _host;
    private readonly string _id;
    private List<Part> _parts = new();
    private Geometry _outline;
    private Size _builtFor;
    private int _builtLeds = -1, _builtRings = -1;
    private long _last;
    private Part _hover;

    public Rgb PaintColor { get; set; } = new(255, 0, 0);

    /// <summary>Key-binding mode: a click picks a key (<see cref="KeyPicked"/>, LED number) instead of painting.</summary>
    public bool AssignMode { get; set; }
    public int SelectedLed { get; set; } = -1;
    public event Action<int> KeyPicked;
    /// <summary>Marks keys that have a binding (by LED number).</summary>
    public Func<int, bool> IsBound;

    private static readonly Typeface Font = new("Segoe UI");
    private static readonly Brush KeyFill = Freeze(new SolidColorBrush(Color.FromRgb(30, 30, 33)));
    private static readonly Pen OutlinePen = Freeze(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(235, 235, 240))), 2.2));
    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    public DevicePreview(AppHost host, string fixtureId)
    {
        _host = host;
        _id = fixtureId;
        Cursor = Cursors.Hand;
        Loaded += (_, _) => CompositionTarget.Rendering += OnFrame;
        Unloaded += (_, _) => CompositionTarget.Rendering -= OnFrame;
    }

    private void OnFrame(object s, EventArgs e)
    {
        if (Environment.TickCount64 - _last < 45 || !IsVisible) return;
        _last = Environment.TickCount64;
        InvalidateVisual();
    }

    private Fixture Fixture => _host.Engine.AllFixtures.FirstOrDefault(f => f.Id == _id);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        Rgb[] colors; Fixture f; int rings; HashSet<int> painted;
        lock (Engine.Sync)
        {
            f = Fixture;
            if (f?.Colors == null) return;
            colors = (Rgb[])f.Colors.Clone();
            rings = _host.Config.Layout.TryGetValue(_id, out var l) && l.Shape == FixtureShape.Rings ? l.RingCount : 0;
            painted = _host.Config.CurrentTheme.Fixtures.TryGetValue(_id, out var ft) ? new HashSet<int>(ft.Painted.Keys) : new HashSet<int>();
        }
        if (_builtFor != RenderSize || _builtLeds != colors.Length || _builtRings != rings) Build(f, rings);

        bool keys = KeyboardLayout.For(f) != null;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Label(string s, Brush b) => new(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, Font, 12, b, dpi);
        if (_outline != null) dc.DrawGeometry(KeyFill, OutlinePen, _outline);
        foreach (var p in _parts)
        {
            int led = p.Leds[p.Leds.Length / 2];
            if (led >= colors.Length) continue;
            var c = colors[led];
            bool lit = c.R + c.G + c.B >= 30, hot = ReferenceEquals(p, _hover);
            var brush = MediaColors.Brush(lit ? c : new Rgb(62, 62, 68));
            if (keys)
            {
                bool selected = AssignMode && p.Leds.Contains(SelectedLed);
                dc.DrawGeometry(KeyFill, new Pen(selected ? Brushes.White : brush, selected ? 3.4 : hot ? 3.2 : 1.8), p.Shape);
                if (IsBound != null && IsBound(p.Leds[0]))
                {
                    var bb = p.Shape.Bounds;
                    var tri = new StreamGeometry();
                    using (var g = tri.Open()) { g.BeginFigure(new Point(bb.Left + 2, bb.Bottom - 2), true, true); g.LineTo(new Point(bb.Left + 12, bb.Bottom - 2), true, false); g.LineTo(new Point(bb.Left + 2, bb.Bottom - 12), true, false); }
                    tri.Freeze();
                    dc.DrawGeometry(Ui.Accent, null, tri);
                }
                var t = Label(p.Label, Brushes.White);
                dc.DrawText(t, new Point(p.Center.X - t.Width / 2, p.Center.Y - t.Height / 2));
                if (painted.Contains(led)) dc.DrawEllipse(Brushes.White, null, new Point(p.Shape.Bounds.Right - 6, p.Shape.Bounds.Top + 6), 1.8, 1.8);
                continue;
            }
            if (lit)
            {
                var glow = new RadialGradientBrush(Color.FromArgb(110, c.R, c.G, c.B), Color.FromArgb(0, c.R, c.G, c.B));
                dc.DrawEllipse(glow, null, p.Center, p.Shape.Bounds.Width, p.Shape.Bounds.Height);
            }
            dc.DrawGeometry(brush, hot || painted.Contains(led) ? new Pen(Brushes.White, hot ? 2 : 1.2) : null, p.Shape);
            if (p.Label != null)
            {
                var t = Label(p.Label, Brushes.LightGray);
                dc.DrawText(t, new Point(RenderSize.Width / 2 + RenderSize.Height * 0.32, p.Center.Y - t.Height / 2));
            }
        }
    }

    private void Build(Fixture f, int rings)
    {
        _builtFor = RenderSize; _builtLeds = f.LedCount; _builtRings = rings;
        _parts = new(); _outline = null; _hover = null;
        double w = RenderSize.Width, h = RenderSize.Height;
        if (w < 10 || h < 10) return;

        if (KeyboardLayout.For(f) is { } keyDefs)
        {
            double u = Math.Min(w / KeyboardLayout.Width, h / KeyboardLayout.Height);
            double ox = (w - u * KeyboardLayout.Width) / 2, oy = (h - u * KeyboardLayout.Height) / 2;
            foreach (var k in keyDefs)
            {
                var r = new Rect(ox + k.X * u + 2, oy + k.Y * u + 2, k.W * u - 4, k.H * u - 4);
                Geometry g = k.Leds[0] == 17 ? new EllipseGeometry(r) : new RectangleGeometry(r, 3, 3);
                _parts.Add(new Part(Freeze(g), k.Leds, L.T(k.Label), new Point(r.X + r.Width / 2, r.Y + r.Height / 2)));
            }
            return;
        }
        if (f.Kind == FixtureKind.Mouse) { BuildMouse(w, h); return; }

        int n = f.LedCount;
        void Dot(double cx, double cy, double r, int led) => _parts.Add(new Part(Freeze(new EllipseGeometry(new Point(cx, cy), r, r)), new[] { led }, null, new Point(cx, cy)));
        if (rings <= 0)
        {
            for (int i = 0; i < n; i++) Dot(w * (i + 0.5) / n, h / 2, Math.Clamp(w / n * 0.3, 5, 18), i);
            return;
        }
        double cell = Math.Min(w / rings, h), start = w / 2 - cell * rings / 2;
        int next = 0;
        for (int ring = 0; ring < rings; ring++)
        {
            int count = ring == rings - 1 ? n - next : n / rings;
            for (int k = 0; k < count; k++, next++)
            {
                double a = -Math.PI / 2 + 2 * Math.PI * k / Math.Max(1, count);
                Dot(start + cell * (ring + 0.5) + cell * 0.34 * Math.Cos(a), h / 2 + cell * 0.34 * Math.Sin(a), cell * 0.075, next);
            }
        }
    }

    private void BuildMouse(double w, double h)
    {
        double mh = h * 0.94, mw = mh * 0.54, x = w / 2 - mw / 2, y = (h - mh) / 2;
        Point P(double px, double py) => new(x + px * mw, y + py * mh);
        var body = new StreamGeometry();
        using (var c = body.Open())
        {
            c.BeginFigure(P(0.5, 0), true, true);
            c.BezierTo(P(0.78, 0), P(0.95, 0.03), P(0.95, 0.16), true, true);
            c.BezierTo(P(0.96, 0.30), P(0.91, 0.40), P(0.93, 0.50), true, true);
            c.BezierTo(P(0.95, 0.62), P(1.02, 0.68), P(0.97, 0.82), true, true);
            c.BezierTo(P(0.90, 0.96), P(0.72, 1), P(0.5, 1), true, true);
            c.BezierTo(P(0.28, 1), P(0.10, 0.96), P(0.03, 0.82), true, true);
            c.BezierTo(P(-0.02, 0.68), P(0.05, 0.62), P(0.07, 0.50), true, true);
            c.BezierTo(P(0.09, 0.40), P(0.04, 0.30), P(0.05, 0.16), true, true);
            c.BezierTo(P(0.05, 0.03), P(0.22, 0), P(0.5, 0), true, true);
        }
        var lines = new StreamGeometry();
        using (var c = lines.Open())
        {
            c.BeginFigure(P(0.5, 0), false, false); c.LineTo(P(0.5, 0.38), true, false);
            c.BeginFigure(P(0.07, 0.42), false, false); c.BezierTo(P(0.3, 0.36), P(0.7, 0.36), P(0.93, 0.42), true, false);
        }
        var group = new GeometryGroup { FillRule = FillRule.Nonzero };
        group.Children.Add(body); group.Children.Add(lines);
        _outline = Freeze(group);
        void Add(Rect r, double rad, int led, string label) =>
            _parts.Add(new Part(Freeze(new RectangleGeometry(r, rad, rad)), new[] { led }, label, new Point(r.X + r.Width / 2, r.Y + r.Height / 2)));
        Add(new Rect(P(0.44, 0.09), P(0.56, 0.25)), 6, 1, L.T("Tekerlek"));
        Add(new Rect(P(0.38, 0.62), P(0.62, 0.75)), mw * 0.12, 0, "Logo");
        Add(new Rect(P(0.24, 0.925), P(0.76, 0.96)), 5, 2, L.T("Alt ışık"));
    }

    // ---- painting --------------------------------------------------------------------------------
    private Part Hit(Point p) => _parts.FirstOrDefault(x => x.Shape.Bounds.Contains(p))
        ?? _parts.FirstOrDefault(x => { var b = x.Shape.Bounds; b.Inflate(5, 5); return b.Contains(p); });

    private void Apply(Point p, bool erase)
    {
        var part = Hit(p);
        if (part == null) return;
        lock (Engine.Sync)
        {
            var painted = _host.Config.CurrentTheme.For(_id).Painted;
            foreach (int led in part.Leds) { if (erase) painted.Remove(led); else painted[led] = PaintColor.ToHex(); }
        }
        _host.Touch();
    }

    public void FillAll()
    {
        lock (Engine.Sync)
        {
            var painted = _host.Config.CurrentTheme.For(_id).Painted;
            for (int i = 0; i < (Fixture?.LedCount ?? 0); i++) painted[i] = PaintColor.ToHex();
        }
        _host.Touch();
    }

    public void ClearAll()
    {
        lock (Engine.Sync) _host.Config.CurrentTheme.For(_id).Painted.Clear();
        _host.Touch();
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        if (AssignMode)
        {
            if (Hit(e.GetPosition(this)) is { } part) { SelectedLed = part.Leds[0]; KeyPicked?.Invoke(part.Leds[0]); InvalidateVisual(); }
            return;
        }
        CaptureMouse();
        Apply(e.GetPosition(this), e.ChangedButton == MouseButton.Right);
    }
    protected override void OnMouseUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnMouseLeave(MouseEventArgs e) => _hover = null;
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var p = e.GetPosition(this);
        _hover = Hit(p);
        if (IsMouseCaptured) Apply(p, e.RightButton == MouseButtonState.Pressed);
    }
}

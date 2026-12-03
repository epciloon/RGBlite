using System.Drawing;

namespace RGBlight.Core;

public enum FixtureKind { Single, Linear, Matrix, Mouse }

/// <summary>
/// A group of LEDs that is placed in the scene as one block: an OpenRGB zone (fan header, keyboard, GPU…)
/// or our own Keris mouse. The engine writes <see cref="Colors"/>; the owning backend sends them to hardware.
/// </summary>
public class Fixture
{
    public string Id { get; init; }
    public string Name { get; init; }
    public FixtureKind Kind { get; init; }
    public int LedCount { get; init; }
    public string[] LedNames { get; init; }
    /// <summary>For matrix zones: [row, col] → LED index, or -1 for empty cells. May be null.</summary>
    public int[,] Matrix { get; init; }
    /// <summary>True when the LED count can be changed (ARGB headers).</summary>
    public bool Resizable { get; init; }
    public int MaxLeds { get; init; }

    /// <summary>Back-reference for the backend (e.g. OpenRGB device + zone index).</summary>
    public object Tag { get; init; }

    /// <summary>Current frame, written by the engine under <see cref="Engine.Sync"/>.</summary>
    public Rgb[] Colors { get; set; }

    /// <summary>Slowly moving color state of the screen effect (r, g, b per LED).</summary>
    public double[] Smooth;

    /// <summary>LED positions in scene units, computed from the layout.</summary>
    public PointF[] Positions { get; set; } = Array.Empty<PointF>();

    public Fixture() { }

    private int? _seed;
    /// <summary>Stable (across runs) number derived from the id, used to randomise per-LED effects.</summary>
    public int Seed => _seed ??= StableHash(Id);

    private static int StableHash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in s ?? "") { h ^= ch; h *= 16777619; }
            return (int)h;
        }
    }

    public FixtureShape DefaultShape => Kind switch
    {
        FixtureKind.Single => FixtureShape.Single,
        FixtureKind.Matrix => FixtureShape.Grid,
        FixtureKind.Mouse => FixtureShape.Mouse,
        _ => FixtureShape.Line,
    };

    /// <summary>Recomputes <see cref="Positions"/> from the fixture's rectangle and shape.</summary>
    public void ComputePositions(FixtureLayout l)
    {
        var shape = l.Shape == FixtureShape.Auto ? DefaultShape : l.Shape;
        var pts = new PointF[LedCount];
        float x = (float)l.X, y = (float)l.Y, w = (float)l.W, h = (float)l.H;
        int n = LedCount;
        if (n == 0) { Positions = pts; return; }

        switch (shape)
        {
            case FixtureShape.Single:
                for (int i = 0; i < n; i++) pts[i] = new PointF(x + w / 2, y + h / 2);
                break;

            case FixtureShape.Mouse:
                // Keris zones: 0 logo, 1 scroll wheel, 2 underglow
                var rel = new[] { new PointF(0.5f, 0.6f), new PointF(0.5f, 0.2f), new PointF(0.5f, 0.92f) };
                for (int i = 0; i < n; i++) { var r = rel[Math.Min(i, rel.Length - 1)]; pts[i] = new PointF(x + w * r.X, y + h * r.Y); }
                break;

            case FixtureShape.Grid:
                if (KeyboardLayout.For(this) is { } keys)
                {
                    for (int i = 0; i < n; i++) pts[i] = new PointF(x + w / 2, y + h / 2);
                    foreach (var k in keys)
                        for (int j = 0; j < k.Leds.Length; j++)
                            pts[k.Leds[j]] = new PointF((float)(x + w * (k.X + k.W * (j + 0.5) / k.Leds.Length) / KeyboardLayout.Width),
                                                        (float)(y + h * (k.Y + k.H / 2) / KeyboardLayout.Height));
                }
                else if (Matrix != null)
                {
                    int rows = Matrix.GetLength(0), cols = Matrix.GetLength(1);
                    for (int i = 0; i < n; i++) pts[i] = new PointF(x + w / 2, y + h / 2);
                    for (int r = 0; r < rows; r++)
                        for (int c = 0; c < cols; c++)
                        {
                            int idx = Matrix[r, c];
                            if (idx >= 0 && idx < n) pts[idx] = new PointF(x + w * (c + 0.5f) / cols, y + h * (r + 0.5f) / rows);
                        }
                }
                else
                {
                    // No matrix map from the device: approximate a keyboard-like grid.
                    int rows = n > 60 ? 6 : Math.Max(1, (int)Math.Round(Math.Sqrt(n / 3.0)));
                    int cols = (int)Math.Ceiling(n / (double)rows);
                    for (int i = 0; i < n; i++)
                        pts[i] = new PointF(x + w * (i % cols + 0.5f) / cols, y + h * (i / cols + 0.5f) / rows);
                }
                break;

            case FixtureShape.Rings:
            {
                int rings = Math.Clamp(l.RingCount, 1, Math.Max(1, n));
                bool vertical = h >= w;
                int per = n / rings;
                int led = 0;
                for (int ring = 0; ring < rings; ring++)
                {
                    int count = ring == rings - 1 ? n - led : per;
                    float cx, cy, rad;
                    if (vertical) { float cell = h / rings; cx = x + w / 2; cy = y + cell * (ring + 0.5f); rad = Math.Min(w, cell) * 0.4f; }
                    else { float cell = w / rings; cx = x + cell * (ring + 0.5f); cy = y + h / 2; rad = Math.Min(h, cell) * 0.4f; }
                    for (int k = 0; k < count; k++, led++)
                    {
                        double a = -Math.PI / 2 + 2 * Math.PI * k / Math.Max(1, count);
                        pts[led] = new PointF(cx + rad * (float)Math.Cos(a), cy + rad * (float)Math.Sin(a));
                    }
                }
                break;
            }

            default: // Line along the longer axis
                for (int i = 0; i < n; i++)
                {
                    float t = n == 1 ? 0.5f : (i + 0.5f) / n;
                    pts[i] = w >= h ? new PointF(x + w * t, y + h / 2) : new PointF(x + w / 2, y + h * t);
                }
                break;
        }

        if (l.Reverse) Array.Reverse(pts);
        Positions = pts;
    }
}

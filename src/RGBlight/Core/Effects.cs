namespace RGBlight.Core;

/// <summary>
/// Pure functions that turn an effect + time + scene position into a color.
/// Positions are in scene units (scene is 100 × 60, y grows downwards); waves travel along
/// <see cref="EffectSpec.Angle"/>, so with the default layout (case left, keyboard middle, mouse right)
/// moving effects flow from the case to the keyboard to the mouse.
/// Effects that need randomness (stars, rain…) derive it from the per-LED <c>seed</c>, so they stay
/// stateless and every device renders consistently frame to frame.
/// </summary>
public static class Effects
{
    public const double SceneWidth = 100.0, SceneHeight = 60.0;
    private static readonly Rgb NightSky = new(0, 3, 14);

    /// <param name="seed">Stable per-LED number for effects that need randomness (stars, rain…).</param>
    public static Rgb Render(EffectSpec e, double t, float x, float y, int seed = 0)
    {
        var colors = e.Colors.Count > 0 ? e.Colors : new List<string> { "#FFFFFF" };
        double speed = Math.Max(0.05, e.Speed);
        switch (e.Type)
        {
            case EffectType.Off:
                return Rgb.Black;

            case EffectType.Static:
                return Rgb.FromHex(colors[0]);

            case EffectType.Breathing:
            {
                // One breath every 4 s at speed 1; cycles through the palette breath by breath.
                double phase = t * speed / 4.0;
                int idx = (int)Math.Floor(phase) % colors.Count;
                double level = 0.5 - 0.5 * Math.Cos(2 * Math.PI * Frac(phase));
                return Rgb.FromHex(colors[idx]).Scale(level * level * 0.98 + 0.02);
            }

            case EffectType.Spectrum:
                return Rgb.FromHsv(t * speed / 10.0, 1, 1);

            case EffectType.RainbowWave:
                return Rgb.FromHsv(Project(e, x, y) * e.Scale - t * speed / 4.0, 1, 1);

            case EffectType.GradientFlow:
                return Gradient(colors, Project(e, x, y) * e.Scale - t * speed / 4.0, cyclic: true);

            case EffectType.StarryNight: return StarryNight(e, colors, speed, t, seed);
            case EffectType.Comet: return Comet(e, colors, speed, t, Project(e, x, y));
            case EffectType.FlashDash: return FlashDash(colors, speed, t, Project(e, x, y));
            case EffectType.Yoyo: return Yoyo(e, colors, speed, t, Project(e, x, y));
            case EffectType.Strobe:
            {
                double phase = t * speed * 2;                       // 2 flashes per second at speed 1
                int k = (int)Math.Floor(phase);
                return Frac(phase) < 0.22 ? Palette(colors, k) : Rgb.Black;
            }
            case EffectType.Rain: return Rain(e, colors, speed, t, x, y);
            case EffectType.Ripple:
            {
                double dx = x - SceneWidth / 2, dy = y - SceneHeight / 2;
                double v = Math.Sqrt(dx * dx + dy * dy) / SceneWidth * e.Scale * 4 - t * speed * 0.6;
                double band = Math.Pow(0.5 - 0.5 * Math.Cos(2 * Math.PI * Frac(v)), 1.6);
                return Palette(colors, (int)Math.Floor(v)).Scale(band * 0.97 + 0.03);
            }
            case EffectType.Fire: return Fire(colors, speed, t, x, y);
            case EffectType.Aurora:
            {
                double n1 = Noise(x * 0.05 + t * 0.12 * speed, y * 0.09, t * 0.05 * speed);
                double n2 = Noise(x * 0.025 - t * 0.06 * speed, y * 0.04 + 17.3, 3.7 + t * 0.02 * speed);
                double band = SmoothStep(0.3, 0.75, n1);
                return Gradient(colors, n2 * 1.4 - 0.2, cyclic: false).Scale(0.08 + 0.92 * band);
            }
            case EffectType.RotatingRainbow:
            {
                double a = Math.Atan2(y - SceneHeight / 2, x - SceneWidth / 2) / (2 * Math.PI);
                return Rgb.FromHsv(a * Math.Max(1, Math.Round(e.Scale)) + t * speed * 0.2, 1, 1);
            }
            case EffectType.Screen: // previews only; the engine renders this with RenderScreen
            {
                if (!ScreenSampler.Shared.HasPicture) return Rgb.FromHsv(x / 140, 0.75, 0.8);
                var (pr, pg, pb) = ScreenSampler.Shared.Sample(x / SceneWidth, y / SceneHeight, 0.06);
                return Vivid(pr, pg, pb, e.Density, e.Scale);
            }
            case EffectType.Heartbeat:
            {
                double u = Frac(t * speed / 1.2);
                double b = Math.Exp(-Sq((u - 0.08) / 0.045)) + 0.6 * Math.Exp(-Sq((u - 0.30) / 0.06));
                return Rgb.FromHex(colors[0]).Scale(0.04 + 0.96 * Math.Min(1, b));
            }
        }
        return Rgb.Black;
    }

    /// <summary>Screen colors for a whole device. The keyboard shows the lower half of the picture across its full width;
    /// everything else looks at the part of the screen it stands next to. <paramref name="dt"/> in seconds.</summary>
    public static void RenderScreen(EffectSpec e, Fixture f, FixtureLayout l, double dt)
    {
        ScreenSampler.Shared.Request();
        if (f.Smooth == null || f.Smooth.Length != f.LedCount * 3) f.Smooth = new double[f.LedCount * 3];
        double k = 1 - Math.Exp(-dt * Math.Max(0.1, e.Speed) / 0.15);
        double radius = 0.02 + 0.18 * Math.Clamp(e.Size, 0, 1);
        for (int i = 0; i < f.LedCount && i < f.Positions.Length; i++)
        {
            var p = f.Positions[i];
            double u = p.X / SceneWidth, v = p.Y / SceneHeight;
            if (f.Kind == FixtureKind.Matrix && l != null) { u = (p.X - l.X) / l.W; v = 0.5 + 0.5 * (p.Y - l.Y) / l.H; }
            var (r, g, b) = ScreenSampler.Shared.Sample(u, v, radius);
            f.Smooth[i * 3] += (r - f.Smooth[i * 3]) * k;
            f.Smooth[i * 3 + 1] += (g - f.Smooth[i * 3 + 1]) * k;
            f.Smooth[i * 3 + 2] += (b - f.Smooth[i * 3 + 2]) * k;
            f.Colors[i] = Vivid(f.Smooth[i * 3], f.Smooth[i * 3 + 1], f.Smooth[i * 3 + 2], e.Density, e.Scale);
        }
    }

    /// <summary>Averaging washes colors out and LEDs look paler than a screen: push saturation up, then lift the
    /// brightest channel along a soft curve. All channels are scaled together, so colors get brighter without
    /// turning white, and black stays black.</summary>
    private static Rgb Vivid(double r, double g, double b, double amount, double gain)
    {
        double lum = 0.299 * r + 0.587 * g + 0.114 * b, s = 1 + 2.4 * Math.Clamp(amount, 0, 1);
        double C(double c) => Math.Pow(Math.Clamp((lum + (c - lum) * s) / 255, 0, 1), 1.3);
        double cr = C(r), cg = C(g), cb = C(b), max = Math.Max(cr, Math.Max(cg, cb));
        if (max < 0.002) return Rgb.Black;
        double k = 255 * (1 - Math.Pow(1 - max, 1.8 * Math.Clamp(gain, 0.2, 5))) / max;
        return new Rgb((byte)Math.Round(cr * k), (byte)Math.Round(cg * k), (byte)Math.Round(cb * k));
    }

    // ---- effects with more logic ----------------------------------------------------------------

    /// <summary>Night sky: every LED is a star that lights up at random moments and fades out again.</summary>
    private static Rgb StarryNight(EffectSpec e, List<string> colors, double speed, double t, int seed)
    {
        double cycleLen = (2.0 + 3.0 * Hash(seed, 1)) / speed;          // each star has its own rhythm
        double tt = t + Hash(seed, 2) * cycleLen * 13;
        int cycle = (int)Math.Floor(tt / cycleLen);
        double ph = tt / cycleLen - cycle;
        if (Hash(seed, cycle, 3) >= Math.Clamp(e.Density, 0.02, 1)) return NightSky;
        double len = 0.25 + 0.65 * Math.Clamp(e.Size, 0, 1);            // fraction of the cycle the star is lit
        if (ph > len) return NightSky;
        double tw = Math.Sin(Math.PI * ph / len);
        var star = Palette(colors, (int)(Hash(seed, cycle, 4) * colors.Count));
        return Rgb.Lerp(NightSky, star, tw * tw);
    }

    /// <summary>Shooting stars: bright heads with fading tails crossing the scene along the flow direction.</summary>
    private static Rgb Comet(EffectSpec e, List<string> colors, double speed, double t, double p)
    {
        int count = 1 + (int)Math.Round(Math.Clamp(e.Density, 0, 1) * 3);
        double period = 3.0 / speed, tail = 0.06 + 0.45 * Math.Clamp(e.Size, 0, 1);
        double best = 0; int bestK = 0;
        for (int k = 0; k < count; k++)
        {
            double head = Frac(t / period + (double)k / count) * (1 + tail + 0.1) - 0.05;
            double d = head - p, b = 0;
            if (d >= 0 && d < tail) b = Math.Pow(1 - d / tail, 2.2);
            else if (d < 0 && d > -0.02) b = (1 + d / 0.02) * 0.7;      // soft glow just ahead of the head
            if (b > best) { best = b; bestK = k; }
        }
        return Palette(colors, bestK).Scale(best);
    }

    /// <summary>Two quick flashes of the whole scene, then a fast dash sweeping across; color changes each round.</summary>
    private static Rgb FlashDash(List<string> colors, double speed, double t, double p)
    {
        double period = 2.4 / speed;
        int round = (int)Math.Floor(t / period);
        double u = t / period - round;
        var c = Palette(colors, round);
        if (u < 0.05 || (u >= 0.10 && u < 0.15)) return c;
        if (u < 0.2) return Rgb.Black;
        double head = (u - 0.2) / 0.65 * 1.35 - 0.05, tail = 0.25, d = head - p;
        return d >= 0 && d < tail ? c.Scale(Math.Pow(1 - d / tail, 2)) : Rgb.Black;
    }

    /// <summary>A soft glowing band that swings back and forth like a yo-yo.</summary>
    private static Rgb Yoyo(EffectSpec e, List<string> colors, double speed, double t, double p)
    {
        double pos = 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * speed / 3.0);
        double width = 0.04 + 0.3 * Math.Clamp(e.Size, 0, 1);
        double b = Math.Exp(-Sq((p - pos) / width));
        var bg = colors.Count > 1 ? Rgb.FromHex(colors[1]).Scale(0.25) : Rgb.Black;
        return Rgb.Lerp(bg, Rgb.FromHex(colors[0]), b);
    }

    /// <summary>Drops falling from top to bottom in narrow columns, each column on its own timing.</summary>
    private static Rgb Rain(EffectSpec e, List<string> colors, double speed, double t, float x, float y)
    {
        int col = (int)Math.Floor(x / 2.5);
        double fall = (1.2 + 0.8 * Hash(col, 5)) / speed;                // seconds to cross the scene
        double period = fall * (1.2 + (1 - Math.Clamp(e.Density, 0, 1)) * 4);
        double tt = t + Hash(col, 6) * period * 7;
        int k = (int)Math.Floor(tt / period);
        double u = (tt - k * period) / fall;
        double tailLen = 4 + 18 * Math.Clamp(e.Size, 0, 1);
        double headY = u * (SceneHeight + tailLen) - 2;
        double d = headY - y;
        if (d < 0 || d >= tailLen) return Rgb.Black;
        return Palette(colors, (int)(Hash(col, k, 7) * colors.Count)).Scale(Math.Pow(1 - d / tailLen, 2));
    }

    /// <summary>Flickering flames: hotter (brighter, yellower) near the bottom of the scene.</summary>
    private static Rgb Fire(List<string> colors, double speed, double t, float x, float y)
    {
        double n = Noise(x * 0.13, y * 0.13 + t * speed * 1.6, t * 0.7 * speed);
        double n2 = Noise(x * 0.31 + 9.1, y * 0.31 + t * speed * 2.7, t * 1.3 * speed);
        double heat = (0.65 * n + 0.35 * n2) * (0.55 + 0.6 * (y / SceneHeight));
        heat = Math.Clamp(heat * 1.5 - 0.2, 0, 1);
        // black → colors[0] → colors[1] → …
        var ramp = new List<string> { "#000000" };
        ramp.AddRange(colors);
        return Gradient(ramp, heat, cyclic: false);
    }

    // ---- helpers --------------------------------------------------------------------------------

    /// <summary>Position projected onto the flow direction, normalised by scene width.</summary>
    private static double Project(EffectSpec e, float x, float y)
    {
        double a = e.Angle * Math.PI / 180.0;
        return (x * Math.Cos(a) + y * Math.Sin(a)) / SceneWidth;
    }

    private static Rgb Palette(List<string> colors, int i)
    {
        int n = colors.Count;
        return Rgb.FromHex(colors[((i % n) + n) % n]);
    }

    /// <summary>Smooth interpolation through the color list at position p (cyclic wraps last→first).</summary>
    private static Rgb Gradient(List<string> colors, double p, bool cyclic)
    {
        int n = colors.Count;
        if (n == 1) return Rgb.FromHex(colors[0]);
        double pos;
        if (cyclic) pos = Frac(p) * n;
        else pos = Math.Clamp(p, 0, 0.9999) * (n - 1);
        int i0 = (int)Math.Floor(pos) % n, i1 = cyclic ? (i0 + 1) % n : Math.Min(i0 + 1, n - 1);
        double f = pos - Math.Floor(pos);
        f = f * f * (3 - 2 * f);
        return Rgb.Lerp(Rgb.FromHex(colors[i0]), Rgb.FromHex(colors[i1]), f);
    }

    private static double Frac(double v) => v - Math.Floor(v);
    private static double Sq(double v) => v * v;
    private static double SmoothStep(double a, double b, double v) { double x = Math.Clamp((v - a) / (b - a), 0, 1); return x * x * (3 - 2 * x); }

    /// <summary>Deterministic hash → [0,1).</summary>
    private static double Hash(int a, int b = 0, int c = 0)
    {
        unchecked
        {
            uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2246822519u + 3266489917u;
            h = (h ^ (h >> 15)) * 2246822519u;
            h = (h ^ (h >> 13)) * 3266489917u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216.0;
        }
    }

    /// <summary>Smooth 3-D value noise in [0,1].</summary>
    private static double Noise(double x, double y, double z)
    {
        int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y), zi = (int)Math.Floor(z);
        double xf = x - xi, yf = y - yi, zf = z - zi;
        double u = xf * xf * (3 - 2 * xf), v = yf * yf * (3 - 2 * yf), w = zf * zf * (3 - 2 * zf);
        double L(int dx, int dy, int dz) => Hash(xi + dx, yi + dy * 7919, zi + dz * 104729);
        double x00 = Lerp(L(0, 0, 0), L(1, 0, 0), u), x10 = Lerp(L(0, 1, 0), L(1, 1, 0), u);
        double x01 = Lerp(L(0, 0, 1), L(1, 0, 1), u), x11 = Lerp(L(0, 1, 1), L(1, 1, 1), u);
        return Lerp(Lerp(x00, x10, v), Lerp(x01, x11, v), w);
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

using System.Globalization;

namespace RGBlight.Core;

public readonly record struct Rgb(byte R, byte G, byte B)
{
    public static readonly Rgb Black = new(0, 0, 0);

    public static Rgb FromHex(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return Black;
        hex = hex.Trim().TrimStart('#');
        if (hex.Length != 6 || !uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v)) return Black;
        return new Rgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
    }

    public string ToHex() => $"#{R:X2}{G:X2}{B:X2}";

    public System.Drawing.Color ToColor() => System.Drawing.Color.FromArgb(R, G, B);
    public static Rgb FromColor(System.Drawing.Color c) => new(c.R, c.G, c.B);

    public Rgb Scale(double f)
    {
        f = Math.Clamp(f, 0, 1);
        return new Rgb((byte)Math.Round(R * f), (byte)Math.Round(G * f), (byte)Math.Round(B * f));
    }

    public static Rgb Lerp(Rgb a, Rgb b, double t)
    {
        t = Math.Clamp(t, 0, 1);
        return new Rgb((byte)Math.Round(a.R + (b.R - a.R) * t),
                       (byte)Math.Round(a.G + (b.G - a.G) * t),
                       (byte)Math.Round(a.B + (b.B - a.B) * t));
    }

    /// <summary>h in [0,1), s and v in [0,1].</summary>
    public static Rgb FromHsv(double h, double s, double v)
    {
        h = h - Math.Floor(h);
        double c = v * s, x = c * (1 - Math.Abs(h * 6 % 2 - 1)), m = v - c;
        (double r, double g, double b) = (int)(h * 6) switch
        {
            0 => (c, x, 0.0), 1 => (x, c, 0.0), 2 => (0.0, c, x),
            3 => (0.0, x, c), 4 => (x, 0.0, c), _ => (c, 0.0, x),
        };
        return new Rgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }
}

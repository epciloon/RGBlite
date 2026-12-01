namespace RGBlight.Core;

/// <summary>
/// Pure functions that turn an effect + time + scene position into a color.
/// Positions are in scene units (scene is 100 wide); waves travel along <see cref="EffectSpec.Angle"/>,
/// so with the default layout (case left, keyboard middle, mouse right) the color flows
/// from the case to the keyboard to the mouse.
/// </summary>
public static class Effects
{
    public const double SceneWidth = 100.0;

    public static Rgb Render(EffectSpec e, double t, float x, float y)
    {
        var colors = e.Colors.Count > 0 ? e.Colors : new List<string> { "#FFFFFF" };
        switch (e.Type)
        {
            case EffectType.Off:
                return Rgb.Black;

            case EffectType.Static:
                return Rgb.FromHex(colors[0]);

            case EffectType.Breathing:
            {
                // One breath every 4 s at speed 1; cycles through the palette breath by breath.
                double phase = t * e.Speed / 4.0;
                int idx = (int)Math.Floor(phase) % colors.Count;
                double level = 0.5 - 0.5 * Math.Cos(2 * Math.PI * (phase - Math.Floor(phase)));
                return Rgb.FromHex(colors[idx]).Scale(level * level * 0.98 + 0.02);
            }

            case EffectType.Spectrum:
                return Rgb.FromHsv(t * e.Speed / 10.0, 1, 1);

            case EffectType.RainbowWave:
                return Rgb.FromHsv(Project(e, x, y) * e.Scale - t * e.Speed / 4.0, 1, 1);

            case EffectType.GradientFlow:
            {
                double p = Project(e, x, y) * e.Scale - t * e.Speed / 4.0;
                p -= Math.Floor(p);
                double pos = p * colors.Count;
                int i0 = (int)Math.Floor(pos) % colors.Count;
                int i1 = (i0 + 1) % colors.Count;
                double f = pos - Math.Floor(pos);
                f = f * f * (3 - 2 * f); // smoothstep for softer transitions
                return Rgb.Lerp(Rgb.FromHex(colors[i0]), Rgb.FromHex(colors[i1]), f);
            }
        }
        return Rgb.Black;
    }

    /// <summary>Position projected onto the flow direction, normalised by scene width.</summary>
    private static double Project(EffectSpec e, float x, float y)
    {
        double a = e.Angle * Math.PI / 180.0;
        return (x * Math.Cos(a) + y * Math.Sin(a)) / SceneWidth;
    }
}

namespace RGBlight.Core;

/// <summary>
/// Starting positions for known fixtures (scene = 100 × 60). The PC case sits on the left,
/// the keyboard in the middle and the mouse on the right, so a left→right wave flows case → keyboard → mouse.
/// Everything can be moved in the editor.
/// </summary>
public static class DefaultLayouts
{
    public static FixtureLayout For(Fixture f, int existingCount)
    {
        string id = f.Id;
        if (id.EndsWith(":ARGB_V2_1")) return new FixtureLayout { X = 4, Y = 4, W = 9, H = 30, Shape = FixtureShape.Rings, RingCount = 3, Label = "Sağ giriş fanları (3)" };
        if (id.EndsWith(":ARGB_V2_2")) return new FixtureLayout { X = 17, Y = 8, W = 10, H = 10, Shape = FixtureShape.Rings, RingCount = 1, Label = "CPU soğutucu" };
        if (id.EndsWith(":ARGB_V2_3")) return new FixtureLayout { X = 30, Y = 4, W = 9, H = 9, Shape = FixtureShape.Rings, RingCount = 1, Label = "Arka çıkış fanı" };
        // RAM sticks, left to right as seen on the board: 0x71 left, 0x73 right (verified visually).
        if (id.Contains("DRAM@0x71")) return new FixtureLayout { X = 29, Y = 8, W = 1.5, H = 8, Shape = FixtureShape.Line, Label = "RAM sol" };
        if (id.Contains("DRAM@0x73")) return new FixtureLayout { X = 31.5, Y = 8, W = 1.5, H = 8, Shape = FixtureShape.Line, Label = "RAM sağ" };
        if (id.Contains("DRAM")) return new FixtureLayout { X = 34 + (existingCount % 4) * 2.5, Y = 8, W = 1.5, H = 8, Shape = FixtureShape.Line, Label = "RAM" };
        if (id.EndsWith(":LED_C")) return new FixtureLayout { X = 30, Y = 18, W = 4, H = 4, Label = "Anakart LED" };
        if (id.Contains("Radeon") || id.Contains("GPU")) return new FixtureLayout { X = 15, Y = 24, W = 22, H = 5, Shape = FixtureShape.Line, Label = "Ekran kartı" };
        if (f.Kind == FixtureKind.Matrix) return new FixtureLayout { X = 44, Y = 40, W = 38, H = 14, Shape = FixtureShape.Grid, Label = "Klavye" };
        if (f.Kind == FixtureKind.Mouse) return new FixtureLayout { X = 88, Y = 40, W = 7, H = 13, Shape = FixtureShape.Mouse, Label = "Fare" };

        // Unknown device: park it along the bottom.
        double x = 4 + (existingCount % 6) * 15;
        return new FixtureLayout { X = x, Y = 50, W = 12, H = 5, Label = f.Name };
    }
}

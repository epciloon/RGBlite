namespace RGBlight.Core;

/// <summary>One physical key: position/size in key units and the LED(s) below it.</summary>
public sealed record KeyDef(string Label, double X, double Y, double W, double H, int[] Leds);

/// <summary>
/// ROG Strix Scope II 96 Wireless, ISO, Turkish-Q legends. LED numbers are OpenRGB's (LampArray) order,
/// read from this keyboard; key sizes are the usual 96% layout.
/// </summary>
public static class KeyboardLayout
{
    public const double Width = 19, Height = 6.2;
    public static readonly KeyDef[] Scope96 = Build();

    public static KeyDef[] For(Fixture f) =>
        f.LedCount == 102 && f.LedNames is { Length: 102 } n && n[53].EndsWith("Caps Lock") ? Scope96 : null;

    private static KeyDef[] Build()
    {
        var k = new List<KeyDef>();
        void Row(double y, double x, params (string L, double W, int Led)[] keys)
        {
            foreach (var (l, w, led) in keys) { k.Add(new KeyDef(l, x, y, w, 1, new[] { led })); x += w; }
        }
        Row(0, 0, ("Esc", 1, 0), ("F1", 1, 1), ("F2", 1, 2), ("F3", 1, 3), ("F4", 1, 4), ("F5", 1, 5), ("F6", 1, 6), ("F7", 1, 7), ("F8", 1, 8),
            ("F9", 1, 9), ("F10", 1, 10), ("F11", 1, 11), ("F12", 1, 12), ("Ins", 1, 13), ("Del", 1, 14), ("PgUp", 1, 15), ("PgDn", 1, 16));
        k.Add(new KeyDef("", 18, 0, 1, 1, new[] { 17 })); // logo LED, top right (ASUS id 0x88)
        Row(1.2, 0, ("\"", 1, 18), ("1", 1, 19), ("2", 1, 20), ("3", 1, 21), ("4", 1, 22), ("5", 1, 23), ("6", 1, 24), ("7", 1, 25), ("8", 1, 26),
            ("9", 1, 27), ("0", 1, 28), ("*", 1, 29), ("-", 1, 30), ("⌫", 2, 31), ("Num", 1, 32), ("/", 1, 33), ("*", 1, 34), ("-", 1, 35));
        Row(2.2, 0, ("Tab", 1.5, 36), ("Q", 1, 37), ("W", 1, 38), ("E", 1, 39), ("R", 1, 40), ("T", 1, 41), ("Y", 1, 42), ("U", 1, 43), ("I", 1, 44),
            ("O", 1, 45), ("P", 1, 46), ("Ğ", 1, 47), ("Ü", 1, 48));
        Row(2.2, 15, ("7", 1, 49), ("8", 1, 50), ("9", 1, 51));
        k.Add(new KeyDef("+", 18, 2.2, 1, 2, new[] { 52 }));
        Row(3.2, 0, ("Caps", 1.75, 53), ("A", 1, 54), ("S", 1, 55), ("D", 1, 56), ("F", 1, 57), ("G", 1, 58), ("H", 1, 59), ("J", 1, 60), ("K", 1, 61),
            ("L", 1, 62), ("Ş", 1, 63), ("İ", 1, 64), (",", 1, 65));
        k.Add(new KeyDef("Enter", 13.75, 2.2, 1.25, 2, new[] { 66 }));
        Row(3.2, 15, ("4", 1, 67), ("5", 1, 68), ("6", 1, 69));
        Row(4.2, 0, ("Shift", 1.25, 70), ("<", 1, 71), ("Z", 1, 72), ("X", 1, 73), ("C", 1, 74), ("V", 1, 75), ("B", 1, 76), ("N", 1, 77), ("M", 1, 78),
            ("Ö", 1, 79), ("Ç", 1, 80), (".", 1, 81), ("Shift", 1.75, 82), ("↑", 1, 83), ("1", 1, 84), ("2", 1, 85), ("3", 1, 86));
        k.Add(new KeyDef("Enter", 18, 4.2, 1, 2, new[] { 87 }));
        Row(5.2, 0, ("Ctrl", 1.25, 88), ("Win", 1.25, 89), ("Alt", 1.25, 90));
        k.Add(new KeyDef("Boşluk", 3.75, 5.2, 6.25, 1, new[] { 91, 92, 93 }));
        Row(5.2, 10, ("AltGr", 1, 94), ("Fn", 1, 95), ("Ctrl", 1, 96), ("←", 1, 97), ("↓", 1, 98), ("→", 1, 99), ("0", 1, 100), (".", 1, 101));
        return k.ToArray();
    }
}

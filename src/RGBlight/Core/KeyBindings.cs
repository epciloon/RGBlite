namespace RGBlight.Core;

/// <summary>What a remapped key does. Stored in the config; the keyboard forgets bindings when switched off,
/// so the app sends them again whenever the keyboard (re)connects.</summary>
public sealed class KeyBinding
{
    /// <summary>"key" (another key), "media", "mouse" or "combo" (keys pressed together, e.g. Ctrl+Shift+Esc).</summary>
    public string Type { get; set; } = "key";
    /// <summary>Target code for key/media/mouse.</summary>
    public int Code { get; set; }
    /// <summary>For combos: key codes, pressed in this order and released in reverse.</summary>
    public List<int> Keys { get; set; } = new();
}

/// <summary>
/// ASUS keyboard "wire codes" used by the binding commands — not LED ids and not HID usages.
/// Source: G-Helper AuraKeyboardLayouts.Keys / MultimediaTargets / MouseTargets (facts only).
/// Verified on this keyboard: Ins = 0x4B, Mute = 0xB8 (2026-12-07).
/// </summary>
public static class KeyCodes
{
    /// <summary>Wire code under each LED of the Scope II 96 (index = LampArray LED number); 0 = not bindable.</summary>
    public static readonly int[] ByLed =
    {
        0x6E, 0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, 0x4B, 0x4C, 0x55, 0x56, 0,
        0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0F, 0x5A, 0x5F, 0x64, 0x69,
        0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18, 0x19, 0x1A, 0x1B, 0x1C, 0x5B, 0x60, 0x65, 0x6A,
        0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2A, 0x2B, 0x5C, 0x61, 0x66,
        0x2C, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x39, 0x53, 0x5D, 0x62, 0x67, 0x6C,
        0x3A, 0x3B, 0x3C, 0x3D, 0x3D, 0x3D, 0x3E, 0, 0x40, 0x4F, 0x54, 0x59, 0x63, 0x68,
    };

    /// <summary>Keys that can be chosen as a target (Turkish-Q legends), in a readable order.</summary>
    public static readonly (string Name, int Code)[] Keys = BuildKeys();

    public static readonly (string Name, int Code)[] Media =
    {
        (L.T("Oynat / duraklat"), 0xB7), (L.T("Durdur"), 0xB6), (L.T("Sonraki parça"), 0xB5), (L.T("Önceki parça"), 0xB4),
        (L.T("Sesi kapat / aç"), 0xB8), (L.T("Sesi aç"), 0xBB), (L.T("Sesi kıs"), 0xBC),
    };

    public static readonly (string Name, int Code)[] Mouse =
    {
        (L.T("Sol tık"), 0x01F0), (L.T("Sağ tık"), 0x01F1), (L.T("Orta tık"), 0x01F2), (L.T("Tekerlek yukarı"), 0x01E8), (L.T("Tekerlek aşağı"), 0x01E9),
    };

    public static readonly (string Name, int Code)[] Modifiers = { ("Ctrl", 0x3A), ("Shift", 0x2C), ("Alt", 0x3C), ("Win", 0x3B) };

    private static (string, int)[] BuildKeys()
    {
        var list = new List<(string, int)>();
        foreach (var k in KeyboardLayout.Scope96)
        {
            int code = ByLed[k.Leds[0]];
            if (code == 0 || list.Any(x => x.Item2 == code)) continue;
            string name = k.Label switch
            {
                "" => null, "⌫" => "Geri sil", "Boşluk" => L.T("Boşluk"), _ => k.Label,
            };
            if (name == null) continue;
            // Same legends in two places: say which one.
            if (k.X >= 15 && name.Length <= 3 && name != "Num") name = "Num " + name;
            if (k.Leds[0] == 82) name = L.T("Sağ Shift");
            if (k.Leds[0] == 96) name = L.T("Sağ Ctrl");
            if (k.Leds[0] == 66) name = "Enter";
            if (k.Leds[0] == 87) name = "Num Enter";
            list.Add((name, code));
        }
        return list.ToArray();
    }

    public static string Name(int code) =>
        Keys.Concat(Media).Concat(Mouse).FirstOrDefault(x => x.Code == code).Name ?? $"0x{code:X2}";

    public static string Describe(KeyBinding b) => b.Type switch
    {
        "combo" => string.Join(" + ", b.Keys.Select(Name)),
        _ => Name(b.Code),
    };
}

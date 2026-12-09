using System.Text.Json;
using System.Text.Json.Serialization;

namespace RGBlight.Core;

public enum EffectType
{
    Static, Breathing, Spectrum, RainbowWave, GradientFlow, Off,
    StarryNight, Comet, FlashDash, Yoyo, Strobe, Rain, Ripple, Fire, Aurora, RotatingRainbow, Heartbeat,
    Screen,
}

/// <summary>Parameters of one effect. Interpreted by <see cref="Effects"/>.</summary>
public class EffectSpec
{
    public EffectType Type { get; set; } = EffectType.Static;
    public List<string> Colors { get; set; } = new() { "#FFFFFF" };
    /// <summary>Speed multiplier, 0.1 .. 5.</summary>
    public double Speed { get; set; } = 1.0;
    /// <summary>How many color repetitions fit across the whole scene, 0.2 .. 5.</summary>
    public double Scale { get; set; } = 1.0;
    /// <summary>Flow direction in degrees: 0 = left→right, 90 = top→bottom.</summary>
    public double Angle { get; set; } = 0;
    /// <summary>How many particles / how busy the effect is, 0..1 (stars, rain…).</summary>
    public double Density { get; set; } = 0.5;
    /// <summary>Size of a feature (comet tail, star glow…), 0..1.</summary>
    public double Size { get; set; } = 0.3;

    public EffectSpec Clone() => new()
    {
        Type = Type, Colors = new List<string>(Colors), Speed = Speed, Scale = Scale, Angle = Angle,
        Density = Density, Size = Size,
    };

    [JsonIgnore] public bool IsAnimated => Type is not (EffectType.Static or EffectType.Off);
}

/// <summary>Per-fixture settings inside a theme.</summary>
public class FixtureTheme
{
    /// <summary>When true the fixture uses <see cref="Effect"/> instead of the theme's global effect.</summary>
    public bool UseOwnEffect { get; set; }
    public EffectSpec Effect { get; set; } = new();
    /// <summary>Hand-painted LEDs (LED index → hex color). Painted LEDs override any effect.</summary>
    public Dictionary<int, string> Painted { get; set; } = new();

    public FixtureTheme Clone() => new()
    {
        UseOwnEffect = UseOwnEffect, Effect = Effect.Clone(), Painted = new Dictionary<int, string>(Painted),
    };
}

public class Theme
{
    public string Name { get; set; } = L.T("Yeni tema");
    public EffectSpec Global { get; set; } = new();
    /// <summary>Master brightness 0..100.</summary>
    public int Brightness { get; set; } = 100;
    public Dictionary<string, FixtureTheme> Fixtures { get; set; } = new();

    public FixtureTheme For(string fixtureId)
    {
        if (!Fixtures.TryGetValue(fixtureId, out var ft)) Fixtures[fixtureId] = ft = new FixtureTheme();
        return ft;
    }

    public Theme Clone(string newName) => new()
    {
        Name = newName, Global = Global.Clone(), Brightness = Brightness,
        Fixtures = Fixtures.ToDictionary(kv => kv.Key, kv => kv.Value.Clone()),
    };
}

public enum FixtureShape { Auto, Line, Rings, Grid, Mouse, Single }

/// <summary>Where a fixture sits in the 2-D scene (scene is 100 × 60 units) and how its LEDs are arranged.</summary>
public class FixtureLayout
{
    public double X { get; set; }
    public double Y { get; set; }
    public double W { get; set; } = 10;
    public double H { get; set; } = 10;
    public FixtureShape Shape { get; set; } = FixtureShape.Auto;
    /// <summary>For <see cref="FixtureShape.Rings"/>: number of daisy-chained fans on the header.</summary>
    public int RingCount { get; set; } = 1;
    /// <summary>Reverse LED order (e.g. strip wired from the other end).</summary>
    public bool Reverse { get; set; }
    public bool Hidden { get; set; }
    /// <summary>Optional friendly name shown in the editor.</summary>
    public string Label { get; set; }
}

public class AppConfig
{
    public string OpenRgbPath { get; set; }
    public int OpenRgbPort { get; set; } = 6742;
    public bool EnableMouse { get; set; } = true;
    /// <summary>Checked when the logon task starts us with --autostart; false = exit right away.</summary>
    public bool AutoStart { get; set; } = true;
    /// <summary>UI language: "auto" (Turkish when Windows is Turkish, otherwise English), "tr" or "en".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Drive the Scope II 96 directly over its receiver (smoother) instead of through OpenRGB.</summary>
    public bool DirectKeyboard { get; set; } = true;
    /// <summary>Frames per second. Twice the wireless keyboard's rate (32 ms per frame), so it takes exactly every second one.</summary>
    [JsonIgnore] public int FrameRate => 56;
    /// <summary>Per-device frame-rate caps (OpenRGB device key → fps). Slow links (wireless LampArray
    /// keyboards) look smoother with fewer, evenly spaced frames than with dropped ones.</summary>
    public Dictionary<string, int> DeviceFps { get; set; } = new();
    /// <summary>Keyboard key bindings: source wire code (decimal string) → what the key does.</summary>
    public Dictionary<string, KeyBinding> KeyBindings { get; set; } = new();
    public string ActiveTheme { get; set; } = L.T("Akış");
    public List<Theme> Themes { get; set; } = new();
    public Dictionary<string, FixtureLayout> Layout { get; set; } = new();

    [JsonIgnore] public static string FilePath => Path.Combine(Log.Dir, "config.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public Theme CurrentTheme
    {
        get
        {
            var t = Themes.FirstOrDefault(x => x.Name == ActiveTheme) ?? Themes.FirstOrDefault();
            if (t == null) { Themes.AddRange(DefaultThemes()); t = Themes[0]; }
            ActiveTheme = t.Name;
            return t;
        }
    }

    public static AppConfig Load()
    {
        try
        {
            string legacy = Path.Combine(Log.LegacyDir, "config.json");
            if (!File.Exists(FilePath) && File.Exists(legacy))
            {
                Directory.CreateDirectory(Log.Dir);
                File.Copy(legacy, FilePath); // one-time move; the old file stays as a backup
                Log.Info("Config copied from " + legacy);
            }
            if (File.Exists(FilePath))
            {
                var cfg = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), JsonOpts);
                if (cfg != null)
                {
                    if (cfg.Themes.Count == 0) cfg.Themes.AddRange(DefaultThemes());
                    return cfg;
                }
            }
        }
        catch (Exception ex) { Log.Error("Config load failed, using defaults", ex); }
        var c = new AppConfig();
        c.Themes.AddRange(DefaultThemes());
        return c;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Log.Dir);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Error("Config save failed", ex); }
    }

    public static IEnumerable<Theme> DefaultThemes()
    {
        yield return new Theme
        {
            Name = L.T("Akış"),
            Global = new EffectSpec { Type = EffectType.RainbowWave, Speed = 1.0, Scale = 1.0, Angle = 0 },
        };
        yield return new Theme
        {
            Name = L.T("Oyun"),
            Global = new EffectSpec { Type = EffectType.GradientFlow, Colors = new() { "#FF0000", "#FF6A00", "#FF0040" }, Speed = 1.5, Scale = 1.2 },
        };
        yield return new Theme
        {
            Name = L.T("Çalışma"),
            Global = new EffectSpec { Type = EffectType.Static, Colors = new() { "#FFFFFF" } },
            Brightness = 70,
        };
        yield return new Theme
        {
            Name = L.T("Gece"),
            Global = new EffectSpec { Type = EffectType.Breathing, Colors = new() { "#6A00FF" }, Speed = 0.4 },
            Brightness = 25,
        };
        yield return new Theme
        {
            Name = L.T("Yıldızlı gece"),
            Global = new EffectSpec { Type = EffectType.StarryNight, Colors = new() { "#FFFFFF", "#7FB8FF", "#B26BFF" }, Speed = 1, Density = 0.35, Size = 0.4 },
        };
        yield return new Theme
        {
            Name = L.T("Kapalı"),
            Global = new EffectSpec { Type = EffectType.Off },
        };
    }
}

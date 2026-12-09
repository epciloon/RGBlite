namespace RGBlight.Core;

/// <summary>One adjustable number of an effect, shown as a slider in the UI.</summary>
/// <param name="Invert">The slider runs the other way: its value is Min + Max − stored value
/// ("Dalga kalınlığı" shows thickness while effects store repetitions).</param>
public sealed record ParamDef(string Key, string Label, double Min, double Max, double Step, string Format = "0.0", bool Invert = false)
{
    public double ToSlider(double stored) => Invert ? Min + Max - stored : stored;
    public double FromSlider(double slider) => Invert ? Min + Max - slider : slider;
}

/// <summary>UI metadata for an effect type: name, description, which colors/parameters it uses.</summary>
public sealed record EffectInfo(
    EffectType Type,
    string Name,
    string Description,
    int MinColors,
    int MaxColors,
    string[] DefaultColors,
    ParamDef[] Params);

public static class EffectCatalog
{
    private static readonly ParamDef Speed = new("Speed", L.T("Hız"), 0.1, 5, 0.1);
    // Stored as repetitions across the scene (more = thinner bands); shown as thickness: left thin, right thick.
    private static readonly ParamDef Scale = new("Scale", L.T("Dalga kalınlığı"), 0.2, 5, 0.1, Invert: true);
    private static readonly ParamDef Angle = new("Angle", L.T("Akış yönü (°)"), 0, 345, 15, "0");
    private static ParamDef Density(string label) => new("Density", label, 0.05, 1, 0.05, "0.00");
    private static ParamDef Size(string label) => new("Size", label, 0, 1, 0.05, "0.00");

    public static readonly EffectInfo[] All =
    {
        new(EffectType.Static, L.T("Sabit"), L.T("Tek renk, hareket yok."), 1, 1, new[] { "#00A0FF" }, Array.Empty<ParamDef>()),
        new(EffectType.Breathing, L.T("Nefes"), L.T("Renk yavaşça yanıp söner; birden fazla renk seçilirse her nefeste sıradakine geçer."),
            1, 8, new[] { "#00A0FF" }, new[] { Speed }),
        new(EffectType.Spectrum, L.T("Renk döngüsü"), L.T("Tüm cihazlar birlikte gökkuşağı renkleri arasında döner."), 0, 0, Array.Empty<string>(), new[] { Speed }),
        new(EffectType.RainbowWave, L.T("Gökkuşağı akışı"), L.T("Gökkuşağı sahne boyunca akar: kasadan klavyeye, oradan fareye."),
            0, 0, Array.Empty<string>(), new[] { Speed, Scale, Angle }),
        new(EffectType.GradientFlow, L.T("Renk akışı"), L.T("Seçtiğiniz renkler yumuşak geçişlerle sahne boyunca akar."),
            2, 8, new[] { "#FF0040", "#FF8A00", "#7A00FF" }, new[] { Speed, Scale, Angle }),
        new(EffectType.StarryNight, L.T("Yıldızlı gece"), L.T("Gece gökyüzü: her LED rastgele anlarda yıldız gibi parlayıp söner."),
            1, 6, new[] { "#FFFFFF", "#7FB8FF", "#B26BFF" }, new[] { Speed, Density(L.T("Yıldız yoğunluğu")), Size(L.T("Parlama süresi")) }),
        new(EffectType.Comet, L.T("Kuyruklu yıldız"), L.T("Parlak bir baş ve sönümlenen kuyruk sahne boyunca kayar."),
            1, 4, new[] { "#00D0FF", "#FF3DCB" }, new[] { Speed, Density(L.T("Yıldız sayısı")), Size(L.T("Kuyruk uzunluğu")), Angle }),
        new(EffectType.FlashDash, L.T("Flaş ve koşu"), L.T("İki hızlı flaşın ardından ışık sahne boyunca koşar; her turda renk değişir."),
            1, 6, new[] { "#FF0040", "#00A0FF", "#FFD000" }, new[] { Speed, Angle }),
        new(EffectType.Yoyo, "Yoyo", L.T("Yumuşak bir ışık bandı yoyo gibi bir uçtan diğerine gidip gelir. İkinci renk arka plandır."),
            1, 2, new[] { "#FF00A0", "#1A0033" }, new[] { Speed, Size(L.T("Işık genişliği")), Angle }),
        new(EffectType.Strobe, L.T("Çakar"), L.T("Kısa, keskin flaşlar; birden fazla renk seçilirse sırayla çakar."),
            1, 6, new[] { "#FFFFFF" }, new[] { Speed }),
        new(EffectType.Rain, L.T("Yağmur"), L.T("Damlalar yukarıdan aşağıya süzülür; her sütun kendi zamanlamasıyla."),
            1, 6, new[] { "#00A0FF", "#00FFD0" }, new[] { Speed, Density(L.T("Yağmur yoğunluğu")), Size(L.T("Damla uzunluğu")) }),
        new(EffectType.Ripple, L.T("Halka dalgası"), L.T("Sahnenin ortasından dışa doğru renkli halkalar yayılır."),
            1, 6, new[] { "#FF0080", "#00C8FF", "#8A00FF" }, new[] { Speed, new ParamDef("Scale", L.T("Halka sıklığı"), 0.2, 5, 0.1) }),
        new(EffectType.Fire, L.T("Ateş"), L.T("Titreşen alevler; aşağıda daha sıcak ve parlak. Renkler koyudan açığa sıralanır."),
            2, 4, new[] { "#B00000", "#FF5A00", "#FFD040" }, new[] { Speed }),
        new(EffectType.Aurora, L.T("Kuzey ışıkları"), L.T("Yavaşça dalgalanan, gökyüzündeki aurora gibi renk perdeleri."),
            2, 5, new[] { "#00FF9C", "#00B4FF", "#8A2BE2" }, new[] { Speed }),
        new(EffectType.RotatingRainbow, L.T("Dönen gökkuşağı"), L.T("Gökkuşağı sahnenin merkezi etrafında döner."),
            0, 0, Array.Empty<string>(), new[] { Speed, new ParamDef("Scale", L.T("Tekrar sayısı"), 1, 5, 1, "0") }),
        new(EffectType.Heartbeat, L.T("Kalp atışı"), L.T("Kalp ritminde çift vuruşlu nabız."),
            1, 1, new[] { "#FF0030" }, new[] { Speed }),
        new(EffectType.Screen, L.T("Ekran rengi"), L.T("Işıklar ekrandaki oyun ya da videonun renklerini izler: soldaki cihazlar ekranın solunu, klavye alt yarısını."),
            0, 0, Array.Empty<string>(), new[] { new ParamDef("Speed", L.T("Tepki hızı"), 0.2, 5, 0.1), new ParamDef("Scale", L.T("Parlaklık"), 0.5, 3, 0.1), new ParamDef("Density", L.T("Canlılık"), 0, 1, 0.05, "0.00"), Size(L.T("Yumuşaklık")) }),
        new(EffectType.Off, L.T("Kapalı"), L.T("Işıklar kapalı."), 0, 0, Array.Empty<string>(), Array.Empty<ParamDef>()),
    };

    public static EffectInfo Get(EffectType t) => All.FirstOrDefault(e => e.Type == t) ?? All[0];

    public static double GetParam(EffectSpec s, string key) => key switch
    {
        "Speed" => s.Speed, "Scale" => s.Scale, "Angle" => s.Angle, "Density" => s.Density, "Size" => s.Size, _ => 0,
    };

    public static void SetParam(EffectSpec s, string key, double v)
    {
        switch (key)
        {
            case "Speed": s.Speed = v; break;
            case "Scale": s.Scale = v; break;
            case "Angle": s.Angle = v; break;
            case "Density": s.Density = v; break;
            case "Size": s.Size = v; break;
        }
    }

    /// <summary>Switches an effect to another type. Effects with signature palettes (fire, aurora, stars…)
    /// start from their own default colors; others keep the user's colors when they still fit.</summary>
    public static void ChangeType(EffectSpec s, EffectType t)
    {
        var info = Get(t);
        s.Type = t;
        if (info.MaxColors == 0) return;
        if (t is EffectType.Fire or EffectType.Aurora or EffectType.StarryNight or EffectType.Yoyo)
        {
            s.Colors = info.DefaultColors.ToList();
            return;
        }
        if (s.Colors.Count < info.MinColors)
            foreach (var c in info.DefaultColors.Skip(s.Colors.Count)) s.Colors.Add(c);
        if (s.Colors.Count > info.MaxColors) s.Colors.RemoveRange(info.MaxColors, s.Colors.Count - info.MaxColors);
        if (s.Colors.Count == 0) s.Colors.AddRange(info.DefaultColors);
    }
}

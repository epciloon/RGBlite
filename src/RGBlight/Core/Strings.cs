using System.Globalization;

namespace RGBlight;

/// <summary>
/// UI language. The source text is Turkish; <see cref="T"/> returns the English text when the app runs in English.
/// <see cref="AppConfig.Language"/>: "auto" (Turkish only when Windows is Turkish), "tr" or "en".
/// Chosen once at startup (before any window or catalog is built); changing it restarts the app.
/// </summary>
public static class L
{
    public static bool English { get; private set; } = true;

    public static void Init(string setting)
    {
        English = setting switch
        {
            "tr" => false,
            "en" => true,
            _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "tr",
        };
    }

    /// <summary>Translated text (or the text itself when there is no translation or the app runs in Turkish).</summary>
    public static string T(string tr) => tr != null && English && En.TryGetValue(tr, out var en) ? en : tr;

    /// <summary>Translated format string, then string.Format.</summary>
    public static string F(string tr, params object[] args) => string.Format(T(tr), args);

    /// <summary>Percentage: "%80" in Turkish, "80%" in English.</summary>
    public static string Pct(object v) => English ? $"{v}%" : $"%{v}";

    private static readonly Dictionary<string, string> En = new()
    {
        // themes (defaults only; saved theme names are the user's)
        ["Yeni tema"] = "New theme", ["Akış"] = "Flow", ["Oyun"] = "Gaming", ["Çalışma"] = "Work", ["Gece"] = "Night",
        ["Yıldızlı gece"] = "Starry night", ["Kapalı"] = "Off",

        // default device names
        ["Sağ giriş fanları (3)"] = "Right intake fans (3)", ["CPU soğutucu"] = "CPU cooler", ["Arka çıkış fanı"] = "Rear exhaust fan",
        ["Anakart LED"] = "Motherboard LED", ["Ekran kartı"] = "Graphics card", ["Klavye"] = "Keyboard", ["Fare"] = "Mouse",
        ["Alt ışık"] = "Bottom light", ["Tekerlek"] = "Wheel",

        // effects
        ["Hız"] = "Speed", ["Dalga kalınlığı"] = "Wave thickness", ["Akış yönü (°)"] = "Flow direction (°)",
        ["Sabit"] = "Static", ["Tek renk, hareket yok."] = "One color, no movement.",
        ["Nefes"] = "Breathing",
        ["Renk yavaşça yanıp söner; birden fazla renk seçilirse her nefeste sıradakine geçer."] =
            "The color slowly fades in and out; with several colors, each breath moves on to the next one.",
        ["Renk döngüsü"] = "Color cycle", ["Tüm cihazlar birlikte gökkuşağı renkleri arasında döner."] = "All devices cycle through the rainbow together.",
        ["Gökkuşağı akışı"] = "Rainbow flow",
        ["Gökkuşağı sahne boyunca akar: kasadan klavyeye, oradan fareye."] = "A rainbow flows across the scene: from the case to the keyboard, then to the mouse.",
        ["Renk akışı"] = "Color flow", ["Seçtiğiniz renkler yumuşak geçişlerle sahne boyunca akar."] = "Your colors flow across the scene with smooth blends.",
        ["Gece gökyüzü: her LED rastgele anlarda yıldız gibi parlayıp söner."] = "Night sky: every LED twinkles like a star at random moments.",
        ["Yıldız yoğunluğu"] = "Star density", ["Parlama süresi"] = "Twinkle length",
        ["Kuyruklu yıldız"] = "Comet", ["Parlak bir baş ve sönümlenen kuyruk sahne boyunca kayar."] = "A bright head with a fading tail sweeps across the scene.",
        ["Yıldız sayısı"] = "Number of comets", ["Kuyruk uzunluğu"] = "Tail length",
        ["Flaş ve koşu"] = "Flash and dash",
        ["İki hızlı flaşın ardından ışık sahne boyunca koşar; her turda renk değişir."] = "Two quick flashes, then the light runs across the scene; the color changes every round.",
        ["Yumuşak bir ışık bandı yoyo gibi bir uçtan diğerine gidip gelir. İkinci renk arka plandır."] =
            "A soft band of light swings from one end to the other like a yoyo. The second color is the background.",
        ["Işık genişliği"] = "Light width",
        ["Çakar"] = "Strobe", ["Kısa, keskin flaşlar; birden fazla renk seçilirse sırayla çakar."] = "Short, sharp flashes; with several colors they flash in turn.",
        ["Yağmur"] = "Rain", ["Damlalar yukarıdan aşağıya süzülür; her sütun kendi zamanlamasıyla."] = "Drops fall from top to bottom, each column on its own timing.",
        ["Yağmur yoğunluğu"] = "Rain density", ["Damla uzunluğu"] = "Drop length",
        ["Halka dalgası"] = "Ripple", ["Sahnenin ortasından dışa doğru renkli halkalar yayılır."] = "Colored rings spread out from the middle of the scene.",
        ["Halka sıklığı"] = "Ring frequency",
        ["Ateş"] = "Fire", ["Titreşen alevler; aşağıda daha sıcak ve parlak. Renkler koyudan açığa sıralanır."] =
            "Flickering flames, hotter and brighter at the bottom. Order the colors from dark to light.",
        ["Kuzey ışıkları"] = "Aurora", ["Yavaşça dalgalanan, gökyüzündeki aurora gibi renk perdeleri."] = "Slowly waving curtains of color, like an aurora in the sky.",
        ["Dönen gökkuşağı"] = "Spinning rainbow", ["Gökkuşağı sahnenin merkezi etrafında döner."] = "A rainbow spins around the center of the scene.",
        ["Tekrar sayısı"] = "Repeats",
        ["Kalp atışı"] = "Heartbeat", ["Kalp ritminde çift vuruşlu nabız."] = "A double-beat pulse in a heart rhythm.",
        ["Ekran rengi"] = "Screen color",
        ["Işıklar ekrandaki oyun ya da videonun renklerini izler: soldaki cihazlar ekranın solunu, klavye alt yarısını."] =
            "The lights follow the colors of the game or video on screen: devices on the left show the left of the screen, the keyboard the bottom half.",
        ["Tepki hızı"] = "Response speed", ["Parlaklık"] = "Brightness", ["Canlılık"] = "Vividness", ["Yumuşaklık"] = "Smoothing",
        ["Işıklar kapalı."] = "Lights off.",

        // key bindings
        ["Oynat / duraklat"] = "Play / pause", ["Durdur"] = "Stop", ["Sonraki parça"] = "Next track", ["Önceki parça"] = "Previous track",
        ["Sesi kapat / aç"] = "Mute / unmute", ["Sesi aç"] = "Volume up", ["Sesi kıs"] = "Volume down",
        ["Sol tık"] = "Left click", ["Sağ tık"] = "Right click", ["Orta tık"] = "Middle click", ["Tekerlek yukarı"] = "Wheel up", ["Tekerlek aşağı"] = "Wheel down",
        ["Geri sil"] = "Backspace", ["Boşluk"] = "Space", ["Sağ Shift"] = "Right Shift", ["Sağ Ctrl"] = "Right Ctrl",

        // device status
        ["Aranıyor…"] = "Searching…", ["Bağlantı koptu, yeniden aranıyor…"] = "Connection lost, searching again…",
        ["Fare bulunamadı"] = "Mouse not found", ["Fare açılamadı (başka bir program kullanıyor olabilir)"] = "Could not open the mouse (another program may be using it)",
        ["Bağlı ({0})"] = "Connected ({0})", ["kablolu"] = "wired", ["kablosuz"] = "wireless",
        ["1 dakika"] = "1 minute", ["2 dakika"] = "2 minutes", ["3 dakika"] = "3 minutes", ["5 dakika"] = "5 minutes", ["10 dakika"] = "10 minutes",
        ["kapalı"] = "off",
        ["Başlatılıyor…"] = "Starting…", ["Bağlantı koptu, yeniden deneniyor…"] = "Connection lost, retrying…",
        ["OpenRGB sunucusu açılmadı"] = "The OpenRGB server did not start", ["Cihazlar aranıyor…"] = "Looking for devices…",
        ["{0} – {1} (LED sayısı 0)"] = "{0} – {1} (LED count 0)", ["Bağlı: {0} cihaz"] = "Connected: {0} devices",
        ["LED sayısı değiştirilemedi: OpenRGB başka bir yerden çalışıyor"] = "Could not change the LED count: OpenRGB is running from somewhere else",
        ["LED sayıları ayarlanıyor…"] = "Setting LED counts…",
        ["OpenRGB sunucusu (yönetici) başlatılıyor…"] = "Starting the OpenRGB server (administrator)…",
        ["OpenRGB sunucusu başlatılıyor…"] = "Starting the OpenRGB server…", ["OpenRGB.exe bulunamadı"] = "OpenRGB.exe not found",
        ["Yanıt yok (uyuyor ya da kabloda)"] = "No response (asleep or on cable)", ["Bağlı (kablosuz)"] = "Connected (wireless)",
        ["Alıcı bulunamadı"] = "Receiver not found", ["Klavye açılamadı"] = "Could not open the keyboard",

        // tray
        ["Aç…"] = "Open…", ["Windows ile başlat"] = "Start with Windows", ["Windows ile başlat (kurulmamış)"] = "Start with Windows (not installed)",
        ["Efektleri sürdür"] = "Resume effects", ["Efektleri duraklat"] = "Pause effects", ["Çıkış"] = "Exit",
        ["Dil"] = "Language", ["Otomatik (Windows dili)"] = "Automatic (Windows language)",

        // device window
        ["Temanın efekti"] = "Theme effect", ["Işık"] = "Lighting", ["Tuşlar"] = "Keys", ["Bölgeler"] = "Zones", ["LED'ler"] = "LEDs",
        ["Renk seçip tıklayın ya da sürükleyin. Sağ tık boyayı siler. Boyalı yerlerde efekt görünmez."] =
            "Pick a color, then click or drag. Right-click erases. Painted spots don't show the effect.",
        ["Seçili renk — başka renk için tıklayın"] = "Selected color — click to pick another", ["Boyayı temizle"] = "Clear paint",
        ["Hepsini bu renge boya"] = "Paint everything this color", ["okunuyor…"] = "reading…",
        ["Farenin bu kademede yaktığı renk"] = "Color the mouse shows at this level", ["Fareyi bu kademeye geçir"] = "Switch the mouse to this level",
        ["Fare {0}. kademeye geçiriliyor…"] = "Switching the mouse to level {0}…", ["DPI {0}–{1} arasında olmalı."] = "DPI must be between {0} and {1}.",
        ["Fareye yazılıyor…"] = "Writing to the mouse…", ["Fare ayarları"] = "Mouse settings", ["DPI kademeleri"] = "DPI levels",
        ["Tarama hızı"] = "Polling rate", ["Uyku süresi"] = "Sleep after", ["okunamadı"] = "could not read", [" (şarj oluyor)"] = " (charging)",
        ["Fare şu an bu kademede"] = "The mouse is at this level", ["geçiriliyor"] = "switching",
        ["Kaydedildi: fare kapatılıp açılınca da kalır. (50'nin katlarına yuvarlanır)"] = "Saved: kept when the mouse is turned off and on. (Rounded to multiples of 50)",
        ["Pil"] = "Battery", ["Uygula"] = "Apply", ["Hedef"] = "Target",
        ["Tuş atama modu (tuşa tıklayınca boyamaz, seçer)"] = "Key binding mode (clicking a key selects it instead of painting)",
        ["Tuş atama"] = "Key bindings", ["Modu açıp çizimde bir tuşa tıklayın."] = "Turn the mode on and click a key in the drawing.",
        ["Varsayılan (kendisi)"] = "Default (itself)", ["Başka bir tuş"] = "Another key", ["Medya tuşu"] = "Media key", ["Fare tıklaması"] = "Mouse click",
        ["Kısayol (tuşlar birlikte)"] = "Shortcut (keys together)", ["Birlikte basılacak"] = "Pressed together", ["Atanmış tuş yok."] = "No keys bound.",
        ["Kaldır"] = "Remove", ["{0} eski haline döndü."] = "{0} restored.", ["{0} → {1} gönderildi."] = "{0} → {1} sent.",
        ["Önce çizimde bir tuş seçin."] = "First pick a key in the drawing.", ["Bir hedef seçin."] = "Pick a target.",
        ["Seçili tuş"] = "Selected key", ["Ne yapsın"] = "Action",
        ["Atanmış tuşlar (çizimde sol altta mavi işaretli):"] = "Bound keys (marked blue at the bottom left in the drawing):",
        ["Atamalar klavyenin hafızasına yazılmaz; uygulama klavye her bağlandığında yeniden gönderir. Uygulama kapalıyken çalışmazlar."] =
            "Bindings are not stored in the keyboard; the app sends them again every time the keyboard connects. They don't work while the app is closed.",
        ["Bu tuşa atama yapılamıyor (Fn ve logo ışığı)."] = "This key can't be bound (Fn and the logo light).",
        ["Klavye bilgileri"] = "Keyboard info", ["Görünen ad"] = "Display name", ["Kare hızı"] = "Frame rate",
        ["Işıklar takılıyorsa düşürün."] = "Lower it if the lights stutter.", ["Şerit"] = "Strip", ["Tür"] = "Type",
        ["Sırayı ters çevir"] = "Reverse order", ["LED sayısı"] = "LED count", ["Gelişmiş"] = "Advanced",
        ["LED sayısı ayarlanmamış"] = "LED count not set",

        // effect panel, layout, main window, dialogs
        ["Efekt"] = "Effect", ["Renk"] = "Color", ["Renk ekle"] = "Add color",
        ["Tıkla: değiştir · Sağ tık: kaldır"] = "Click: change · Right-click: remove", ["Tıkla: değiştir"] = "Click: change",
        ["Cihazları masanızdaki yerlerine sürükleyin. Akan efektler bu sıraya göre ilerler. Boyut için sağ alt köşeden çekin."] =
            "Drag the devices to where they are on your desk. Flowing effects move in this order. Drag the bottom-right corner to resize.",
        ["Yerleşim"] = "Layout", ["Temaları düzenle"] = "Edit themes", ["Yeniden adlandır"] = "Rename", ["Kopyala"] = "Duplicate", ["Sil"] = "Delete",
        ["Cihazlar"] = "Devices", ["Duraklat"] = "Pause", ["Tema: "] = "Theme: ", [" kopya"] = " copy", ["Temayı sil"] = "Delete theme",
        ["\"{0}\" teması silinsin mi?"] = "Delete the theme \"{0}\"?", ["Vazgeç"] = "Cancel", ["Tamam"] = "OK",
    };
}

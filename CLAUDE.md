# RGB Kontrol Uygulaması — Proje Özeti

## Amaç
Bir oyun bilgisayarı için hafif, tek parça bir RGB kontrol uygulaması.
Mevcut üretici yazılımlarından (Armoury Crate, iCUE, Mystic Light vb.) memnun değil;
bunların yerine geçecek, az kaynak tüketen bir araç isteniyor.

## Mimari kararı
- **Donanım katmanı: OpenRGB.** Cihaz protokolleri sıfırdan yazılmayacak.
  OpenRGB arka planda SDK sunucusu olarak çalışır (varsayılan port 6742),
  bizim uygulamamız bu SDK üzerinden cihazlara renk/mod gönderir.
- **Bizim uygulama:** Windows sistem tepsisinde duran, düşük RAM/CPU kullanan bir istemci.
  - Önerilen yığın: C# / .NET + OpenRGB.NET istemci kütüphanesi (WinForms tepsi uygulaması).
  - Alternatif: Python + openrgb-python (daha hızlı prototip, ama dağıtımı daha ağır).
  - Kesin seçim donanım testi sonrası kullanıcıyla birlikte yapılacak.

## Güvenlik kuralları (önemli)
- **SMBus/I2C'ye asla doğrudan yazma.** RAM ve anakart RGB'si SMBus üzerinden kontrol edilir;
  yanlış adrese yazmak RAM SPD verisini bozabilir. Bu erişim yalnızca OpenRGB üzerinden yapılır.
- Cihaz firmware'i güncelleme/flash işlemi yapma.
- OpenRGB'nin SMBus için kurduğu düşük seviyeli sürücüyü (sürüme göre WinRing0 / PawnIO)
  kurmadan önce kullanıcıya sor.
- Üretici yazılımlarını kaldırmadan / servislerini kapatmadan önce kullanıcıya sor.
  (Not: Bu yazılımlar arka planda çalışırken OpenRGB ile aynı cihaz için çakışır;
  test öncesi kapatılmaları gerekebilir.)

## İstenen özellikler (taslak — kullanıcıyla netleştirilecek)
- Sistem tepsisi simgesi, Windows açılışında otomatik başlama, son profili uygulama
- Profiller (ör. Oyun / Çalışma / Gece) ve kısayol tuşuyla geçiş
- Statik renk + birkaç temel efekt (nefes, dalga, renk döngüsü)
- Opsiyonel: CPU/GPU sıcaklığına göre renk, belirli bir oyun açılınca profil değiştirme

## Güncel durum (2026-12-01)
- Donanım ve test sonuçları: `HARDWARE.md`. Fare (ROG Keris II Origin) OpenRGB'de yok;
  kendi HID sürücümüz var, protokol notları: `docs/keris2-protocol.md` (`50 03` yalnızca kullanıcının DPI değişikliğinde gönderilir).
- Yığın seçildi: C# / .NET 8 WinForms, `src/RGBlight` (OpenRGB.NET + HidSharp). OpenRGB headless
  (`--server --noautoconnect`) uygulama tarafından başlatılır; OpenRGB kopyası `tools/OpenRGB/`.
- Kullanıcının önceliği: tüm cihazların senkron çalışması, "kasadan klavyeye, fareye akan" efekt,
  LED bazlı boyama yapılabilen görsel düzenleyici (ilk sürümde var, donanımda doğrulandı).
- Fan LED sayıları kalibre edildi (24 / 9 / 8). ASUS servisleri "Elle başlat"a alındı
  (`tools/disable-asus-autostart.ps1`, geri alma: `restore-asus-autostart.ps1`). Gigabyte GCC +
  EasyTuneEngineService fan kontrolü için bilerek açık bırakıldı (kullanıcı fan hızlarını GCC'den yönetiyor).
- Akıllı Uygulama Denetimi (SAC) imzasız derlemeleri engelliyordu; kullanıcı 2026-12-01'de SAC'yi
  kendisi kapattı. Yeniden açılamaz; ileride imzalı dağıtım gerekirse kod imzalama gündeme gelir.
- RAM: PawnIO 2.2.0 kuruldu (kullanıcı onayıyla). PawnIO için OpenRGB yönetici olmalı:
  `tools/install.ps1` ile kayıtlı `\RGBlite\OpenRGB Server` görevi (tetikleyicisiz,
  highest privileges) uygulama tarafından `schtasks /Run` / `/End` ile yönetilir. Uygulama yetkisiz çalışır.
  İki RAM aynı adla ("ENE DRAM") gelir; fixture kimliği SMBus adresiyle ayrılır (`@0x71` sol, `@0x73` sağ).
- **MSIX tuzağı (2026-12-03):** Claude masaüstü paketli uygulama; buradan başlatılan süreçler AppData ve HKCU yazmalarını
  pakete özel kopyaya yapar (Run anahtarının atlanmasının muhtemel sebebi). Bu yüzden ayar + günlük artık
  `%USERPROFILE%\.rgblite` (2026-12-07 öncesi `.rgblight`, yedek olarak duruyor). Uygulamayı buradan değil `schtasks /Run /TN "\RGBlite\Autostart"` ile başlat.
  İki kopya 2026-12-03 birleştirildi (temalar yeni, klavye/fare/CPU yerleri eski); yedekler aynı klasörde:
  `config-before-merge.json`, `config-2026-12-01.json`.
- Otomatik başlatma: oturum açma görevi `\RGBlite\Autostart` (`tools/install.ps1`);
  tepsi menüsü yalnızca `AppConfig.AutoStart` değerini değiştirir. Gerçek açılışta doğrulandı (2026-12-03).
- Kapanış/uyku: `Engine.Blackout()` tüm LED'lere siyah gönderir (anakart kapalıyken son kareyi göstermeye devam ediyor).
  Gerçek kapanışta kullanıcı gözle doğruladı (2026-12-03); uyku yolunu da kullanıcı doğruladı.
- RAM (2026-12-03): açılıştan sonra senkron değildi; SetCustomMode yeniden gönderilince kullanıcı "aynı renk" dedi (sebep muhtemelen
  GCC, kanıtlanmadı). `OpenRgbBackend.ReclaimRam` kontrolü 10/30/60/120. sn'de, sonra 5 dk'da bir geri alır. Gerçek açılışta kullanıcı doğruladı.
- Arayüz (2026-12-03, G-Helper'dan esinlenen sade düzen; GPL kodu kopyalanmadı): `UI/MainWindow.cs` dar tek sütun
  (tema → efekt → parlaklık → cihaz kutuları), `DeviceWindow.cs` cihaz penceresi, `DevicePreview.cs` canlı ve boyanabilir çizim,
  `LayoutWindow.cs` yerleşim. Klavye tuş düzeni: `Core/KeyboardLayout.cs` (Scope II 96, ISO, Türkçe Q; efekt konumları da bunu kullanır).
  Pencere testi: `RGBlight.exe --editor --all`. İkinci kez çalıştırmak açık uygulamanın penceresini gösterir.
- Fare ayarları (sonraki adım): G-Helper Keris II Origin'i destekliyor (4 DPI kademesi, 100–42000, 125–1000 Hz, kalkış mesafesi,
  açı, pil, uyku). Omni alıcı eşleşmesi doğrulandı (fare 0x1C0E, klavye 0x1AB0). G-Helper her ayardan sonra `50 03` ile farenin
  hafızasına kaydediyor; bizde `50 03` yasak → göndermeden önce kullanıcı onayı şart.
- Efekt kataloğu `Core/EffectCatalog.cs` + `Core/Effects.cs`: 17 efekt (Aura Sync tanımlarından esinlenip
  kendimiz yazdık: Yıldızlı gece, Kuyruklu yıldız, Flaş ve koşu, Yoyo, Çakar, Yağmur, Halka dalgası,
  Ateş, Kuzey ışıkları, Dönen gökkuşağı, Kalp atışı…). Müzik / sıcaklık / tuş tepkili efektler henüz yok.
- Ekran rengi efekti (2026-12-03, `EffectType.Screen`, `Core/ScreenSampler.cs`, Vortice 3.6.2): Desktop Duplication, GPU'da 80x45'e küçültme,
  en çok 28/sn, yalnızca efekt açıkken. Klavye ekranın alt yarısını tam genişlikte gösterir, diğerleri sahnedeki yerine göre. Film şeritleri
  atlanır. Masaüstünde ölçüm: 0,49 ms/resim, GPU %0,13. Renkleri kullanıcı doğruladı; parlaklık+canlılık artırıldı, "böyle iyi" dedi. Baldur's Gate 3 öndeyken: RGBlight+OpenRGB CPU %0,65, GPU %0,12, RAM 114 MB; FPS ölçülmedi. Yedek: `config-before-screen.json`.
- Klavye hızı (2026-12-03, `tools/lamparray-speed.ps1` ile ölçüldü): MinUpdateInterval 33 ms, ama tam kare (13 HID raporu) 39 ms → en fazla
  ~25 fps. OpenRGB aralığa uymuyor. Motor 44 fps (`FrameRate`), klavye + RAM 22 fps (her ikinci kare); `PreciseTimer` ile düzenli.
  Klavyede 25 üstü engelli (kullanıcı 30 yapmıştı, kareler atlanıyordu). Günlük: "Keyboard frame interval". (Eski LampArray yolu; yerini aşağıdaki sürücü aldı.)
- Kablo denemesi (2026-12-03): LampArray kabloda da 39 ms/kare; ama OpenRGB kabloda klavyeyi ayrıca `1AAE` ASUS yoluyla görüyor
  (101 LED, 44 fps) ve kullanıcı "akıcı" dedi → darboğaz LampArray yolu. Kablosuzda kullanılan komut: alıcı MI_02 COL02,
  rapor 0x02, `C0 81 adet 00 (led,R,G,B)…` en çok 14 LED/paket (G-Helper'dan bilinen biçim); kaydetme `50 55` ASLA gönderilmez.
- Kablosuz klavye sürücüsü (2026-12-03, kullanıcı onayıyla denendi, betikte "akıcı"): `Devices/ScopeKeyboardBackend.cs`, ASUS `C0 81` komutu,
  kare 32 ms, ~28 fps, 6000 paket kayıpsız. Yalnızca LampArray autonomous modda görünür (özellik raporu 6, değer 1; OpenRGB algılaması bunu
  kapatır, bağlanınca yeniden gönderilir). `50 55` (kaydet) ASLA. Geri dönüş: config `DirectKeyboard=false`. Motor 56 fps, RAM 28.
  Kablolu (1AAE) hâlâ OpenRGB üzerinden, ayrı kutu. Sağ üstteki logo LED'i (17) ASUS id 0x88: G-Helper'da yok, 2026-12-07 denendi, sürücüye eklendi; kullanıcı efektle birlikte değiştiğini doğruladı. Uygulama içinde kullanıcı doğruladı (akıcı, boyalı tuşlar doğru; yeniden açılıştan ve uyku sonrası da iyi).
- Arayüz düzeltmeleri (2026-12-07): "Dalga sıklığı" → "Dalga kalınlığı" (`ParamDef.Invert`: kaydırıcı = Min+Max−Scale, solda ince
  sağda kalın; kayıtlı temalar değişmez). Ana penceredeki "Anakart LED" kutusu kaldırıldı (LED efekti almaya devam eder). Tema kartları
  sürükle-bırak ile sıralanır (`MainWindow.EnableReorder`, `Config.Themes` sırası).
- Klavye pili (2026-12-07): `02 12 01` → [6] pil %, [9]=1 şarj, [7] uyku (fare tablosu). Dakikada bir okunur; klavye penceresinde
  ve ana penceredeki kutularda (fare dahil) gösterilir. Salt okuma.
- Klavye tuş atama (ARAŞTIRILDI, YAZILMADI; G-Helper AsusKeyboard.cs): tek tuş `51 20 src 00 dstLo dstHi`, kısayol/makro
  `51 18 02 00 src` + `53 src adet bayrak (kod, 2=bas/1=bırak,0,0)… FF` (gecikme yok). Kodlar LED id'si DEĞİL, AuraKeyboardLayouts.Keys
  "wire code" (ör. A=0x1F, Esc=0x6E, F1=0x70); medya: Oynat 0xB7, Sessiz 0xB8, Ses+ 0xBB, Ses− 0xBC. Sıfırlama: src→src. Klavye mevcut
  atamaları geri okuyamaz. Kaydetme gerekip gerekmediği bilinmiyor (G-Helper yalnızca sıfırlamada `50 55` gönderiyor). Fn katmanı yok.
  Uygulama başlatma (0xC200) PC tarafında dinleyici ister, ayrıntısı bulunamadı. Kullanıcı onayı olmadan tuş yazma.
  DENEME (2026-12-07, onaylı): `02 51 20 4B 00 B8 00` (Ins→Sessiz) kabul edildi ve çalıştı; klavye kapatılıp açılınca SİLİNDİ.
  Sonra Ins→Ins (`4B 00 4B 00`) yazıldı. Kod tablosu: G-Helper AuraKeyboardLayouts.Keys (Ins 0x4B, Del 0x4C, F1 0x70 …).
- Tuş atama özelliği (2026-12-07, kullanıcı "uygulama göndersin" dedi): `Core/KeyBindings.cs` (LED→kod tablosu `KeyCodes.ByLed`, hedefler),
  `AppConfig.KeyBindings`, `ScopeKeyboardBackend.SendBindings` (bağlanınca/uyanınca/değişince; kaldırılan tuş src→src). Klavye penceresinde
  "Tuş atama modu": tuşa tıkla, hedef seç (tuş / medya / fare / kısayol). Tek tuş ve kısayol atamasını kullanıcı uygulamadan denedi, ikisi de çalıştı (2026-12-07).
- Fare bilgisi yalnızca okunuyor (`KerisMouseBackend.ReadInfo`): pil, DPI kademeleri, tarama hızı, uyku. Yazma henüz yok.
- Fare senkronu (2026-12-03): kullanıcı "Akış"ta fare senkron değil dedi; motor 30→56 olunca başladığı sanılıyor. Fare 28 fps yapılınca kullanıcı "uyumlu" dedi; 28 üstüne çıkarma. DPI yazma kullanıcı isteğiyle sonraya kaldı.
- Gigabyte (2026-12-03): RGB Fusion parçaları (`GBT_rgbMotherboard_UC`, `GBT_RGB_Sync_Control`) zaten kaldırılmış. RAM/SSD ışık ekranı
  `Lib\MBStorage` (GIGABYTE Storage Library) içinde; fan ayarı ayrı: `Lib\MBEasyTune` (Performance Library, KALACAK). RAM rengi bir ara
  bozulup kendiliğinden düzeldi; şüphe: GCC açılınca/fan profili değişince (23:36) RAM'i sıfırlıyor, kanıt yok. Kullanıcı 30 sn'lik
  ReclaimRam'i ve Storage Library kaldırmayı şimdilik istemedi. Kaldırmadan önce `Fan` klasörünü yedekle ve onay al.
- DPI yazma (2026-12-07, kullanıcı onayıyla): `03 51 31 (kademe-1) 00 lo hi R G B`, değer=(DPI-50)/50, renk `03 12 04 03`'ten okunup
  aynen geri yazıldı. 1900→1950 yazıldı, geri okundu 1950; 1900'e döndü, okundu 1900. `50 03` gönderilmedi. Kaydetmeden fare
  kapanıp açılınca değer 1900'e döndü (2026-12-07 deneme) → kullanıcı `50 03` denemesini onayladı: 1950 kaydedildi, kapat-aç sonrası 1950 kaldı; sonra 1900 yazılıp kaydedildi. Renkler ve tarama hızı değişmedi. Uygulamada `KerisMouseBackend.SetDpi` (değişen kademeler + tek `50 03`), fare penceresinde DPI kutuları; tarama hızı ve uyku salt okunur kalacak (kullanıcı 2026-12-07: "gerek yok"). Kullanıcı uygulamadan DPI değiştirdi (9500, 42000, 1900), "değişti" dedi. Auto mode sınıflandırıcısı ilk denemeyi engelledi; kullanıcı açık onay verince geçti.
- Fare kademe göstergesi (2026-12-07): kademe renkleri `12 04 03` (kırmızı/mavi/yeşil/mor), etkin kademe `12 00` yanıtının 12. baytı,
  **1'den sayıyor** (G-Helper'daki gibi 0'dan değil; DPI düğmesine basılırken 3→4→1 görüldü). Fare penceresi açıkken 2 sn'de bir okunur;
  kullanıcı "farenin ışığıyla aynı" dedi. Kademe değiştirme `51 31 09 00 n` (n 1'den; 0 → `FF AA` red), kaydedilmez; pencerede
  kademe solundaki yuvarlak işarete tıklayınca geçer, kullanıcı doğruladı.
- Ad ve logo (2026-12-07): görünen ad **RGBlite** (`UI/Logo.cs` `AppName`; pencere başlığı, tepsi, menü, Product). Logo kodla çiziliyor
  (saydam zemin, arka plan karesi yok — kullanıcı istedi; mavi/sarı/pembe iç içe daireler, kesişimler çarpma karışımı: yeşil/lacivert/turuncu,
  üçünün kesişimi koyu yeşil, ortada "RGBlite"; küçük boyutlarda yazısız). `Assets/rgblite.ico`
  `RGBlite.exe --write-logo <yol.ico|yol.png>` ile üretilir, csproj `ApplicationIcon`.
- **Kurulum (2026-12-07, kullanıcı Program Files + iç adların RGBlite olmasını seçti):** `C:\Program Files\RGBlite` (RGBlite.exe +
  `OpenRGB\` alt klasörü), görevler `\RGBlite\OpenRGB Server` ve `\RGBlite\Autostart`, Başlat menüsü kısayolu, ayarlar `~/.rgblite`.
  Kurulum ve HER GÜNCELLEME: `tools\install.ps1` (Release derler → `publish\RGBlite`, sonra tek UAC onayıyla kopyalar, görevleri kaydeder,
  uygulamayı başlatır; sonuç `publish\install.log`). Kullanıcının UAC "Evet"i gerekir. Kaldırma: `tools\uninstall.ps1` (ayarlar kalır).
  Eski `\RGBlight\` görevleri silindi. Proje klasörü, csproj adı ve namespace `RGBlight` kaldı. Geliştirme: `bin\Debug\RGBlite.exe --editor`
  (kurulu kopyayı kapatıp), bitince install.ps1 ile kurulu kopyayı güncelle. Kullanıcı doğruladı: ışıklar çalışıyor, Başlat menüsü
  kısayolu pencereyi açıyor (2026-12-07). Gerçek açılışta kendiliğinden başlama henüz gözlenmedi.
- Dil (2026-12-09): arayüz Türkçe + İngilizce. Kaynak metin Türkçe, `L.T("…")` İngilizcesini `Core/Strings.cs` sözlüğünden verir
  (`L.F` biçimli, `L.Pct` yüzde). `AppConfig.Language` auto/tr/en (auto: Windows Türkçeyse Türkçe), tepsi menüsü "Dil / Language" kaydedip
  yeniden başlatır (`--restart`). Deneme: `--lang en` (kaydetmez). YENİ METİN EKLERKEN sözlüğe İngilizcesini de ekle. Kayıtlı tema/cihaz adları çevrilmez.
- GitHub (2026-12-09): https://github.com/epciloon/RGBlite, herkese açık, GPL-3.0. Commit yazarı `epciloon` + GitHub noreply adresi (depo git ayarında);
  gerçek e-posta ve alıcı seri numaraları geçmişten temizlendi (yerel yedek dal `backup-before-publish`, GÖNDERME). Notlara seri no / kişisel bilgi yazma.
- Açık işler: kısayol tuşları, oyun modu.

## Başlangıçta bilinmeyenler (çözüldü, bkz. HARDWARE.md)
1. Donanım: anakart, RAM, GPU, kasa fanları / RGB kontrolcüsü, klavye, fare
2. Windows 10 mu 11 mi
3. Şu an hangi RGB yazılımları kurulu ve en çok neyden şikâyetçi
4. Yukarıdaki özelliklerden hangileri öncelikli

## İlk adımlar
1. Donanımı tespit et (PowerShell: `Get-CimInstance Win32_BaseBoard`,
   `Get-CimInstance Win32_PhysicalMemory | select Manufacturer,PartNumber`,
   `Get-CimInstance Win32_VideoController`, `Get-PnpDevice -PresentOnly` ile USB HID cihazlar).
2. Kurulu RGB yazılımlarını ve arka plan servislerini listele.
3. Cihazların OpenRGB destek listesinde olup olmadığını kontrol et.
4. Kullanıcı onayıyla OpenRGB'yi kur, SDK sunucusunu aç, her cihaza test rengi gönder.
5. Çalışan cihazlar netleşince MVP: tepsi uygulaması + statik renk + profil kaydetme.

## Çalışma şekli
- Kullanıcı Türkçe konuşuyor; açıklamalar Türkçe, kod/yorumlar İngilizce olabilir.
- Her donanım testinde kullanıcıya LED'lerde ne gördüğünü sor; görsel doğrulama esas.

# Donanım envanteri (tespit: 2026-12-01)

## Sistem
- OS: Windows 11 Home, build 26300
- CPU: AMD Ryzen 7 7800X3D
- Anakart: Gigabyte B850 EAGLE WIFI7 ICE (BIOS F10a)

## RGB adayları
| Cihaz | Tanımlayıcı | Bağlantı | OpenRGB durumu |
|---|---|---|---|
| Anakart RGB (Gigabyte RGB Fusion 2, ITE) | USB 048D:5711 | USB HID | Belirsiz, test edilecek |
| RAM: G.SKILL Trident Z5 RGB **beyaz**, kit `F5-6400J3239G32GX2-TZ5RW` (2×32 GB, DDR5-6400 CL32 1.40V) | Kullanıcı teyitli | SMBus (PawnIO gerekli) | Test edilecek |
| GPU: Sapphire RX 9070 XT **Pure** | PCI 1002:7550, subsys 1DA2:3490 | I2C (GPU üzerinden) | Belirsiz |
| Kasa fanları + CPU fanı (ARGB) | Anakart ARGB başlıkları (Fusion 2) — kullanıcı teyitli | 5V ARGB | Anakart desteğine bağlı |
| Fare: ROG Keris II Origin | ROG Omni Receiver 0B05:1ACE | 2.4 GHz / BLE | Belirsiz |
| Klavye: ROG Strix Scope II 96 Wireless | ROG Omni Receiver 0B05:1ACE | 2.4 GHz / BLE | Belirsiz |

OpenRGB son kararlı sürüm: 1.1 (2026-10-16). 1.0rc2'den beri Windows'ta RAM / bazı anakartlar için
PawnIO sürücüsü + yönetici olarak çalıştırma gerekiyor. Cihaz listesi sayfası JS ile yüklendiği için
otomatik doğrulanamadı; kesin sonuç OpenRGB'nin kendi tespitiyle alınacak.

Kurulu kopya: `tools\OpenRGB\OpenRGB Windows 64-bit\` (portable, 2026-12-01)
- Kaynak: https://codeberg.org/OpenRGB/OpenRGB/releases/download/release_1.1/OpenRGB_1.1_Windows_64_8e16de2.zip
- SHA256: 63291726C6FC84EB479EF2EE752E97E1187F6CE9C49FD27EEE40DED588A8172A
- OpenRGB.exe imzasız (OpenRGB normalde imzasız dağıtılır). PawnIO sürücüsü **kurulu değil**
  (yalnızca PawnIOLib.dll ve .bin modülleri pakette) → SMBus/RAM erişimi şu an yok.

## OpenRGB 1.1 algılama sonucu (2026-12-01, PawnIO yok, yönetici değil)
Vendor servisleri durdurulmuş halde; algılanan kontrolcüler (CLI indeksleri bu sırayla):
- `0` Sapphire Radeon RX 9070 XT Pure — AMD ADL I2C üzerinden (PawnIO gerekmiyor)
- `1` ROG OMNI RECEIVER — USB HID (klavye + fare tek kontrolcü mü, görsel testle netleşecek)
- `2` B850 EAGLE WIFI7 ICE — Gigabyte Fusion 2 USB (ARGB fanlar buna bağlı)
- RAM: algılanmadı (beklenen; PawnIO gerekli)

### Görsel test sonuçları (kullanıcı teyitli, 2026-12-01)
| Kontrolcü / bölge | Fiziksel cihaz | Durum |
|---|---|---|
| `2` B850 → zone 0 `ARGB_V2_1` | Sağ yan 3× giriş fanı | ✅ çalışıyor |
| `2` B850 → zone 1 `ARGB_V2_2` | CPU soğutucu fanları | ✅ çalışıyor |
| `2` B850 → zone 2 `ARGB_V2_3` | Arka çıkış fanı | ✅ çalışıyor |
| `2` B850 → zone 3 `LED_C` | (1 LED, fiziksel karşılığı bilinmiyor) | ? |
| `0` Sapphire RX 9070 XT Pure (1 LED, Nitro Glow V3) | Ekran kartı | ✅ çalışıyor |
| `1` ROG OMNI RECEIVER (HID LampArray, 102 LED, "Keyboard") | Klavye | ✅ çalışıyor |
| — (kendi kodumuz, bkz. `docs/keris2-protocol.md`) | Fare (Keris II Origin) | ✅ Omni alıcı üzerinden doğrudan HID ile çalışıyor (OpenRGB 1.1 desteklemiyor) |
| `ENE DRAM` @ SMBus `0x71` (8 LED) | RAM, anakartta **sol** modül | ✅ PawnIO 2.2.0 + yönetici OpenRGB ile çalışıyor |
| `ENE DRAM` @ SMBus `0x73` (8 LED) | RAM, anakartta **sağ** modül | ✅ aynı |

- ARGB bölgeleri varsayılan olarak **0 LED** geliyor; renk gitmesi için yeniden boyutlandırma şart.
- **Kalibre edilmiş LED sayıları** (2026-12-01; OpenRGB `Configuration.json`'a kalıcı yazıldı):
  | Başlık | Donanım | LED |
  |---|---|---|
  | `ARGB_V2_1` | Kasa: Corsair 3500X, 3× RS120 ARGB (zincirleme, fan başına 8 — Corsair spec) | 24 |
  | `ARGB_V2_2` | Thermalright Phantom Spirit 120 SE ARGB (TL-C12B-S V2) — renk bloklarıyla görsel olarak ölçüldü | 9 |
  | `ARGB_V2_3` | Kasa arka fanı: 1× Corsair RS120 ARGB | 8 |
  Kalibrasyon aracı: `tools/argb-blocks.ps1` (bir bölgeyi N'lik renk bloklarıyla boyar).
- İki ayrı Omni alıcı var: `<klavye-alici-seri>` (klavye; MI_04 = LampArray) ve `<fare-alici-seri>` (fare; LampArray yok).
- Fare kabloyla: USB `0B05:1C0C` (seri `<fare-alici-seri>`). OpenRGB HID'i görüyor ama kontrolcü kaydetmiyor;
  1.1 detektör listesinde yalnızca "ASUS ROG Keris" / "Keris Wireless (AimPoint)" var, Keris II Origin yok.
- SDK üzerinden RESIZEZONE (1000, protokol v0) etkisiz göründü; CLI `--zone N --size M` ile çalıştı.

Not: `OpenRGB.exe --list-devices` stdout'a hiçbir şey yazmıyor; sonuçlar `%APPDATA%\OpenRGB\logs` altından okunuyor.
`%APPDATA%\OpenRGB` içinde Ağustos 2026'dan kalma eski bir OpenRGB yapılandırması mevcut.

## Kullanıcı öncelikleri (2026-12-01)
- **1 numaralı hedef:** tüm ARGB kasa fanları + CPU fanı + klavye + fare **senkronize** çalışsın.
- Şikâyet: Armoury Crate / GCC hatalı çalışıyor, klavye-fare renkleri senkronize edilemiyor, çok fazla servis.

## Çalışan RGB / çakışma riski olan yazılımlar
- **ASUS Armoury Crate** (6.7.6) + Aura Service, Aura SDK, ROG Live Service, LightingService,
  asus_framework, AacAmbientLighting, GameSDK Service — çok sayıda HAL (DRAM, VGA, MB, klavye, fare...)
- **GIGABYTE Control Center** (GCC) + RGB Fusion bileşenleri, EasyTuneEngineService, gdrv3 sürücüsü (çalışıyor)
- Corsair Device Control Service Bundle (kurulu, cihaz görünmüyor)
- Wallpaper Engine (RGB entegrasyonu olabilir), logi_lamparray_service (Windows Dynamic Lighting)
- Gereksiz görünen DRAM bileşenleri: Kingston, Patriot Viper, Holtek, ENE DRAM — kullanılan RAM G.Skill

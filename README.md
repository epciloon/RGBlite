<p align="center"><img src="docs/logo.png" width="160" alt="RGBlite logo"></p>

# RGBlite

A lightweight Windows tray app that drives all the RGB lighting of one PC as a single scene: case and CPU fans, RAM,
graphics card, keyboard and mouse in sync, with effects that flow from the case to the keyboard to the mouse.
It was written to replace Armoury Crate / Gigabyte Control Center on one specific gaming PC.

<p align="center"><img src="docs/screenshot.png" width="360" alt="RGBlite main window"></p>

> **Note:** the interface is in English and Turkish (it follows the Windows language; change it from the tray menu under
> "Language"). The keyboard and mouse drivers support only the devices listed below.

## Features

- Themes (saved effect + colors), drag to reorder, one click to switch
- 17 effects: static, breathing, color flow, wave, rainbow, starry night, comet, rain, fire, aurora, heartbeat, …
- **Screen color** effect (Ambilight-like): samples the screen with DXGI Desktop Duplication on the GPU, ~0.5 ms per frame
- Per-LED painting in a live device preview, scene layout editor (where each device sits in the case)
- Keyboard: smooth direct driver (~28 fps over the wireless receiver), battery level, key remapping and shortcuts
- Mouse: colors in sync, battery, DPI levels (edit, save, switch the active level)
- Tray icon, starts with Windows, lights off on shutdown and sleep
- Small footprint: measured about 0.65 % CPU, 0.12 % GPU, ~114 MB RAM (app + OpenRGB) with a game running

## Supported hardware

| Device | How |
|---|---|
| Motherboard ARGB headers, RAM, GPU | [OpenRGB](https://openrgb.org) SDK server (started by the app) |
| ASUS ROG Strix Scope II 96 Wireless (keyboard) | own HID driver over the ROG Omni receiver |
| ASUS ROG Keris II Origin (mouse) | own HID driver, wireless or wired — see [docs/keris2-protocol.md](docs/keris2-protocol.md) |

Anything OpenRGB supports should show up, but only the setup described in [HARDWARE.md](HARDWARE.md) has been tested.

## Install

Requirements: Windows 11 (the only tested version), [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

1. Download the OpenRGB 1.1 portable build (`OpenRGB_1.1_Windows_64_8e16de2.zip` from
   [OpenRGB releases](https://codeberg.org/OpenRGB/OpenRGB/releases)) and extract it so that
   `tools\OpenRGB\OpenRGB Windows 64-bit\OpenRGB.exe` exists.
2. For RAM lighting, install the [PawnIO](https://pawnio.eu) driver (OpenRGB needs it for SMBus access).
3. Run `tools\install.ps1`. It builds a Release copy and, after one administrator (UAC) prompt, installs it to
   `C:\Program Files\RGBlite`, registers two scheduled tasks (`\RGBlite\OpenRGB Server`: OpenRGB elevated for
   RAM access, started on demand; `\RGBlite\Autostart`: the app at logon, not elevated), adds a Start menu shortcut
   and starts the app. Run the same script to update.

Uninstall with `tools\uninstall.ps1` (as administrator). Settings are kept in `%USERPROFILE%\.rgblite`.

For development: `dotnet build src\RGBlight`, then `src\RGBlight\bin\Debug\net8.0-windows\RGBlite.exe --editor`
(close the installed copy first).

## Safety

- RAM and motherboard lighting are only accessed through OpenRGB; the app never writes to SMBus/I2C itself.
- No firmware is updated or flashed.
- The keyboard driver never sends the "save to flash" command; colors and key bindings live in the keyboard's memory
  and are re-sent by the app after a reconnect.
- The mouse only stores settings when you change a DPI value in the app.
- The keyboard and mouse commands were worked out from observing the devices and from G-Helper's open-source code.
  They work on the tested devices, but use them at your own risk.

## Credits

- [OpenRGB](https://codeberg.org/OpenRGB/OpenRGB) (GPL-2.0) — hardware access, run as a separate process
- [G-Helper](https://github.com/seerge/g-helper) (GPL-3.0) — reference for the ASUS keyboard/mouse protocol and key codes,
  and inspiration for the compact layout
- [OpenRGB.NET](https://github.com/diogotr7/OpenRGB.NET), [HidSharp](https://www.zer7.com/software/hidsharp),
  [WPF-UI](https://github.com/lepoco/wpfui), [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows)

Not affiliated with ASUS, Gigabyte, G.SKILL, Corsair or the OpenRGB project.

## License

[GPL-3.0](LICENSE)

---

**Türkçe özet:** RGBlite, bir oyun bilgisayarındaki tüm RGB ışıkları (fanlar, RAM, ekran kartı, klavye, fare) tek sahne
olarak senkron yöneten hafif bir tepsi uygulaması. Arayüz Türkçe ve İngilizce (Windows diline göre; tepsi menüsündeki "Dil" ile değişir). Kurulum için yukarıdaki adımlar: OpenRGB'yi
`tools\OpenRGB` altına çıkar, RAM için PawnIO kur, `tools\install.ps1` çalıştır.

# ROG Keris II Origin — protocol notes

Goal: control the mouse lighting ourselves (OpenRGB 1.1 has no driver for it).
Status: **unverified** for this device. Everything below comes from OpenRGB's
`AsusAuraMouseController` (Keris family) and must be confirmed with read-only queries first.

## Device IDs (observed on this PC)
- Wired: USB `0B05:1C0C`, serial `<fare-alici-seri>`
- 2.4 GHz: ROG Omni Receiver `0B05:1ACE`, serial `<fare-alici-seri>` (the keyboard has its own receiver `<klavye-alici-seri>`)

## Findings on this PC (2026-12-01)
Mouse receiver `<fare-alici-seri>`, interface MI_02 has three vendor collections (64-byte in/out, incl. report ID):
| Collection | Usage page | Report ID |
|---|---|---|
| COL01 | 0xFF02 | 0x01 |
| COL02 | 0xFF00 | 0x02 |
| COL03 | 0xFF01 | 0x03 |

Get-version on COL03 answers (Armoury Crate stopped):
```
TX: 03 12 00 …
RX: 03 12 00 00 00 08 00 07 00 05 07 00 02 FF FF 10 00 01 00 04 00 …
```
→ Same command set as OpenRGB's Aura mouse protocol, but report ID `0x03` and 63-byte payload
instead of report ID `0x00` + 64 bytes. Reply format not yet decoded (receiver vs mouse version unknown).
### ✅ Set color works (user-confirmed visually, 2026-12-01)
```
TX: 03 51 28 03 00 00 64 00 00 FF …   (zone=all, mode=static, brightness=100, R=00 G=00 B=FF) → bright blue
RX: echo of the same bytes
```
- Brightness scale is **0..100** (like AimPoint). `04` gave a very dim yellow.
- Not persistent: no save (`50 03`) was sent.
- Zones confirmed: `0` logo, `1` scroll wheel, `2` underglow, `3` all.
- Modes confirmed: `00` static, `01` breathing, `02` spectrum cycle (medium speed with speed byte = 0).
- **Streaming (software effects) works:** 160 static frames at 20 fps over 2.4 GHz,
  round-trip avg 4.8 ms (min 3.4, max 34.2), 0 lost; user saw a smooth rainbow.
  → The app can drive the mouse frame-by-frame in sync with OpenRGB devices.
  Tool: `tools/mouse-stream-test.ps1`.
- **Wired works too (user-confirmed green):** USB `0B05:1C0C`, interface MI_00, usage page `0xFF01`,
  65-byte reports, report ID `0x00` — i.e. exactly OpenRGB's classic Aura mouse format.
  ```
  TX: 00 12 00 …  → RX: 00 12 00 00 00 10 00 01 00 05 07 00 02 FF FF 00 00 00 00 04 …
  TX: 00 51 28 03 00 00 64 00 FF 00 …  → echo, mouse green
  ```
  Version reply differs from the receiver's (`08 00 07` vs `10 00 01`) — likely receiver FW vs mouse FW (unverified).
- Still unknown: speed/direction bytes, direct mode (`51 29`).

## Summary for the app driver
| Connection | Device | Interface / collection | Report ID | Report length |
|---|---|---|---|---|
| 2.4 GHz | `0B05:1ACE` (mouse receiver, serial `<fare-alici-seri>`) | MI_02 COL03, UP `0xFF01` | `0x03` | 64 |
| Wired | `0B05:1C0C` | MI_00, UP `0xFF01` | `0x00` | 65 |
Payload after the report ID is identical: `51 28 zone 00 mode brightness(0-100) R G B …`.
Pick the receiver by serial / by absence of the LampArray interface (MI_04) — the keyboard receiver has the same PID.

Tool: `tools/hid-query.ps1` (one report out, prints replies). `tools/hid-enum.ps1` lists collections.

## OpenRGB Aura mouse protocol (reference: Keris 0x195C / AimPoint 0x1A66/0x1A68)
Source: codeberg.org/OpenRGB/OpenRGB, `Controllers/AsusAuraUSBController/AsusAuraMouseController/`
- 65-byte output reports, byte 0 = report ID `0x00`. Interface 0, usage page `0xFF01` for Keris.
- Before each write OpenRGB drains pending input; after each write it reads a reply (10 ms timeout).
- Wireless receivers: no device-index prefix; only the version reply offset differs (13/14 vs 4).

| Command | Bytes | Persistent? |
|---|---|---|
| Get version | `00 12 00 …` | no (read-only) |
| Set zone mode/color | `00 51 28 zone 00 mode brightness R G B dir random speed …` | no (RAM) |
| Direct per-LED | `00 51 29 count 00 offset R G B …` (≤5 LEDs/packet) | no |
| **Save** | `00 50 03 …` | **yes — writes to device memory. Do not send during testing.** |

- zone: 0 logo, 1 scroll, 2 underglow, 3 all, 4 dock
- mode: 0 static, 1 breathing, 2 spectrum, 3 wave, 4 reactive, 5 comet, 6 battery
- brightness: 0..4 (Keris), 0..100 (AimPoint)

## Safety rules for this work
- Only `0x12` (version) until the reply format is confirmed.
- Then a single `0x51 0x28` static color (non-persistent). Never send `0x50 0x03` without explicit user approval.
- Never send unknown command bytes / fuzz. No firmware update commands.

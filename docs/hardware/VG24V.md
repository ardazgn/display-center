# ASUS VG24V (EDID AUS2420)

HDMI, 144 Hz. The capabilities string calls the model `VG24VQ`. Read on 2026-12-22 with `DisplayCenter.Probe`
(two runs, identical results).

**The readings below are reads only. Writes were tested separately on the same day, see [Write tests](#write-tests-2026-12-22). No meaning of a manufacturer code has been verified.**

## Capabilities string (raw)

```
(prot(monitor)type(lcd)model(VG24VQ)cmds(01 02 03 07 0C 4E F3 E3)vcp(02 04 05 08 0B 0C 10 12 14(01 04 05 06 08 0B) 16 18 1A 52 60(0F 11 12) 6C 6E 70 87 AC AE B6 C0 C6 C8 C9 CA F0(00 01) CC(00 01 02 03 04 0A 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 23 EF) 62FF)mswhql(1)mccs_ver(2.1)asset_eep(32)mpu_ver(01))
```

## Codes

Every advertised code plus every code in the feature catalog. "unsupported" means Windows reported
`ERROR_GRAPHICS_DDCCI_VCP_NOT_SUPPORTED`. Names marked "(unverified)" are what the catalog calls the code; nobody
has checked that the code does that on this monitor.

| Code | Advertised | Listed values | Current | Maximum | Name in the catalog / MCCS |
|---|---|---|---|---|---|
| `0x02` | yes |  | 255 (0x00FF) | 255 (0x00FF) | new control value |
| `0x04` | yes |  | 0 (0x0000) | 1 (0x0001) | factory reset |
| `0x05` | yes |  | 0 (0x0000) | 1 (0x0001) | luminance/contrast reset |
| `0x08` | yes |  | 0 (0x0000) | 1 (0x0001) | color reset |
| `0x0B` | yes |  | 50 (0x0032) | 65535 (0xFFFF) |  |
| `0x0C` | yes |  | 70 (0x0046) | 126 (0x007E) |  |
| `0x10` | yes |  | 12 (0x000C) | 100 (0x0064) | brightness |
| `0x12` | yes |  | 80 (0x0050) | 100 (0x0064) | contrast |
| `0x14` | yes | 01 04 05 06 08 0B | 5 (0x0005) | 11 (0x000B) | color-preset |
| `0x16` | yes |  | 100 (0x0064) | 100 (0x0064) | red-gain |
| `0x18` | yes |  | 100 (0x0064) | 100 (0x0064) | green-gain |
| `0x1A` | yes |  | 100 (0x0064) | 100 (0x0064) | blue-gain |
| `0x52` | yes |  | 0 (0x0000) | 255 (0x00FF) | active control |
| `0x60` | yes | 0F 11 12 | 17 (0x0011) | 3 (0x0003) | input |
| `0x62` | yes |  | 100 (0x0064) | 100 (0x0064) | volume |
| `0x6C` | yes |  | 50 (0x0032) | 100 (0x0064) |  |
| `0x6E` | yes |  | 50 (0x0032) | 100 (0x0064) |  |
| `0x70` | yes |  | 50 (0x0032) | 100 (0x0064) |  |
| `0x72` | **no** |  | unsupported |  | gamma |
| `0x87` | yes |  | 125 (0x007D) | 100 (0x0064) | sharpness |
| `0x8D` | **no** |  | 2 (0x0002) | 2 (0x0002) | mute |
| `0xAC` | yes |  | 27128 (0x69F8) | 65282 (0xFF02) | horizontal frequency |
| `0xAE` | yes |  | 14420 (0x3854) | 65535 (0xFFFF) | vertical frequency |
| `0xB6` | yes |  | 3 (0x0003) | 4 (0x0004) | technology type |
| `0xC0` | yes |  | 17912 (0x45F8) | 65535 (0xFFFF) | usage time |
| `0xC6` | yes |  | 111 (0x006F) | 65535 (0xFFFF) | application key |
| `0xC8` | yes |  | 18 (0x0012) | 65535 (0xFFFF) | controller id |
| `0xC9` | yes |  | 14 (0x000E) | 65535 (0xFFFF) | firmware level |
| `0xCA` | yes |  | 2 (0x0002) | 2 (0x0002) | osd enabled |
| `0xCC` | yes | 00 01 02 03 04 0A 05 06 07 08 09 0C 0D 11 12 14 1A 1E 1F 23 EF | 2 (0x0002) | 255 (0x00FF) | osd language |
| `0xDC` | **no** |  | 0 (0x0000) | 8 (0x0008) | asus.gamevisual (unverified) |
| `0xE0` | **no** |  | unsupported |  | asus.overdrive (unverified) |
| `0xE3` | **no** |  | unsupported |  | asus.crosshair (unverified) |
| `0xE4` | **no** |  | unsupported |  | asus.timer (unverified) |
| `0xE5` | **no** |  | unsupported |  | asus.shadow-boost (unverified) |
| `0xE6` | **no** |  | 1 (0x0001) | 1 (0x0001) | asus.blue-light (unverified) |
| `0xEA` | **no** |  | unsupported |  | asus.fps-counter (unverified) |
| `0xEE` | **no** |  | unsupported |  | asus.elmb (unverified) |
| `0xF0` | yes | 00 01 | 0 (0x0000) | 1 (0x0001) |  |
| `0xFF` | yes |  | 0 (0x0000) | 1 (0x0001) |  |

## Manufacturer codes compared with the PG32UCWM notes

The right column is what the code was observed to do on a ROG Swift PG32UCWM. It is **not** evidence of what it does here.

| Code | Here (read) | PG32UCWM notes |
|---|---|---|
| `0xDC` | 0 of 8 (not advertised) | GameVisual in low byte, colour gamut in high byte; presets 1-10 |
| `0xE6` | 1 of 1 (not advertised) | Blue light filter 0-4 |
| `0xF0` | 0 of 1, lists 00 01 | not described |
| `0xFF` | 0 of 1 | Firmware version / panel id |

## Things that do not fit the assumptions

- Apart from `0xF0` and `0xFF` the monitor advertises **no manufacturer codes at all**, and no `0xDC`. The
  application offers no ASUS features for it.
- `0x87` (sharpness) reads **125 with a maximum of 100**. A slider must cope with a current value above the maximum.
- Not advertised, but answering: `0x8D` (2 of 2, mute off), `0xDC` (0 of 8) and `0xE6` (1 of 1). The application
  ignores them. Whether they do anything is unknown.
- `0x60` reports a maximum of 3 while its values are `0F 11 12`; the maximum of an input source means nothing. It
  reads `0x11` (HDMI 1), matching the connection.
- The string ends `62FF)`, read as `62` and `FF`. The `CC` list repeats `23` and contains `EF`.
- The capabilities model name is `VG24VQ` while the EDID name is `VG24V`.
- No code read a maximum of 0 or the locked value `0xFE`.
- `0x72` (gamma) is unsupported.

## Write tests (2026-12-22)

These tests wrote standard codes only; **no ASUS-specific code has been tested.** The one input switch is described in [Input switch test](#input-switch-test-2026-12-22).

Direct writes to this monitor, each read back and then restored:

| Setting | Code | Written and restored |
|---|---|---|
| brightness | `0x10` | 12 -> 25 -> 12 |
| contrast | `0x12` | 80 -> 70 -> 80 |

In the app:

- The global hotkey Ctrl+Alt+PageUp moved both monitors by 10: this one 12 -> 22, the VG27VQM 8 -> 18.
- A profile with brightness, contrast and color preset put both monitors back. Only brightness differed from the
  profile, so only brightness was actually written; contrast and color preset writes were not exercised by it.

## Input switch test (2026-12-22)

The owner switched the input in the app from HDMI 1 to HDMI 2, where nothing was plugged in. The switch worked: the
screen went black. With no signal there, the monitor went back to HDMI 1 by itself. The app kept showing HDMI 2.
Read a little later with the probe, `0x60` was 17 (HDMI 1), so the monitor reports where it really is.

The app has since been changed to read the input again after a switch. That change has only been tried against
simulated monitors. How long the monitor takes to go back, and whether it answers while it is away, were not
measured.

Not tested: switching to an input that has a signal, switching back from the app, and any input switch on the
VG27VQM.

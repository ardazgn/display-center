# ASUS VG27VQM (EDID AUS27EA)

DisplayPort, 240 Hz. Read on 2026-12-22 with `DisplayCenter.Probe` (two runs, identical results).

**The readings below are reads only. Writes were tested separately on the same day, see [Write tests](#write-tests-2026-12-22) for the standard codes and [ASUS settings tried in the app](#asus-settings-tried-in-the-app-2026-12-22) for the manufacturer codes.**

## Capabilities string (raw)

```
(prot(monitor) type(LCD)model(VG27VQM) cmds(01 02 03 07 0C F3) vcp(02 04 05 08 10 12 14(05 06 08 0B) 16 18 1A 52 60(03 0F 11) 62 86(02 0B) 87(00 0A 14 1E 28 32 3C 46 50 5A 64) 8A 8D(01 02) 90AC AE B5(00 01) B6 C6 C8 CC(01 02 03 04 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 26 27) D6(01 05) DC(01 02 03 04 05 06 07 08) DF E0(00 01 02 03 04 05) E1(00 01) E2(00 01) E3(00 01 02 03 04 05 06) E4(00 01 02 03 04 05) E5(00 01 02 03) E6(00 01 02 03 04) E7(00 01) E8(01 02 03 04) E9(FE) EA(00 01 02) EB(00 01 02 03 04 05 06 07) EC(01) EFF0(00 01) F1(00 01) F2(FE) F3(FE) F4(FE) F5(FE) F6(FE) F8(01 02))mccs_ver(2.2)asset_eep(32)mpu(01)mswhql(1))
```

## Codes

Every advertised code plus every code in the feature catalog. "unsupported" means Windows reported
`ERROR_GRAPHICS_DDCCI_VCP_NOT_SUPPORTED`. Names of manufacturer codes are what the catalog calls them. Those marked
"(unverified)" have not been checked on this monitor; the others were tried later, see below.

| Code | Advertised | Listed values | Current | Maximum | Name in the catalog / MCCS |
|---|---|---|---|---|---|
| `0x02` | yes |  | 1 (0x0001) | 2 (0x0002) | new control value |
| `0x04` | yes |  | 0 (0x0000) | 1 (0x0001) | factory reset |
| `0x05` | yes |  | 0 (0x0000) | 1 (0x0001) | luminance/contrast reset |
| `0x08` | yes |  | 0 (0x0000) | 1 (0x0001) | color reset |
| `0x10` | yes |  | 8 (0x0008) | 100 (0x0064) | brightness |
| `0x12` | yes |  | 80 (0x0050) | 100 (0x0064) | contrast |
| `0x14` | yes | 05 06 08 0B | 5 (0x0005) | 11 (0x000B) | color-preset |
| `0x16` | yes |  | 98 (0x0062) | 100 (0x0064) | red-gain |
| `0x18` | yes |  | 92 (0x005C) | 100 (0x0064) | green-gain |
| `0x1A` | yes |  | 93 (0x005D) | 100 (0x0064) | blue-gain |
| `0x52` | yes |  | 0 (0x0000) | 255 (0x00FF) | active control |
| `0x60` | yes | 03 0F 11 | 15 (0x000F) | 20 (0x0014) | input |
| `0x62` | yes |  | 50 (0x0032) | 100 (0x0064) | volume |
| `0x72` | **no** |  | unsupported |  | gamma |
| `0x86` | yes | 02 0B | 2 (0x0002) | 12 (0x000C) |  |
| `0x87` | yes | 00 0A 14 1E 28 32 3C 46 50 5A 64 | 0 (0x0000) | 100 (0x0064) | sharpness |
| `0x8A` | yes |  | 100 (0x0064) | 100 (0x0064) | saturation |
| `0x8D` | yes | 01 02 | 2 (0x0002) | 2 (0x0002) | mute |
| `0x90` | yes |  | unsupported |  |  |
| `0xAC` | yes |  | 30556 (0x775C) | 2 (0x0002) | horizontal frequency |
| `0xAE` | yes |  | 24090 (0x5E1A) | 65535 (0xFFFF) | vertical frequency |
| `0xB5` | yes | 00 01 | 0 (0x0000) | 1 (0x0001) |  |
| `0xB6` | yes |  | 3 (0x0003) | 5 (0x0005) | technology type |
| `0xC6` | yes |  | 131 (0x0083) | 255 (0x00FF) | application key |
| `0xC8` | yes |  | 5 (0x0005) | 65302 (0xFF16) | controller id |
| `0xCC` | yes | 01 02 03 04 05 06 07 08 09 0A 0C 0D 11 12 14 1A 1E 1F 23 26 27 | 12 (0x000C) | 39 (0x0027) | osd language |
| `0xD6` | yes | 01 05 | 1 (0x0001) | 4 (0x0004) | power mode |
| `0xDC` | yes | 01 02 03 04 05 06 07 08 | 5 (0x0005) | 8 (0x0008) | asus.gamevisual |
| `0xDF` | yes |  | 514 (0x0202) | 65535 (0xFFFF) | mccs version |
| `0xE0` | yes | 00 01 02 03 04 05 | 3 (0x0003) | 5 (0x0005) | asus.overdrive |
| `0xE1` | yes | 00 01 | 0 (0x0000) | 1 (0x0001) |  |
| `0xE2` | yes | 00 01 | 1 (0x0001) | 1 (0x0001) |  |
| `0xE3` | yes | 00 01 02 03 04 05 06 | 0 (0x0000) | 5 (0x0005) | asus.crosshair |
| `0xE4` | yes | 00 01 02 03 04 05 | 0 (0x0000) | 5 (0x0005) | asus.timer |
| `0xE5` | yes | 00 01 02 03 | 0 (0x0000) | 3 (0x0003) | asus.shadow-boost |
| `0xE6` | yes | 00 01 02 03 04 | 0 (0x0000) | 5 (0x0005) | asus.blue-light |
| `0xE7` | yes | 00 01 | 0 (0x0000) | 1 (0x0001) |  |
| `0xE8` | yes | 01 02 03 04 | unsupported |  |  |
| `0xE9` | yes | FE | 0 (0x0000) | 1 (0x0001) |  |
| `0xEA` | yes | 00 01 02 | 0 (0x0000) | 2 (0x0002) | asus.fps-counter |
| `0xEB` | yes | 00 01 02 03 04 05 06 07 | unsupported |  |  |
| `0xEC` | yes | 01 | unsupported |  |  |
| `0xEE` | **no** |  | 0 (0x0000) | 1 (0x0001) | asus.elmb |
| `0xEF` | yes |  | 194 (0x00C2) | 194 (0x00C2) |  |
| `0xF0` | yes | 00 01 | 1 (0x0001) | 1 (0x0001) |  |
| `0xF1` | yes | 00 01 | 1 (0x0001) | 1 (0x0001) |  |
| `0xF2` | yes | FE | unsupported |  |  |
| `0xF3` | yes | FE | unsupported |  |  |
| `0xF4` | yes | FE | unsupported |  |  |
| `0xF5` | yes | FE | unsupported |  |  |
| `0xF6` | yes | FE | unsupported |  |  |
| `0xF8` | yes | 01 02 | 2 (0x0002) | 1 (0x0001) |  |

## Manufacturer codes compared with the PG32UCWM notes

The right column is what the code was observed to do on a ROG Swift PG32UCWM. It is **not** evidence of what it does here.

| Code | Here (read) | PG32UCWM notes |
|---|---|---|
| `0xDC` | 5 of 8, lists 01 02 03 04 05 06 07 08 | GameVisual in low byte, colour gamut in high byte; presets 1-10 |
| `0xE0` | 3 of 5, lists 00 01 02 03 04 05 | Overdrive |
| `0xE1` | 0 of 1, lists 00 01 | Power saving (0/1) |
| `0xE2` | 1 of 1, lists 00 01 | HDR mode, high byte = group, low byte = preset |
| `0xE3` | 0 of 5, lists 00 01 02 03 04 05 06 | Crosshair, 0 off, 7-15 styles (1-6 legacy set) |
| `0xE4` | 0 of 5, lists 00 01 02 03 04 05 | GamePlus timer 0-5 |
| `0xE5` | 0 of 3, lists 00 01 02 03 | Shadow Boost 0-4 |
| `0xE6` | 0 of 5, lists 00 01 02 03 04 | Blue light filter 0-4 |
| `0xE7` | 0 of 1, lists 00 01 | Display alignment 0/1 |
| `0xE8` | unsupported, lists 01 02 03 04 | Overlay position (move command, never answers reads) |
| `0xE9` | 0 of 1, lists FE | not described |
| `0xEA` | 0 of 2, lists 00 01 02 | FPS counter 0-2 |
| `0xEB` | unsupported, lists 00 01 02 03 04 05 06 07 | EZ-OSD key presses |
| `0xEC` | unsupported, lists 01 | Reset current mode (write 1) |
| `0xEE` | 0 of 1 (not advertised) | ELMB 0/1 |
| `0xEF` | 194 of 194 | ASUS VCP version, max = (version << 8) | revision; 0x0217 |
| `0xF0` | 1 of 1, lists 00 01 | not described |
| `0xF1` | 1 of 1, lists 00 01 | not described |
| `0xF2` | unsupported, lists FE | Aura |
| `0xF3` | unsupported, lists FE | KVM |
| `0xF4` | unsupported, lists FE | PiP/PbP mode |
| `0xF5` | unsupported, lists FE | PiP/PbP source |
| `0xF6` | unsupported, lists FE | PiP/PbP colour |
| `0xF8` | 2 of 1, lists 01 02 | OLED pixel-cleaning reminder, hours 0/2/4/8 |

## Things that do not fit the assumptions

- `0xEE` is **not advertised** but answers 0 of 1. It turned out to be ELMB, see
  [Reading session](#reading-session-with-asuss-program-2026-12-22).
- `0xE2` lists `00 01` and reads 1 of 1: a two-state setting. It cannot be the PG32UCWM's HDR preset register.
- `0xE3` lists `00`-`06`, the older crosshair style set, and reports a maximum of 5. The catalog names them Style 1
  to Style 6.
- `0xE5` lists 0-3 (PG32UCWM: 0-4).
- `0xE6` lists 0-4 but reports a **maximum of 5**. The app goes by the list, so it stops at 4. What 5 would do has
  not been tried.
- `0xEF` reads 194 (`0x00C2`), maximum the same. On the PG32UCWM the maximum is the ASUS VCP version (`0x0217`).
  Here the version byte would be 0, so the PG32UCWM's "version 2" meanings should not be assumed.
- `0xDC` lists 1-8 with no high-byte values and reads 5 (Racing in the PG32UCWM table).
- `0xF2`-`0xF6` list the single value `FE` and answer "unsupported". `0xE8`, `0xEB`, `0xEC` are advertised and cannot
  be read (presumably write-only commands).
- `0xF8` reads 2 with a maximum of 1. It lists `01 02`; it is not the OLED reminder's 0/2/4/8 hours.
- `0x90` is advertised but unsupported. The string writes `90AC` and `EFF0` without a space; the parser reads them as
  `90 AC` and `EF F0`.
- `0x87` (sharpness) reads 0 and lists 0, 10, ... 100 as values.
- `0x8A` (saturation) reads 100 of 100, and ASUS's own program shows "Renk Doygunluğu" (saturation) as 100. The app
  offers it as a standard setting. It was read only at that time; see [Owner's check](#owners-check-of-the-package-2026-12-22-evening).
- `0x60` lists `03 0F 11` (DVI, DisplayPort, HDMI) and reads `0x0F`, matching the connection.
- No code read a maximum of 0 and none read the locked value `0xFE`, so neither lock rule has been observed here.
- `0x72` (gamma) is unsupported.

## Write tests (2026-12-22)

These tests wrote standard codes only. **No input switch has been tested on this monitor.**

Direct writes to this monitor, each read back and then restored:

| Setting | Code | Written and restored |
|---|---|---|
| brightness | `0x10` | 8 -> 25 -> 8 |
| contrast | `0x12` | 80 -> 70 -> 80 |

In the app:

- The brightness slider of this monitor: 8 -> 24 -> 8.
- The global hotkey Ctrl+Alt+PageUp moved both monitors by 10: this one 8 -> 18, the VG24V 12 -> 22.
- A profile with brightness, contrast and color preset put both monitors back. Only brightness differed from the
  profile, so only brightness was actually written; contrast and color preset writes were not exercised by it.

## ASUS settings tried in the app (2026-12-22)

The owner changed each setting in Display Center while watching the screen. The registers were read afterwards.

| Setting | Code | Tried | Seen |
|---|---|---|---|
| blue light filter | `0xE6` | 4, then 0 | worked |
| Shadow Boost | `0xE5` | 3, then 0 | worked |
| overdrive | `0xE0` | 5, then 3 | worked |
| GameVisual | `0xDC` | Cinema, Scenery, then Racing | worked |
| crosshair | `0xE3` | styles 1 to 6 | all worked, including 6 although the reported maximum is 5 |
| on-screen timer | `0xE4` | timer values | worked; the durations are **minutes**, not seconds |
| FPS counter | `0xEA` | number and bar | both worked |

The blue light filter, Shadow Boost, overdrive and GameVisual registers read back at their old values.

Limits of this evidence:

- The crosshair shapes were not written down, so they keep the names Style 1 to Style 6.
- 30 and 60 were the timer values suggested to try. That 40, 50 and 90 are minutes too is inferred from the same scale.
- Not tested then: ELMB (`0xEE`, not advertised; tried later), the other GameVisual modes and input switching. Nothing ASUS-specific
  was tried on the VG24V, which lists none of these codes.

Open observation: after the first round the color preset (`0x14`) had changed from 5 (6500 K) to 11 (User 1) and the
gains from 98/92/93 to 100/100/100. The cause is unknown. The owner may have changed it, or a GameVisual change may
do it.

## Reading session with ASUS's program (2026-12-22)

The owner changed settings in ASUS DisplayWidget Center (DWC) while a read-only watcher polled the registers. Display
Center wrote nothing.

| Changed in DWC | Seen |
|---|---|
| ELMB on, then off | `0xEE` went 0 -> 1 -> 0 (maximum 1) |
| Dynamic Shadow Boost on, then off | `0xE5` went 0 -> 3 -> 0 (maximum 3) |
| color richness: Natural/sRGB, Vivid/DCI-P3, Wide Gamut | `0xDC` stayed 5 and its high byte stayed 0. The only change seen was saturation `0x8A` going from 100 to 50 |
| saturation back to 100 | `0x8A` followed (50, 98, 100) |

What the app does with this, for this model only:

- **ELMB:** `0xEE` is asked for although the monitor does not list it, and the setting is offered only if the read is
  answered. All settings are read again
  after it is written.
- **Shadow Boost:** level 3 is shown as "Dynamic"; 1 and 2 are the fixed levels.
- **Color gamut:** no register of its own was found, so there is no such setting.

Limits of this evidence:

- One owner, one monitor, one session. Nothing was written by Display Center in this session.
- What ELMB does to the picture, and which settings it locks or excludes here, was not observed.
- The saturation change with color richness was seen in two separate runs. In the first, brightness also went from 18
  to 65 between two polls; the cause is unknown.
- HDR mode, ICC sync, aspect control, variable refresh rate and frame rate boost were not examined.

## Owner's check of the package (2026-12-22, evening)

A package built from commit `dd67165`, on the owner's PC after a new sign-in.

The owner went through a list that included ELMB on and off, saturation, the schedule, the FPS counter over FiveM
and start with Windows, and reported that all of it worked. Nothing finer than that was written down. Afterwards
`0xEE` read 0. ELMB is therefore offered like any other setting.

The app's log shows that it started by itself after sign-in, and that frame rate measuring went from "no permission"
(error 5) before the new sign-in to running after it.

**Sharpness (`0x87`) is fixed while GameVisual is on Racing (`0xDC` = 5).** In that mode 13 writes of listed values
(10 to 100) were all sent without an error, but the register read back 0, also a while later, and reported a maximum
of 100. The owner then switched GameVisual to another mode (Scenery; a read-only
check then gave `0xDC` = 2, sharpness 20 and saturation 50)
and reports that sharpness does change there. Saturation (`0x8A`) changes in Racing too. ASUS manuals of sibling
models (VG27V series, VG35VQ) say the same of Racing mode; the VG27VQM's own manual was not checked.

The app therefore shows sharpness as locked, for this model only, while GameVisual reads 5, and does not write it.
The other modes were not gone through one by one.

Still not confirmed on this monitor:

- a saved profile surviving a restart (no profile was stored);
- a scheduled entry firing by itself at its time (the entry in force had been set by editing);
- what ELMB does to the picture, and which settings it locks or excludes.

# Display Center

Display Center is a Windows 11 tray app that changes your monitor's own settings, such as brightness, contrast and input source, over DDC/CI, so you do not have to use the buttons on the monitor. It shows the controls a monitor says it has, and it has extra, experimental controls for ASUS monitors.

Display Center is an independent project. It is not affiliated with, endorsed by or supported by ASUS, and it is not ASUS DisplayWidget Center.

## Screenshots

These are rendered by the app's demo mode with simulated monitors, not captured from real hardware.

| Quick panel | Monitor page |
|---|---|
| ![Quick panel with a brightness slider and an input selector for each monitor](docs/images/quick-panel.png) | ![Window showing the picture, color, input and sound settings of one monitor](docs/images/monitor-page.png) |

| Confirmation before switching inputs | Experimental ASUS settings |
|---|---|
| ![Dialog asking to confirm switching the input source](docs/images/input-confirmation.png) | ![ASUS settings, each marked as experimental](docs/images/experimental.png) |

## Features

### Standard settings

These use the standard DDC/CI codes, so they are not tied to a brand. Each one appears only if the monitor reports that it has it. See [Supported monitors](#supported-monitors) for what has been tried on real hardware.

- Brightness, contrast, sharpness and gamma
- Color temperature preset and red, green and blue gains
- Input source, with a confirmation before every switch
- Speaker volume and mute
- A quick panel on the tray icon with brightness and input for each monitor
- One slider for the brightness of all monitors, which keeps the difference between them
- Each change is read back from the monitor to check that it took effect (the input source cannot be checked this way)
- Model, connection, refresh rate, resolution and the raw capabilities string of each monitor
- English and Turkish, light and dark themes, Windows high contrast

Also:

- Profiles that save a set of settings and apply it again <!-- verify after merge -->
- Global hotkeys, with a short on-screen confirmation <!-- verify after merge -->
- Start with Windows <!-- verify after merge -->
- Only one running copy at a time <!-- verify after merge -->
- Automatic rescan when monitors are connected or removed, or the PC wakes up <!-- verify after merge -->

### ASUS settings (experimental)

GameVisual mode, blue light filter, Shadow Boost, ELMB, overdrive, crosshair, on-screen timer and FPS counter.

These use manufacturer-specific codes. **Nobody has yet checked what they do on any particular model**, so a control may do something other than its name says, or nothing at all. They are hidden until you turn on **Settings > Show experimental features**. Even then, a control appears only on an ASUS monitor that lists its code. The VG27VQM does not list ELMB, and the VG24V lists none of these, so it gets no ASUS settings.

The app never sends factory reset, color reset, power off, OSD language or key lock commands.

## Supported monitors

Any external monitor with working DDC/CI should be usable for the standard settings it reports. It has been tried on two:

| Monitor | Connection | Read | Written and verified on hardware |
|---|---|---|---|
| ASUS VG27VQM | DisplayPort | yes | brightness, contrast |
| ASUS VG24V | HDMI | yes | brightness, contrast |

**Only brightness and contrast writes have been verified on real hardware.** Everything else, including input switching, is covered by tests against simulated monitors only. The raw readings of both monitors are in [docs/hardware](docs/hardware).

Laptop screens do not speak DDC/CI. Display Center changes their brightness through Windows (WMI) instead. **This has not been tested on a laptop.**

## Install

You need Windows 11 on an x64 PC. You do not need to install .NET.

1. Download `DisplayCenter-<version>-win-x64.zip` from the Releases page of this repository.
2. Optionally compare its hash with the `.sha256` file: `Get-FileHash .\DisplayCenter-<version>-win-x64.zip`
3. Unzip it to a folder you want to keep it in. There is no installer.
4. Run `DisplayCenter.exe`.

The programs are not code signed, so Windows SmartScreen will probably say "Windows protected your PC". Choose **More info**, then **Run anyway**. If you would rather not, you can [build it yourself](#build-from-source).

### First run

The app starts in the notification area, without opening a window. If you do not see its icon, look under the `^` arrow on the taskbar.

- Click the icon for the quick panel.
- Right-click it to open the main window, scan for monitors or exit.
- `DisplayCenter.exe --show` also opens the main window at start.

To remove the app, exit it, delete the files you unzipped and delete the folder listed under [Where settings live](#where-settings-live).

## Turn on DDC/CI

DDC/CI is how the PC talks to the monitor. Many monitors have it on already; if not, open the monitor's own on-screen menu with its buttons, find the **DDC/CI** entry (often under a system or setup menu) and turn it on. Then choose **Scan for monitors** in Display Center.

## Switching inputs

**After you switch a monitor to another input, it stops showing this PC, and you may need the buttons on the monitor to get back.** DDC/CI may not work over this PC's cable while the monitor shows another input. The app asks for confirmation every time and marks the input it believes this PC is on. If the monitor's input auto-detection is on, the input it reports can be wrong.

Input switching has not been tested on real hardware yet.

## Troubleshooting

**A monitor shows "Not answering over DDC/CI".** Check that DDC/CI is on in the monitor's menu. Docks, adapters, USB-C hubs and KVM switches often do not pass DDC/CI through; try connecting the monitor straight to the PC.

**Brightness does not change, or is locked.** With HDR turned on, many monitors lock brightness and ignore changes. Turn HDR off in Windows settings or on the monitor. Some picture modes on the monitor lock settings too.

**Settings fail now and then.** Close ASUS DisplayWidget Center and other monitor control tools. Two programs talking to a monitor at once can cause errors. The app shows a warning while DisplayWidget is running.

**Values are out of date after using the monitor's buttons.** The app reads the settings again when you open the quick panel or return to the window, at most once every ten seconds. You can also scan for monitors.

**Controls are missing or wrong after a firmware update.** The app remembers each model's capabilities string. Exit the app, delete the `caps` folder under `%APPDATA%\DisplayCenter` and start it again.

**Something else.** Look at `%APPDATA%\DisplayCenter\log.txt`.

## Probe tool and monitor reports

`DisplayCenter.Probe.exe`, included in the zip, is a command line tool that shows what a monitor reports. Without a command it only reads.

```powershell
.\DisplayCenter.Probe.exe                    # list monitors and read their settings
.\DisplayCenter.Probe.exe --json report.json # the same, also saved as JSON
.\DisplayCenter.Probe.exe --watch            # show which codes change when you use the monitor's buttons
.\DisplayCenter.Probe.exe --help             # all commands
```

`--set` and `--restore` do write to the monitor, and only brightness and contrast.

Reports from other monitors are the way experimental settings become verified. Open an issue with the **Monitor report** template and attach the probe output. The report does not include the monitor's serial number or its Windows device path.

## Where settings live

Everything is in `%APPDATA%\DisplayCenter`:

- `settings.json`: your settings. When brightness is linked, it identifies each monitor by model and serial number (or Windows device path), so remove those before sharing the file.
- `caps\`: the capabilities string of each monitor model.
- `log.txt`: a small log. Monitors appear in it by model only.

<!-- verify after merge -->
<!-- Add the profiles file and the "start with Windows" registry entry to this section. -->

The single-file program also unpacks a few Windows display libraries to `%TEMP%\.net\DisplayCenter`. Demo mode uses `%TEMP%\DisplayCenter-demo` instead of your settings.

## Privacy

Display Center makes no network connections. It has no telemetry, no account and no update check.

To do its work it reads the list of connected displays and their EDID data from Windows, the Windows theme setting, and the names of running processes (to warn about DisplayWidget).

## Build from source

You need Windows and the .NET 10 SDK.

```powershell
dotnet build DisplayCenter.slnx
dotnet test --solution DisplayCenter.slnx
powershell -ExecutionPolicy Bypass -File build\publish.ps1   # tests, self-contained exes, zip, SHA-256
```

Build output goes to `%USERPROFILE%\.build\display-center`, outside the source folder; set `DISPLAYCENTER_ARTIFACTS` to change that. `publish.ps1` puts the package in `%USERPROFILE%\.build\display-center-publish` unless you pass `-Output`.

Two environment variables help during development:

- `DISPLAYCENTER_DEMO=1` uses simulated monitors and touches no hardware.
- `DISPLAYCENTER_DRY_RUN=1` uses the real monitors but sends no writes.

```powershell
$env:DISPLAYCENTER_DEMO = '1'
dotnet run --project src/DisplayCenter.App -- --show
```

[docs/architecture.md](docs/architecture.md) describes how the code is organised and how to verify a feature on a model.

## Credits

The protocol notes of [feffelicious/display-toolkit](https://github.com/feffelicious/display-toolkit) (MIT) were used as a reference for the ASUS codes and for how monitors behave over DDC/CI. No code was copied from it.

## License

[MIT](LICENSE). ASUS, TUF, ROG and the names of ASUS features are trademarks of their owner and are used here only to say what the app works with.

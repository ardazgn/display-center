# Display Center

Display Center is a Windows 11 tray app that changes your monitor's own settings, such as brightness, contrast and input source, over DDC/CI, so you do not have to use the buttons on the monitor. It shows the controls a monitor says it has, and it has extra controls for ASUS monitors, experimental on models where nobody has checked them.

Display Center is an independent project. It is not affiliated with, endorsed by or supported by ASUS, and it is not ASUS DisplayWidget Center.

## Screenshots

These are rendered by the app's demo mode with simulated monitors, not captured from real hardware.

| Quick panel | Monitor page |
|---|---|
| ![Quick panel with a brightness slider and an input selector for each monitor, and a button for each profile](docs/images/quick-panel.png) | ![Window showing the picture, color, input and sound settings of one monitor](docs/images/monitor-page.png) |

| Profiles |
|---|
| ![Profiles page listing three profiles, each with its settings and a shortcut box](docs/images/profiles.png) |

| Confirmation before switching inputs | ASUS settings |
|---|---|
| ![Dialog asking to confirm switching the input source](docs/images/input-confirmation.png) | ![ASUS settings of the VG27VQM: picture mode, filters, ELMB, overdrive, crosshair, timer and FPS counter](docs/images/asus.png) |

| Schedule |
|---|
| ![Schedule page with a day entry at 08:00 and a night entry at 21:00, each with its brightness and blue light level](docs/images/schedule.png) |

| Screen tools: the FPS counter |
|---|
| ![Screen tools page showing the FPS counter card with a preview and its settings](docs/images/screen-tools.png) |

## Features

### Standard settings

These use the standard DDC/CI codes, so they are not tied to a brand. Each one appears only if the monitor reports that it has it. See [Supported monitors](#supported-monitors) for what has been tried on real hardware.

- Brightness, contrast, sharpness, saturation and gamma
- Color temperature preset and red, green and blue gains
- Input source, with a confirmation before every switch
- Speaker volume and mute
- A quick panel on the tray icon with brightness and input for each monitor
- One slider for the brightness of all monitors, which keeps the difference between them
- Each change is read back from the monitor to check that it took effect (the input source cannot be checked at once, so it is read again for about a minute; see [Switching inputs](#switching-inputs))
- Model, connection, refresh rate, resolution and the raw capabilities string of each monitor
- English and Turkish, light and dark themes, Windows high contrast

### Profiles

A profile is a named set of settings, such as brightness and color temperature for the night. A new profile starts from what the monitors are set to now; you tick what it should change. Brightness, contrast and color temperature are ticked to begin with, and so is GameVisual mode where the app offers it, because a monitor's picture mode affects the other settings. A profile never contains the input source.

Apply a profile from the Profiles page, the quick panel, the tray menu or a hotkey. You can also pick one under **Settings** as **Profile at start**: it is applied each time Display Center starts, and while the schedule is on, the brightness and blue light level of the entry in force come first. Only settings that differ are written. The app then reads them again and tells you which ones did not take. Settings for a monitor that is not connected are kept.

The profile applied last stays selected when you or the schedule change brightness or another setting afterwards. The Profiles page then says that its settings have changed, and applying it again sets them back.

### Schedule

Lower the brightness or turn on the blue light filter at set times. Each entry has a time, weekdays, and either a brightness and a blue light filter level (one of them is enough) or a profile to apply, for all monitors or chosen ones. **Create a day and night example** on the empty page gives two entries to edit; nothing is applied until you turn the schedule on.

- An entry holds until the next one and is applied **once**, at its time. What you change by hand afterwards stays until the next entry.
- If the time passed while the app was closed or the PC was asleep or off, only the newest missed entry is applied, once, after the monitors have been read. A monitor that was not connected or not answering gets the entry in force when it comes back.
- Turning the schedule or an entry on applies the entry in force now. Adding and editing entries change nothing; **Try now** does.
- Times are local wall clock time. A time that daylight saving skips runs right after the jump; one that happens twice runs once.
- Only settings that differ are written, and they are read back. Inputs, power and resets cannot be scheduled. The blue light filter is set only where the app offers it; other monitors just get the brightness.
- The tray menu shows the next entry and has **Pause until tomorrow**; entries that fall in the pause are skipped.
- The app has to be running, so turn on **Start with Windows** if you rely on it. It does not wake the PC.

The owner tried the schedule on the two monitors listed under [Supported monitors](#supported-monitors) and reported that it worked. An entry firing by itself at its time on real monitors has not been confirmed; that part has only been tried with a simulated clock.

### Screen tools

A crosshair, a timer and an FPS counter that Display Center draws on the screen itself, so they work with any monitor. All are off until you turn them on under **Screen tools** or in the tray menu. Clicks go through them and they never take the focus.

- **Crosshair**: cross, dot, T, circle or circle with dot, in any color, with size, thickness, center gap, outline and opacity, at the center of the monitor you choose, with an offset in pixels. Sizes are physical pixels, so Windows scaling does not change them. On a screen with an even number of pixels, an even thickness (for a dot or circle, an even size) is exactly centered; an odd one is half a pixel off.
- **Timer**: counts down or up, from 1 second to 24 hours, at one of nine places on a monitor. At the end it changes color and, if you like, plays a Windows sound. Time spent asleep counts. A running timer is not remembered after the app exits.
- **FPS counter**: frames per second of the program in front, and if you like the frame time and the 1% low, at the top left of that program's monitor (or anywhere you put it). By default it appears only for programs that look full screen; **Show for any program** lifts that. It needs a permission, described [below](#permission-for-the-fps-counter).

Limits:

- They are **not visible over exclusive full screen**. Set the game to borderless or windowed.
- **Some games do not allow an external crosshair, and their anti-cheat may flag it.** Check the game's rules. Display Center does not hook, inject into or read other programs, and does not try to hide its windows from them or from screen capture; that is no promise that a game accepts them. A monitor's built-in crosshair is drawn by the monitor.
- Another window that is also "always on top" can cover them for a few seconds.
- If the chosen monitor is not connected, they appear on the primary one until it is back.
- An overlay on top of a borderless game can make Windows compose the picture instead of showing the game's frames directly, which may add a little delay. This has not been measured.

The FPS counter in particular:

- "Looks full screen" is a guess: the window covers its monitor and has no title bar. Full screen video passes it too, and a game in an ordinary window does not.
- It hides when there are no numbers, and shortly after the program leaves the front, for example when you click a window on another monitor.
- Vulkan and OpenGL games, and some games running as administrator, may give no numbers. The counter then stays hidden. See [Frame rate](#frame-rate---fps) for what the numbers mean.
- It has been tried over one game on real hardware (FiveM), where the owner reported that it worked.

#### Permission for the FPS counter

Windows lets only administrators and members of the group **Performance Log Users** read the frame events the counter is made from. If your account is neither, the card says so and offers **Allow…**. After you confirm, the app runs Windows' own `net localgroup` command as administrator to add your account to that group; Windows asks for approval and names the Net command. Nothing of Display Center itself runs as administrator. Then sign out of Windows and sign in again.

Members of the group can read performance data and event traces of the whole PC, not only frame events, so decide whether you want that. To undo it, run this in a terminal opened as administrator, then sign out and in:

```powershell
net localgroup "Performance Log Users" "COMPUTER\name" /delete
```

Windows translates the group's name, and the app's confirmation shows the command with the names of your PC.

Measuring as a plain member of the group, without administrator rights, has worked on the one PC it was tried on, after signing out and in.

### Hotkeys

| Default | Action |
|---|---|
| `Ctrl+Alt+D` | Open or close the quick panel |
| `Ctrl+Alt+PageUp` | Brightness up on all monitors |
| `Ctrl+Alt+PageDown` | Brightness down on all monitors |

You can change or remove these under **Settings**, and also assign hotkeys to "next profile", to each profile, to switching a monitor's input (which still asks before it switches), to the crosshair (on or off), the timer (start or pause, reset, show or hide) and the FPS counter (show or hide). Ctrl+Alt is the same as AltGr, so a Ctrl+Alt combination that types a character on any of your keyboard layouts cannot be used, and a default that does is left out. A combination that another program already holds is reported beside its box.

Brightness hotkeys move every monitor by the brightness step (10 by default), keeping the difference between them. The first press after a pause reads the brightness again, so a change made with the monitor's buttons is taken into account.

After a hotkey changes something, a short confirmation appears at the bottom of the screen where the mouse pointer is. It takes neither focus nor clicks, and you can turn it off under **Settings**.

### Running in the background

- **Start with Windows** is off until you turn it on under **Settings**. It starts the app in the notification area. If you disable it in Task Manager, the app leaves it disabled.
- Only one copy runs per Windows user. Starting it again opens the quick panel of the running one, or the main window with `--show`.
- The app looks for monitors again when the display setup changes, when a monitor is connected or removed, and after the PC wakes up or is unlocked. After waking or unlocking, it keeps asking monitors that are slow to answer for about half a minute.

### ASUS settings

GameVisual mode, blue light filter, Shadow Boost, ELMB, overdrive, crosshair, on-screen timer and FPS counter.

These use manufacturer-specific codes, so what a code does has to be checked on each model. A control appears only on an ASUS monitor that lists its code.

- **VG27VQM:** all of them have been tried on the monitor and are shown like any other setting. ELMB, which the monitor does not list, was identified while ASUS's own program switched it and was then switched on and off from Display Center. The top Shadow Boost level is the dynamic one and is named so. Of the GameVisual modes only Cinema, Scenery and Racing were tried. The timer durations are minutes. Which crosshair number draws which shape was not written down, so they are named by number.
- **Known limit on the VG27VQM:** sharpness is fixed while GameVisual is on Racing, so the app shows it as locked then. It changes in another mode; the modes were not all tried.
- **VG24V:** it lists none of these codes, so it gets no ASUS settings.
- **Other ASUS models:** nobody has checked these settings, so a control may do something other than its name says, or nothing at all. They are marked as experimental and hidden until you turn on **Settings > Show experimental features**.

The app never sends factory reset, color reset, power off, OSD language or key lock commands.

## Supported monitors

Any external monitor with working DDC/CI should be usable for the standard settings it reports. It has been tried on two:

| Monitor | Connection | Read | Written and verified on hardware |
|---|---|---|---|
| ASUS VG27VQM | DisplayPort | yes | brightness, contrast, GameVisual (three modes), blue light filter, Shadow Boost, ELMB, overdrive, crosshair, on-screen timer, FPS counter, saturation |
| ASUS VG24V | HDMI | yes | brightness, contrast |

**Settings that are not in the table have not been verified on real hardware.** On both monitors brightness and contrast were written, read back and put back. Brightness was also changed through the app: with the slider (VG27VQM), with the global hotkeys and by applying a profile. The ASUS settings of the VG27VQM were tried in the app while watching the screen. One input switch was tried on the VG24V (see [Switching inputs](#switching-inputs)). ELMB and saturation were later tried on the VG27VQM by the owner, who reported that they worked. Sharpness on that monitor changes only outside the Racing mode. Other settings, including color temperature, have only been tried against simulated monitors. The readings and write tests of both monitors are in [docs/hardware](docs/hardware).

Laptop screens do not speak DDC/CI. Display Center changes their brightness through Windows (WMI) instead. **This has not been tested on a laptop.**

## Install

You need Windows 11 on an x64 PC. You do not need to install .NET.

1. Download `DisplayCenter-<version>-win-x64.zip` from the Releases page of this repository. It holds the app, its licence and the third-party notices.
2. Optionally compare its hash with the `.sha256` file: `Get-FileHash .\DisplayCenter-<version>-win-x64.zip`
3. Unzip it to a folder you want to keep it in. There is no installer.
4. Run `DisplayCenter.exe`.

The programs are not code signed, so Windows SmartScreen will probably say "Windows protected your PC". Choose **More info**, then **Run anyway**. If you would rather not, you can [build it yourself](#build-from-source).

### First run

The app starts in the notification area, without opening a window. If you do not see its icon, look under the `^` arrow on the taskbar.

- Click the icon for the quick panel.
- Right-click it to open the main window, scan for monitors or exit.
- `DisplayCenter.exe --show` also opens the main window at start.

To remove the app:

1. Turn off **Start with Windows** under **Settings**, if you turned it on.
2. Exit the app from the tray menu.
3. Delete the files you unzipped.
4. Delete the `%APPDATA%\DisplayCenter` folder (settings and profiles) and, if present, `%TEMP%\.net\DisplayCenter`.

If you have already deleted the program, remove the `DisplayCenter` value under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run` in Registry Editor.

## Turn on DDC/CI

DDC/CI is how the PC talks to the monitor. Many monitors have it on already; if not, open the monitor's own on-screen menu with its buttons, find the **DDC/CI** entry (often under a system or setup menu) and turn it on. Then choose **Scan for monitors** in Display Center.

## Switching inputs

**After you switch a monitor to another input, it stops showing this PC, and you may need the buttons on the monitor to get back.** DDC/CI may not work over this PC's cable while the monitor shows another input. The app asks for confirmation every time and marks the input it believes this PC is on. If the monitor's input auto-detection is on, the input it reports can be wrong.

After a switch the app reads the input again several times over about a minute and shows what the monitor reports. A monitor that does not answer while it is away is left as shown. If it reports that it is back on the input it came from, the app says so under the input selector.

One switch has been tried on real hardware: on the VG24V, from HDMI 1 to HDMI 2 with nothing plugged into HDMI 2. The screen went black and the monitor went back to HDMI 1 by itself. Switching to an input that has a signal, switching back from the app and any input switch on the VG27VQM have not been tested. The reading again after a switch, added after that test, has only been tried against simulated monitors.

## Troubleshooting

**A monitor shows "Not answering over DDC/CI".** Check that DDC/CI is on in the monitor's menu. Docks, adapters, USB-C hubs and KVM switches often do not pass DDC/CI through; try connecting the monitor straight to the PC.

**Brightness does not change, or is locked.** With HDR turned on, many monitors lock brightness and ignore changes. Turn HDR off in Windows settings or on the monitor. Some picture modes on the monitor lock settings too.

**Settings fail now and then.** Close ASUS DisplayWidget Center and other monitor control tools. Two programs talking to a monitor at once can cause errors. The app shows a warning while DisplayWidget is running.

**Values are out of date after using the monitor's buttons.** The app reads the settings again when you open the quick panel or return to the window, at most once every ten seconds, and reads brightness again when you start pressing a brightness hotkey. You can also scan for monitors.

**Controls are missing or wrong after a firmware update.** The app remembers each model's capabilities string. Exit the app, delete the `caps` folder under `%APPDATA%\DisplayCenter` and start it again.

**Something else.** Look at `%APPDATA%\DisplayCenter\log.txt`.

## Probe tool and monitor reports

`DisplayCenter.Probe.exe` is a command line tool that shows what a monitor reports. It is a separate download on the Releases page, `DisplayCenter.Probe-<version>-win-x64.zip`, with its own `.sha256` file. Without a command it only reads.

```powershell
.\DisplayCenter.Probe.exe                    # list monitors and read their settings
.\DisplayCenter.Probe.exe --json report.json # the same, also saved as JSON
.\DisplayCenter.Probe.exe --watch            # show which codes change when you use the monitor's buttons
.\DisplayCenter.Probe.exe --help             # all commands
```

`--set` and `--restore` do write to the monitor, and only brightness and contrast.

### Frame rate (`--fps`)

```powershell
.\DisplayCenter.Probe.exe --fps        # until Ctrl+C
.\DisplayCenter.Probe.exe --fps 30     # for 30 seconds
```

Once a second this prints the frames per second, the average frame time and the 1% low of the program in the foreground. Start it, then switch to the game. The 1% low is the average of the slowest 1% of frame times in the last ten seconds, written as a frame rate.

It listens to the events Windows itself raises when a program presents a frame (Event Tracing for Windows). Nothing is injected into games and nothing in them is read. Windows allows this only to administrators and to members of the **Performance Log Users** group. Without that permission the command says so and measures nothing. To add your account, run `Add-LocalGroupMember -SID S-1-5-32-559 -Member "$env:USERDOMAIN\$env:USERNAME"` in an administrator PowerShell, then sign out and in again. The group also lets its members collect other performance data and event traces on the PC, so decide whether you want that.

Limits:

- **Only Direct3D 9, 10, 11 and 12 programs are measured** (the DXGI and Direct3D 9 events). Vulkan and OpenGL are not measured in this version, unless the graphics driver happens to show them through DXGI.
- A presented frame is not always a displayed frame: with vertical sync off, the monitor may never show some of them.
- Frames made by frame generation (DLSS, FSR, driver features) may not be counted the way you expect.
- Programs that draw in a second process, such as browsers, show no data.

The probe's measuring was first tried on real hardware run as administrator, with one game (FiveM, through DXGI), for 90 seconds, at mostly 200 to 235 FPS, which the owner of the PC says matched the game's own counter. Later the app measured as a group member without administrator rights. No other game and no Direct3D 9 program has been tried.

Reports from other monitors are the way experimental settings become verified. Open an issue with the **Monitor report** template and attach the probe output. The report does not include the monitor's serial number or its Windows device path.

## Where settings live

Your files are in `%APPDATA%\DisplayCenter`:

- `settings.json`: your settings, including hotkeys. Linked brightness and input hotkeys identify monitors by model and serial number (or Windows device path); a screen tool put on a particular monitor stores that monitor's Windows device path.
- `profiles.json`: your profiles. **It contains the serial numbers (or device paths) of your monitors.**
- `schedule.json`: your schedule and which entry was applied last. It also contains serial numbers or device paths.
- `caps\`: the capabilities string of each monitor model.
- `log.txt`: a small log. Monitors appear in it by model only.

Remove the serial numbers before you share `settings.json`, `profiles.json`, `schedule.json` or the `.bak` copies the app makes of a damaged one.

Outside that folder:

- **Start with Windows** is the value `DisplayCenter` under `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`. It exists only while the setting is on.
- The single-file programs unpack a few libraries under `%TEMP%\.net`.
- Demo mode uses `%TEMP%\DisplayCenter-demo` instead of your settings and does not touch the registry value.

## Privacy

Display Center makes no network connections. It has no telemetry, no account and no update check.

To do its work it reads:

- the list of connected displays and their EDID data, and the monitors' settings over DDC/CI (or WMI for a laptop screen)
- the Windows theme setting and your installed keyboard layouts (to check hotkeys)
- the names of running processes (to warn about DisplayWidget)
- its own **Start with Windows** entry

While the FPS counter is on, it also reads the foreground window (its size, monitor and program name) and the events Windows raises when any program presents a frame: which process and when. They are kept in memory for a few seconds to work out the numbers. Nothing is stored or sent.

It is told by Windows about its own hotkeys and about display, device, power and unlock events. It does not watch other key presses. It puts text on the clipboard only when you press **Copy**.

## Build from source

You need Windows and the .NET 10 SDK.

```powershell
dotnet build DisplayCenter.slnx
dotnet test --solution DisplayCenter.slnx
powershell -ExecutionPolicy Bypass -File build\publish.ps1   # tests, self-contained exes, two zips, SHA-256
```

Build output goes to `%USERPROFILE%\.build\display-center`, outside the source folder; set `DISPLAYCENTER_ARTIFACTS` to change that. `publish.ps1` puts the packages in `%USERPROFILE%\.build\display-center-publish` unless you pass `-Output`.

Two environment variables help during development:

- `DISPLAYCENTER_DEMO=1` uses simulated monitors and sends nothing to hardware. The screen tools still draw on your real screen, and the FPS counter still measures if the account may; the **Allow…** button does nothing.
- `DISPLAYCENTER_DRY_RUN=1` uses the real monitors but sends no writes.

```powershell
$env:DISPLAYCENTER_DEMO = '1'
dotnet run --project src/DisplayCenter.App -- --show
```

[docs/architecture.md](docs/architecture.md) describes how the code is organised and how to verify a feature on a model.

## Credits

The protocol notes of [feffelicious/display-toolkit](https://github.com/feffelicious/display-toolkit) (MIT) were used as a reference for the ASUS codes and for how monitors behave over DDC/CI. No code was copied from it.

## License

[MIT](LICENSE) covers the source of this project. The released programs also contain Microsoft files under their own terms; see `THIRD-PARTY-NOTICES.txt` in each zip.

ASUS, TUF, ROG and the names of ASUS features are trademarks of their owner and are used here only to say what the app works with.

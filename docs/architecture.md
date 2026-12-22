# Architecture

## Layers

| Project | Contents | May depend on |
|---|---|---|
| `src/DisplayCenter.Core` | DDC/CI, monitor discovery, capabilities parsing, feature catalog, write policy, sessions, profiles, hotkey rules, settings, frame rate measurement | Windows APIs and WMI; no UI framework |
| `src/DisplayCenter.App` | WPF tray app: view models, views, themes, localization, demo mode, snapshots | Core |
| `tools/DisplayCenter.Probe` | Console tool to inspect monitors | Core |
| `tests/` | xUnit v3 tests, all against simulated monitors and fakes | the above |

A change from the UI travels down one path:

```
View -> ViewModel -> MonitorSession -> DdcWorker -> ResilientChannel -> GuardedChannel -> IDdcChannel
                                                                        (write policy)    Dxva2DdcChannel (real monitor)
                                                                                          WmiBrightnessChannel (laptop panel)
                                                                                          SimulatedMonitor (tests, demo)
```

`MonitorService` (App) owns one `MonitorSession` per monitor and keeps sessions alive across rescans. `AppHost` builds everything; there is no dependency injection container.

## Threading

- Each monitor has its own `DdcWorker`: one background thread and a serial queue. All DDC/CI traffic for that monitor runs there, so calls never overlap and a slow monitor does not hold up another.
- Work with the same key coalesces: while a slider is dragged, only the newest value waiting is written.
- `ResilientChannel` leaves at least 40 ms between calls, retries failed calls and reopens a stale handle once.
- `MonitorSession` is thread safe. It raises `ValueChanged` on the caller's thread or on the worker, so handlers post to the UI thread and then read the current snapshot.
- View models live on the UI thread. Enumerating, opening and closing monitors happens off it.

## Screen tools

The crosshair and the timer are drawn by the app itself and involve no DDC/CI.

- `Core/Overlay` holds what needs no UI: settings and their limits, centring and the nine places, the crosshair drawn pixel by pixel, and `CountdownTimer`.
- The timer keeps only a start time and reads `IElapsedClock` when asked. The real clock is `QueryInterruptTime`, which is monotonic and includes sleep and hibernation.
- `ScreenToolsViewModel` owns the settings and the running timer. `OverlayPresenter` turns them into windows: one `OverlaySlot` per tool, which has a window only while the tool is on and redraws only when its key (settings, text, screen) changes.
- `OverlayWindow` is a plain layered window that is handed a `PixelImage` with a position and size in physical pixels (`UpdateLayeredWindow`). It is not a WPF window, so scaling never resamples the picture.
- Screens are read again on display, device, resume and unlock messages and on `WM_DPICHANGED`. A chosen monitor is stored by its device path; while it is away the primary monitor is used.

For another overlay (such as a frame counter): give it settings with an `OverlayPlacement`, a slot in `OverlayPresenter` that renders its picture (`TimerImage` draws text on a panel), and a card built from the row view models in `ViewModels/OverlayParts.cs`, whose templates are in `Views/OverlayTemplates.xaml`.

## Safety

- `WritePolicy` is default deny. A VCP code can be written only if it is listed there, within its value range. Manufacturer codes are writable only on ASUS monitors. Resets, power mode, OSD language, OSD key presses and the toggle registers are not listed, and nothing can add them at run time.
- The input source needs a confirmation passed with each individual write. It cannot be checked at once, so the session reads it again for about a minute, one attempt each time; a monitor that does not answer meanwhile changes nothing.
- Every channel is wrapped in `GuardedChannel`, including the probe's. The raw hardware channel is internal to Core.
- Showing a value never writes: `UserSlider` and the other controls report only what the user did.
- `DISPLAYCENTER_DRY_RUN=1` applies the policy and then drops the write. `DISPLAYCENTER_DEMO=1` uses simulated monitors and separate settings.

## Frame rate

`Core/Frames` measures the frame rate of the foreground program. It only reads, and the app does not use it yet; `DisplayCenter.Probe --fps` does.

```
ETW session -> EtwFrameSource (IFrameSource) -> FrameRateMonitor -> ProcessFrameTable -> FrameStatistics
               PresentDecoder                   TargetSelector <- IForegroundWindows
```

- `EtwFrameSource` runs a real-time session named `DisplayCenter-FrameRate` with the present events of DXGI and Direct3D 9 only. The trace calls are behind `IEtwApi`, so the session's life is tested without one. `PresentDecoder` records the event ids and payload layouts.
- Presents arrive on the source's thread, up to about a quarter of a second late. `FrameRateMonitor.Poll` is called from one thread and returns the source's state, the target and its numbers.
- Starting needs administrator rights or "Performance Log Users"; `FrameAccess.Check` says which applies. Nothing changes permissions.
- A killed process leaves its session running until the next start stops it, or until Windows restarts.

## Verified features

Standard MCCS features are treated as meaning the same on every monitor. Manufacturer features (`IsAsus` in `FeatureCatalog`) are not: the same code does different things on different models. `VerifiedFeatures` lists, per EDID model, the ones somebody has checked on real hardware. An unverified feature is hidden, and the session refuses to write it, unless the user turns on experimental features.

## Adding a feature

1. Add the code to `Features/Vcp.cs`, the only place raw code numbers appear.
2. Declare it in `FeatureCatalog.All`: id, kind (range, enum, switch or byte field), options, and `IsAsus`, `IsModeLike` (changing it changes other values) or `LockedWhenMaximumZero` as they apply.
3. Add a rule to `Safety/WritePolicy.cs` with the narrowest value range that works. Without it the code cannot be written. Do not add destructive codes.
4. Add the names to `Localization/Strings.resx` and `Strings.tr.resx`: `Feature.<id>` and `Option.<id>.<name>`.
5. Check where it appears: `MonitorViewModel.SectionFor` picks the card.
6. Add tests with `SimulatedMonitor`, and demo values in `Services/DemoMonitors.cs` if it should show in demo mode.

## Verifying a feature on a model

Do this with the monitor in front of you, with other monitor control tools closed.

1. Save the current values: `DisplayCenter.Probe --backup backup.json`. Note the monitor's menu settings too; `--restore` writes back only brightness and contrast.
2. Run `DisplayCenter.Probe --watch`. Change one setting with the monitor's buttons, press Enter, and see which code changed and to what. Repeat for every value of that setting.
3. Turn on experimental features in the app, change the setting from the app, and confirm on the monitor's own menu that it did the same thing. Try both directions, and picture modes that lock it.
4. Check that the listed values and the reported maximum agree. If the monitor reports a higher maximum than it lists, settle what the extra values do before going on.
5. Record what you saw in `docs/hardware/<model>.md`.
6. Add the feature id to that model's set in `Features/VerifiedFeatures.cs`.

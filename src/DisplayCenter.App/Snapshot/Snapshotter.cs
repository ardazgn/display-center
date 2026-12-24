using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DisplayCenter.App.Controls;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.App.Views;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Settings;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.App.Snapshot;

/// <summary>Renders every screen and state of the application with simulated monitors to PNG files.</summary>
internal static class Snapshotter
{
    private const double Scale = 1.25;
    private const double MainWidth = 900;
    private const double MainHeight = 640;

    public static int Run(Application application, string folder, Log log)
    {
        folder = Path.GetFullPath(folder);
        Directory.CreateDirectory(folder);
        using var theme = new ThemeManager(application);
        theme.Apply(ThemeChoice.Light);
        UiResources.Load(application);

        int result = 0;
        application.Startup += async (_, _) =>
        {
            try
            {
                var report = new List<string>();
                foreach (var language in new[] { LanguageChoice.En, LanguageChoice.Tr })
                {
                    foreach (var choice in new[] { ThemeChoice.Light, ThemeChoice.Dark })
                    {
                        theme.Apply(choice);
                        Localizer.Instance.Apply(language);
                        string suffix = $"{language}-{choice}".ToLowerInvariant();
                        report.Add($"{suffix}: {await RenderSetAsync(folder, suffix, log)}");
                    }
                }

                File.WriteAllLines(Path.Combine(folder, "report.txt"), report);
            }
            catch (Exception e)
            {
                log.Error("Snapshot failed", e);
                File.WriteAllText(Path.Combine(folder, "error.txt"), e.ToString());
                result = 1;
            }

            application.Shutdown();
        };
        application.Run();
        return result;
    }

    private static async Task<string> RenderSetAsync(string folder, string suffix, Log log)
    {
        var state = Path.Combine(Path.GetTempPath(), "DisplayCenter-snapshot-" + Guid.NewGuid().ToString("N"));
        var demo = new DemoMonitors();
        using var settings = new SettingsService(new SettingsStore(Path.Combine(state, "settings.json")), Log.None);
        var ui = new WpfDispatcher(Dispatcher.CurrentDispatcher);
        // Read back at once after an input switch, and keep the note, so that it can be rendered.
        var followUp = new InputFollowUpOptions
        {
            ReadAt = [TimeSpan.Zero],
            NoteDuration = TimeSpan.FromMinutes(5),
        };
        using var monitors = new MonitorService(
            demo,
            ui,
            null,
            () => MonitorService.SessionOptions(settings.Current.ShowExperimental, log) with { InputFollowUp = followUp },
            log);
        var probe = new FixedProbe();
        var context = new ViewModelContext(monitors, settings, ui, probe, new NoClipboard(), log);
        var store = new ProfileStore(Path.Combine(state, "profiles.json"));
        var profiles = new ProfileService(store, settings, monitors, ui, log);
        var registrar = new FixedRegistrar();
        using var hotkeys = new HotkeyService(registrar, new FixedLayouts(), settings, log);
        var startup = new StartupService(new MemoryRunRegistry(), @"C:\Apps\DisplayCenter.exe", log);
        var frames = new FixedFrames();
        using var schedule = new ScheduleService(
            new ScheduleStore(Path.Combine(state, "schedule.json")), monitors, profiles, ui,
            new NoTicks(), new FixedTime(), log);
        var model = new AppModel(
            context,
            profiles,
            hotkeys,
            startup,
            schedule,
            OverlayServices.None with
            {
                Screens = new FixedScreens(),
                Frames = new FrameServices(frames, () => frames.Access, new NoGrant(new SampleNames())),
            });
        var all = model.Monitors;
        var flyout = model.Flyout;
        var main = model.Main;
        hotkeys.Start();

        var flyoutView = new FlyoutView { DataContext = flyout };
        var mainView = new MainView { DataContext = main, Width = MainWidth, Height = MainHeight };
        using var flyoutHost = new Host(flyoutView);
        using var mainHost = new Host(mainView);

        Task Shot(string name, FrameworkElement view) => SaveAsync(view, Path.Combine(folder, $"{name}-{suffix}.png"));

        async Task Page(string name, object page)
        {
            main.Page = page;
            await SettleAsync();
            var scroller = mainView.Scroller;
            scroller.ScrollToTop();
            await SettleAsync();
            await Shot(name, mainView);
            for (int i = 2; scroller.VerticalOffset < scroller.ScrollableHeight - 1 && i < 10; i++)
            {
                scroller.ScrollToVerticalOffset(scroller.VerticalOffset + scroller.ViewportHeight - 40);
                await SettleAsync();
                await Shot($"{name}-{i}", mainView);
            }

            scroller.ScrollToTop();
        }

        MonitorViewModel Monitor(string model) => all.Items.First(m => m.Managed.Id.Model == model);

        // Loading: the sessions exist but have not been read.
        demo.Vg27.Latency = demo.Vg24.Latency = TimeSpan.FromMilliseconds(400);
        var scan = monitors.RescanAsync();
        while (all.Items.Count == 0)
        {
            await Task.Delay(20);
        }

        await Shot("flyout-loading", flyoutView);
        await Page("main-loading", all.Items[0]);
        demo.Vg27.Latency = demo.Vg24.Latency = TimeSpan.Zero;
        await scan;
        await SettleAsync();

        await Shot("flyout", flyoutView);
        await Page("main-vg27", Monitor("AUS27EA"));
        await Page("main-vg24", Monitor("AUS2420"));
        await Page("main-noddc", Monitor("GEN0001"));
        await Page("main-settings", main.Settings);
        await RenderToolsAsync();

        main.Page = Monitor("AUS27EA");
        await SettleAsync();
        foreach (var expander in Descendants<Expander>(mainView))
        {
            expander.IsExpanded = true;
        }

        await Page("main-vg27-advanced", Monitor("AUS27EA"));

        // Opening everything must not have written anything.
        int writes = demo.Vg27.Writes.Count + demo.Vg24.Writes.Count + demo.Silent.Writes.Count;

        // The input dropdown, with the "this PC" mark.
        var picker = Descendants<PickerBox>(flyoutView).First(p => p.IsVisible);
        picker.IsDropDownOpen = true;
        await SettleAsync();
        if (picker.Template.FindName("PART_Popup", picker) is Popup { Child: FrameworkElement dropDown })
        {
            await Shot("flyout-input-list", dropDown);
        }

        picker.IsDropDownOpen = false;

        // Input confirmation in both windows.
        var input = Monitor("AUS27EA").Input!;
        flyout.Choose(input, input.Options.First(o => o.Value == 0x11));
        flyoutView.MinHeight = 260;
        await SettleAsync();
        await Shot("flyout-confirm", flyoutView);
        flyout.CancelConfirmation();
        flyoutView.MinHeight = 0;
        main.Page = Monitor("AUS27EA");
        main.Choose(input, input.Options.First(o => o.Value == 0x11));
        await SettleAsync();
        await Shot("main-confirm", mainView);
        main.CancelConfirmation();

        // A monitor that went back by itself from an input without a signal.
        demo.Vg24.FallsBack(Vcp.InputSource, SystemClock.Instance, TimeSpan.Zero, 0x12);
        var returning = Monitor("AUS2420").Input!;
        main.Page = Monitor("AUS2420");
        returning.SetFromUser(returning.Options.First(o => o.Value == 0x12), confirmed: true);
        for (int i = 0; i < 100 && !returning.HasNote; i++)
        {
            await Task.Delay(20);
        }

        await SettleAsync();
        await Shot("flyout-input-returned", flyoutView);
        await Page("main-input-returned", Monitor("AUS2420"));

        // Conflict banner and linked brightness.
        probe.Running = true;
        all.CheckForConflicts();
        all.SetLinkedFromUser(true);
        await Task.Delay(200);
        await SettleAsync();
        await Shot("flyout-linked-banner", flyoutView);
        await Page("main-banner", Monitor("AUS27EA"));
        probe.Running = false;
        all.CheckForConflicts();
        all.SetLinkedFromUser(false);

        await RenderProfilesAsync();
        await RenderScheduleAsync();

        // Failed and locked states.
        demo.Vg27.IgnoreWrites(Vcp.Brightness);
        demo.Vg27.Lock(Vcp.Contrast);
        await monitors.RefreshAllAsync();
        Monitor("AUS27EA").Brightness!.SetFromUser(65);
        await Monitor("AUS27EA").Managed.Session.FlushAsync();
        await SettleAsync();
        await Shot("flyout-failed", flyoutView);
        await Page("main-failed-locked", Monitor("AUS27EA"));
        demo.Vg27.Unlock(Vcp.Contrast);

        // Experimental features, on an ASUS model nobody has checked.
        demo.Vg27Model = "AUS0000";
        await monitors.RescanAsync();
        await main.Settings.SetShowExperimentalAsync(true);
        await SettleAsync();
        await Page("main-experimental", Monitor("AUS0000"));

        demo.Unplugged = true;
        await monitors.RescanAsync();
        await SettleAsync();
        await Shot("flyout-empty", flyoutView);
        main.Page = null;
        await SettleAsync();
        await Shot("main-empty", mainView);

        monitors.Dispose();
        try
        {
            Directory.Delete(state, recursive: true);
        }
        catch (IOException)
        {
            // Left in the temp folder.
        }

        return $"writes after opening every page: {writes.ToString(CultureInfo.InvariantCulture)}";

        // The screen tools: as they start, then with both on and other choices made.
        async Task RenderToolsAsync()
        {
            var tools = model.Tools;
            await Page("main-tools", tools);
            tools.Crosshair.SetOn(true);
            tools.Crosshair.Shape.PickFromUser(tools.Crosshair.Shape.Options[(int)CrosshairShape.CircleDot]);
            tools.Crosshair.Size.SetFromUser(40);
            tools.Crosshair.Color.Pick("#00FFFF");
            tools.Timer.Hours.SetFromUser(1);
            tools.Timer.StartPause();
            tools.Timer.StartPause();
            tools.Timer.TextSize.SetFromUser(48);
            tools.Timer.Placement.Monitor.PickFromUser(tools.Timer.Placement.Monitor.Options[2]);
            await Page("main-tools-on", tools);
            tools.Crosshair.SetOn(false);
            tools.Timer.Reset();
            tools.Timer.SetVisible(false);
            await RenderCounterAsync();
        }

        // The frame counter's card in every permission state, and the question before asking for it.
        async Task RenderCounterAsync()
        {
            var fps = model.Tools.Fps;
            var card = new FpsCounterCard { DataContext = fps, Width = 660 };
            var frame = new Border { Child = card, Padding = new Thickness(12) };
            frame.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            frame.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextBrush");
            frame.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
            System.Windows.Documents.TextElement.SetFontSize(frame, 14);
            using var cardHost = new Host(frame);

            async Task State(string name, FrameAccessStatus access)
            {
                frames.Access = access;
                await fps.RefreshAccessAsync();
                await SettleAsync();
                await Shot(name, frame);
            }

            var no = new FrameAccessStatus(false, false, GroupMembership.NotMember);
            var yes = new FrameAccessStatus(false, true, GroupMembership.Member);
            await State("fps-no-permission", no);
            await State("fps-sign-in", no with { AccountMembership = GroupMembership.Member });
            await State("fps-off", yes);

            fps.SetOn(true);
            frames.Send(FrameSourceState.Running, fullScreen: false);
            await State("fps-waiting", yes);
            fps.ShowFrameTime.SetFromUser(true);
            fps.ShowLow.SetFromUser(true);
            frames.Send(FrameSourceState.Running, fullScreen: true);
            await State("fps-showing", yes);
            frames.Send(FrameSourceState.Failed, error: 1450);
            await State("fps-failed", yes);
            fps.SetOn(false);
            fps.SetOn(true);
            frames.Send(FrameSourceState.NoPermission, error: 5);
            await State("fps-on-no-permission", no);
            fps.SetOn(false);

            main.Page = model.Tools;
            await SettleAsync();
            fps.AllowCommand.Execute(null);
            await SettleAsync();
            await Shot("fps-confirm", mainView);
            main.CancelConfirmation();

            // A taller window scrolled to the counter, for the README.
            frames.Access = yes;
            await fps.RefreshAccessAsync();
            fps.ShowFrameTime.SetFromUser(false);
            fps.ShowLow.SetFromUser(false);
            mainView.Height = 900;
            await SettleAsync();
            var shown = Descendants<FpsCounterCard>(mainView).First();
            var scroller = mainView.Scroller;
            scroller.ScrollToVerticalOffset(
                shown.TransformToAncestor((Visual)scroller.Content).Transform(default).Y - 120);
            await Shot("readme-tools", mainView);
            scroller.ScrollToTop();
            mainView.Height = MainHeight;
        }

        // The schedule: empty, the example, the editor with and without an error, and a lost profile.
        async Task RenderScheduleAsync()
        {
            var vm = model.Schedule;
            schedule.Start();
            await Page("schedule-empty", vm);
            vm.ExampleCommand.Execute(null);
            await Page("schedule-example", vm);

            vm.Edit(schedule.Data.Entries[1].Id);
            await Page("schedule-editor", vm);
            vm.Editor!.Time = ScheduleViewModel.TimeText(new TimeOnly(8, 0));
            vm.Editor.SaveCommand.Execute(null);
            await SettleAsync();
            var scroller = mainView.Scroller;
            scroller.ScrollToBottom();
            await Shot("schedule-error", mainView);
            vm.CloseEditor();

            var profile = profiles.Profiles[0];
            schedule.Save(new ScheduleEntry
            {
                Id = "lost",
                Time = new TimeOnly(23, 30),
                Days = Weekdays.Friday | Weekdays.Saturday,
                ProfileId = profile.Id,
                Monitors = [new ScheduledMonitor(Monitor("AUS27EA").Managed.Id, "ASUS VG27VQM")],
            });
            profiles.Delete(profile.Id);
            vm.SetEnabledFromUser(true);
            await schedule.Running;
            await SettleAsync();
            await Page("schedule-attention", vm);
            vm.SetEnabledFromUser(false);
        }

        async Task RenderProfilesAsync()
        {
            var text = Localizer.Instance;
            var vm = model.Profiles;
            bool turkish = text.Culture.TwoLetterISOLanguageName == "tr";

            await Page("profiles-empty", vm);
            await Shot("flyout-no-profiles", flyoutView);

            await vm.NewAsync();
            vm.Editor!.Name = turkish ? "Gece" : "Night";
            var edited = vm.Editor.Monitors[0];
            edited.Settings.First(s => s.FeatureId == FeatureCatalog.Ids.RedGain).SetIncludedFromUser(true);
            await Page("profiles-editor", vm);
            edited.Settings.First(s => s.FeatureId == FeatureCatalog.Ids.RedGain).SetIncludedFromUser(false);
            edited.Settings.First(s => s.FeatureId == FeatureCatalog.Ids.ColorPreset)
                .PickFromUser(edited.Settings.First(s => s.FeatureId == FeatureCatalog.Ids.ColorPreset).Options
                    .First(o => o.Value == 0x05));
            vm.Editor.SaveCommand.Execute(null);

            profiles.Add(new Profile
            {
                Id = "game",
                Name = turkish ? "Oyun ve film izleme" : "Games and films",
                Monitors =
                [
                    new MonitorProfile(Monitor("AUS27EA").Managed.Id, "ASUS VG27VQM", new Dictionary<string, uint>
                    {
                        [FeatureCatalog.Ids.Brightness] = 80,
                        [FeatureCatalog.Ids.Contrast] = 75,
                        [FeatureCatalog.Ids.Sharpness] = 50,
                    }),
                    new MonitorProfile(Monitor("AUS2420").Managed.Id, "ASUS VG24V", new Dictionary<string, uint>
                    {
                        [FeatureCatalog.Ids.Brightness] = 70,
                        [FeatureCatalog.Ids.Contrast] = 60,
                    }),
                ],
            });
            profiles.Add(new Profile
            {
                Id = "desk",
                Name = turkish ? "Ofisteki masa" : "Office desk",
                Monitors =
                [
                    new MonitorProfile(new MonitorId("DEL1234", "x"), "DELL U2723QE", new Dictionary<string, uint>
                    {
                        [FeatureCatalog.Ids.Brightness] = 45,
                        [FeatureCatalog.Ids.Contrast] = 70,
                    }),
                ],
            });

            var night = vm.Items[0];
            night.Shortcut.Record(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x79));
            vm.Items[1].Shortcut.Record(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 'Q'));
            await SettleAsync();
            await Page("profiles-list", vm);
            await Shot("flyout-profiles", flyoutView);
            vm.Items[1].Shortcut.Clear();

            // The selected profile stays when a setting of it is changed afterwards.
            var dimmed = Monitor("AUS27EA");
            var before = dimmed.Brightness!.SliderValue;
            async Task Dim(double value)
            {
                dimmed.Brightness!.SetFromUser(value);
                await dimmed.Managed.Session.FlushAsync();
                await SettleAsync();
            }

            await Dim(before + 10);
            await Page("profiles-changed", vm);
            await Shot("flyout-profile-changed", flyoutView);
            await Dim(before);

            main.Settings.SetStartupProfile(main.Settings.StartupProfiles[1]);
            await Page("settings-startup-profile", main.Settings);

            await vm.EditAsync("desk");
            await Page("profiles-editor-absent", vm);
            vm.CloseEditor();

            // Choosing a page withdraws an open question, so the page comes first.
            main.Page = vm;
            vm.Items[0].DeleteCommand.Execute(null);
            await SettleAsync();
            await Shot("profiles-delete", mainView);
            main.CancelConfirmation();

            // A profile that does not stick.
            demo.Vg24.IgnoreWrites(Vcp.Contrast);
            await vm.ApplyAsync("game");
            await SettleAsync();
            await Page("profiles-failure", vm);
            await Shot("flyout-failure", flyoutView);
            await vm.ApplyAsync(night.Id);
            await SettleAsync();

            // Shortcuts: a rejected combination, a conflict and one another program holds.
            registrar.Taken = "Ctrl+Alt+PageUp";
            hotkeys.Revalidate();
            model.Shortcuts.RowFor(HotkeyAction.NextProfile)
                .Record(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 'Q'));
            model.Shortcuts.RowFor(HotkeyAction.BrightnessDown)
                .Record(new HotkeyGesture(HotkeyModifiers.Control | HotkeyModifiers.Alt, 'D'));
            await Page("main-settings-shortcuts", main.Settings);

            var hud = new HudView();
            using var hudHost = new Host(hud);
            hud.DataContext = new HudViewModel(
                text["Feature.brightness"], [new HudLine("ASUS VG27VQM", 60), new HudLine("ASUS VG24V", 35)]);
            await Shot("hud-brightness", hud);
            hud.DataContext = new HudViewModel(night.Name, []);
            await Shot("hud-profile", hud);
            hud.DataContext = new HudViewModel(vm.Items[1].Name, [], text["Hud.ProfileIncomplete"]);
            await Shot("hud-profile-incomplete", hud);

            var input = Monitor("AUS27EA").Input!;
            model.Prompt.Choose(input, input.Options.First(o => o.Value == 0x11));
            var question = new ConfirmView { DataContext = model.Prompt.Confirmation, Width = 432 };
            question.Resources["ScrimBrush"] = Brushes.Transparent;
            var frame = new Border { Child = question };
            frame.SetResourceReference(Border.BackgroundProperty, "BgBrush");
            using var questionHost = new Host(frame);
            await Shot("prompt-input", frame);
            model.Prompt.CancelConfirmation();
        }
    }

    private static async Task SettleAsync()
    {
        for (int i = 0; i < 3; i++)
        {
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }

        await Task.Delay(30);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    }

    private static async Task SaveAsync(FrameworkElement view, string path)
    {
        await SettleAsync();
        view.UpdateLayout();
        var bitmap = new RenderTargetBitmap(
            (int)Math.Ceiling(view.ActualWidth * Scale),
            (int)Math.Ceiling(view.ActualHeight * Scale),
            96 * Scale,
            96 * Scale,
            PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(path);
        encoder.Save(file);
    }

    private static IEnumerable<T> Descendants<T>(DependencyObject root)
        where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (var nested in Descendants<T>(child))
            {
                yield return nested;
            }
        }
    }

    /// <summary>An off-screen window, so that the view is measured and templated as on screen.</summary>
    private sealed class Host : IDisposable
    {
        private readonly Window _window;

        public Host(FrameworkElement view)
        {
            _window = new Window
            {
                Content = view,
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                ShowActivated = false,
                SizeToContent = SizeToContent.WidthAndHeight,
                Left = -20000,
                Top = -20000,
                UseLayoutRounding = true,
            };
            _window.Show();
        }

        public void Dispose() => _window.Close();
    }

    private sealed class FixedProbe : IProcessProbe
    {
        public bool Running { get; set; }

        public bool IsConflictingToolRunning() => Running;
    }

    private sealed class FixedRegistrar : IHotkeyRegistrar
    {
        public event Action<int>? Pressed
        {
            add { }
            remove { }
        }

        public string? Taken { get; set; }

        public bool Register(int id, HotkeyGesture gesture, bool repeats) => gesture.ToString() != Taken;

        public void Unregister(int id)
        {
        }
    }

    /// <summary>The same everywhere: on this "keyboard" AltGr+Q types a character.</summary>
    private sealed class FixedLayouts : IKeyboardLayouts
    {
        public bool ProducesAltGrCharacter(int virtualKey, bool shift) => virtualKey == 'Q';
    }

    private sealed class MemoryRunRegistry : IRunRegistry
    {
        private string? _command;

        public string? GetCommand() => _command;

        public void SetCommand(string command) => _command = command;

        public void DeleteCommand() => _command = null;

        public byte[]? GetApproval() => null;
    }

    private sealed class FixedScreens : IScreenSource
    {
        public IReadOnlyList<OverlayScreen> Read() =>
        [
            new("one", "VG27VQM", new PixelBox(0, 0, 2560, 1440), 1, true),
            new("two", "VG24V", new PixelBox(2560, 0, 1920, 1080), 1, false),
        ];
    }

    /// <summary>Frame samples and a permission that are whatever the pictures need.</summary>
    private sealed class FixedFrames : IFrameFeed
    {
        private Action<FrameSample>? _report;

        public FrameAccessStatus Access { get; set; } = new(false, false, GroupMembership.NotMember);

        public void Start(Action<FrameSample> report) => _report = report;

        public void Stop() => _report = null;

        public void Send(FrameSourceState state, bool fullScreen = true, int error = 0) => _report?.Invoke(
            new FrameSample(
                new FrameRateReading(
                    new FrameSourceStatus(state, error),
                    new FrameTarget(1, "game", true, fullScreen, fullScreen),
                    state == FrameSourceState.Running ? new FrameSnapshot(214, 4.7, 168) : FrameSnapshot.NoData),
                Finished: false));

        public void Dispose() => Stop();
    }

    private sealed class SampleNames : IAccountNames
    {
        public string? LocalGroup(string sid) => "Performance Log Users";

        public string? CurrentUser() => @"PC\Sample";
    }

    private sealed class NoTicks : ITickScheduler
    {
        public void Schedule(TimeSpan delay, Action tick)
        {
        }

        public void Cancel()
        {
        }
    }

    /// <summary>The same afternoon on every computer, so that the pictures say the same.</summary>
    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 3, 10, 15, 0, 0, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NoClipboard : IClipboard
    {
        public bool SetText(string text) => true;
    }
}

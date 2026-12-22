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
using DisplayCenter.Core.Settings;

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
        using var monitors = new MonitorService(
            demo, ui, null, () => MonitorService.SessionOptions(settings.Current.ShowExperimental, log), log);
        var probe = new FixedProbe();
        var context = new ViewModelContext(monitors, settings, ui, probe, new NoClipboard(), log);
        var all = new MonitorsViewModel(context);
        var flyout = new FlyoutViewModel(all);
        var main = new MainViewModel(all, new SettingsViewModel(context));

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
            for (int i = 2; scroller.VerticalOffset < scroller.ScrollableHeight - 1 && i < 6; i++)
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

        // Experimental features.
        await main.Settings.SetShowExperimentalAsync(true);
        await SettleAsync();
        await Page("main-vg27-experimental", Monitor("AUS27EA"));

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

    private sealed class NoClipboard : IClipboard
    {
        public bool SetText(string text) => true;
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DisplayCenter.App.Controls;
using DisplayCenter.App.Localization;
using DisplayCenter.App.Services;
using DisplayCenter.App.Views;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Frames;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.App.Tests;

/// <summary>
/// The real XAML views over simulated monitors, on one UI thread. This is where a binding that writes by
/// itself (slider coercion, picker refresh) would show. Everything is one test because WPF allows one
/// application per process.
/// </summary>
public sealed class ViewTests
{
    [Fact]
    public void The_real_views_write_only_what_the_user_does()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                Run();
            }
            catch (Exception e)
            {
                failure = e;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(90)), "The UI thread hung.");
        Assert.True(failure is null, failure?.ToString());
    }

    private static void Run()
    {
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        using var theme = new ThemeManager(application);
        theme.Apply(ThemeChoice.Light);
        UiResources.Load(application);
        var dispatcher = Dispatcher.CurrentDispatcher;

        using var h = new Harness(s => s with { ShowExperimental = true }, new WpfDispatcher(dispatcher));
        var view = new MainView { DataContext = h.Main, Width = 900, Height = 4000 };
        var flyout = new FlyoutView { DataContext = h.Flyout };
        var windows = new[] { view, (FrameworkElement)flyout }.Select(content => new Window
        {
            Content = content,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ShowActivated = false,
            ShowInTaskbar = false,
            Left = -20000,
            Top = -20000,
        }).ToList();
        windows.ForEach(w => w.Show());

        Wait(h.Service.RescanAsync());
        Settle();

        foreach (var monitor in h.Monitors.Items)
        {
            h.Main.Page = monitor;
            Settle();
            foreach (var expander in Descendants<Expander>(view))
            {
                expander.IsExpanded = true;
            }

            Settle();
        }

        h.Main.ShowTools();
        Settle();

        // The overlay pictures can be drawn, and showing the page changed no setting.
        var drawn = PanelImage.Draw(new ViewModels.PanelLook("05:00", "#FFFFFF", 60, 32), 1.5);
        Assert.True(drawn.Width > drawn.Height);
        Assert.Equal(153, drawn.Pixels[(drawn.Width * (drawn.Height / 2) * 4) + 7]);
        Assert.Equal(new CrosshairSettings(), h.Settings.Current.Crosshair);
        Assert.Equal(new TimerSettings(), h.Settings.Current.Timer);
        Assert.Equal(new FpsCounterSettings(), h.Settings.Current.FpsCounter);

        // The counter's panel is as wide for 99 as for 100 frames.
        var counter = new FpsCounterSettings { ShowFrameTime = true, ShowLow = true };
        int Width(double fps) => PanelImage.Draw(
            new ViewModels.PanelLook(
                CounterText.Format(
                    new FrameSnapshot(fps, 1000 / fps, fps), counter, CultureInfo.InvariantCulture, "1% low {0}"),
                counter.Color,
                counter.BackgroundOpacity,
                counter.TextSize,
                CounterText.Widest(counter, CultureInfo.InvariantCulture, "1% low {0}")),
            1.25).Width;
        Assert.Equal(Width(99), Width(100));
        Assert.Equal(Width(9), Width(100));
        var crosshair = Descendants<UserToggle>(view)
            .First(t => System.Windows.Automation.AutomationProperties.GetName(t) == "Crosshair");
        ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(crosshair).GetPattern(PatternInterface.Toggle)!)
            .Toggle();
        Settle();
        Assert.True(h.Settings.Current.Crosshair.Enabled);
        var hours = Descendants<NumberBox>(view)
            .First(b => System.Windows.Automation.AutomationProperties.GetName(b) == "Timer, Hours");
        hours.Text = "2";
        hours.Commit();
        hours.Text = "soon";
        hours.Commit();
        Settle();
        Assert.Equal("2", hours.Text);
        Assert.Equal((2 * 3600) + 300, h.Settings.Current.Timer.DurationSeconds);

        // A real overlay window takes a picture: Windows accepts it and shows the window.
        using (var overlay = new OverlayWindow(() => { }))
        {
            Assert.False(overlay.IsShown);
            overlay.Show(CrosshairRenderer.Render(new CrosshairSettings()), -20000, -20000);
            Settle();
            Assert.True(overlay.IsShown);
        }

        h.Main.ShowSettings();
        Settle();
        theme.Apply(ThemeChoice.Dark);
        theme.Apply(ThemeChoice.Light);

        // Language changes relabel open views, including the pickers.
        h.Main.Page = h.Vg27;
        Settle();
        Localizer.Instance.Apply(LanguageChoice.Tr);
        Settle();
        Assert.Contains(Descendants<TextBlock>(view), t => t.Text == "Parlaklık");
        Assert.Contains(Descendants<TextBlock>(view), t => t.Text == "DisplayPort 1 (bu PC)");
        Localizer.Instance.Apply(LanguageChoice.En);
        Settle();

        // Re-reading, including a changed maximum below and above the current value.
        h.Demo.Vg27.SetValue(Vcp.Brightness, 80, 50);
        Wait(h.Service.RefreshAllAsync());
        Settle();
        h.Demo.Vg27.SetValue(Vcp.Brightness, 80, 100);
        Wait(h.Service.RefreshAllAsync());
        Settle();

        Assert.Equal(0, h.WriteCount);

        var sliders = Descendants<UserSlider>(view).Where(s => s.IsVisible).ToList();
        var brightness = sliders.First();
        Assert.Equal(80, brightness.Value);
        Assert.Equal("ASUS VG27VQM, Brightness", System.Windows.Automation.AutomationProperties.GetName(brightness));

        // Keyboard.
        Slider.IncreaseSmall.Execute(null, brightness);
        Settle();
        Assert.Equal(81u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));

        // Wheel: one notch is one brightness step. (A wheel right after page scrolling is ignored.)
        Thread.Sleep(500);
        brightness.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice, 0, -120)
        {
            RoutedEvent = UIElement.MouseWheelEvent,
        });
        Settle();
        Assert.Equal(71u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));

        // Screen reader.
        var peer = UIElementAutomationPeer.CreatePeerForElement(brightness);
        ((IRangeValueProvider)peer.GetPattern(PatternInterface.RangeValue)!).SetValue(42);
        Settle();
        Assert.Equal(42u, h.Demo.Vg27.CurrentValue(Vcp.Brightness));

        // Dragging: the thumb is not moved by read-backs.
        var thumb = Descendants<Thumb>(brightness).Single();
        thumb.RaiseEvent(new DragStartedEventArgs(0, 0) { RoutedEvent = Thumb.DragStartedEvent });
        thumb.RaiseEvent(new DragDeltaEventArgs(40, 0) { RoutedEvent = Thumb.DragDeltaEvent });
        double dragged = brightness.Value;
        Assert.True(dragged > 42);
        h.Demo.Vg27.SetValue(Vcp.Brightness, 5, 100);
        Wait(h.Service.RefreshAllAsync());
        Settle();
        Assert.Equal(dragged, brightness.Value);
        thumb.RaiseEvent(new DragCompletedEventArgs(40, 0, false) { RoutedEvent = Thumb.DragCompletedEvent });
        Settle();

        // A toggle flipped through UI Automation writes, like a click.
        int before = h.WriteCount;
        var mute = Descendants<UserToggle>(view).First(t => t.DataContext is ViewModels.SwitchFeatureViewModel);
        ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(mute).GetPattern(PatternInterface.Toggle)!).Toggle();
        Settle();
        Assert.Equal(before + 1, h.WriteCount);
        Assert.Equal(1u, h.Demo.Vg27.CurrentValue(Vcp.AudioMute));

        // Picking an input in the flyout only asks.
        before = h.WriteCount;
        var picker = Descendants<PickerBox>(flyout).First(p => p.IsVisible);
        picker.SelectedIndex = 0;
        Settle();
        Assert.True(h.Flyout.IsConfirming);
        h.Flyout.CancelConfirmation();
        Settle();
        Assert.Same(h.Vg27.Input!.Selected, picker.SelectedItem);
        Assert.Equal(before, h.WriteCount);

        // A closed picker ignores arrows (they open it); browsing an open one writes nothing.
        var preset = Descendants<PickerBox>(view).First(p =>
            p.DataContext is ViewModels.ChoiceFeatureViewModel { Id: FeatureCatalog.Ids.ColorPreset });
        var shown = preset.SelectedItem;
        Press(preset, System.Windows.Input.Key.Down, System.Windows.Input.Keyboard.PreviewKeyDownEvent);
        Settle();
        Assert.True(preset.IsDropDownOpen);
        Press(preset, System.Windows.Input.Key.Down, System.Windows.Input.Keyboard.KeyDownEvent);
        Settle();
        Assert.Same(shown, preset.SelectedItem);
        preset.IsDropDownOpen = false;
        Settle();
        Assert.Equal(before, h.WriteCount);

        // Escape first answers the question, then closes the panel.
        var panel = new FlyoutWindow(h.Flyout, theme) { Left = -20000, Top = -20000 };
        int dismissed = 0;
        panel.Dismissed += (_, _) => dismissed++;
        panel.Show();
        Settle();
        var input = h.Vg27.Input!;
        h.Flyout.Choose(input, input.Options[0]);
        Press(panel, System.Windows.Input.Key.Escape, System.Windows.Input.Keyboard.KeyDownEvent);
        Assert.False(h.Flyout.IsConfirming);
        Assert.True(panel.IsVisible);
        Press(panel, System.Windows.Input.Key.Escape, System.Windows.Input.Keyboard.KeyDownEvent);
        Assert.False(panel.IsVisible);
        Assert.Equal(1, dismissed);
        Assert.Equal(before, h.WriteCount);

        // High contrast colours load.
        var highContrast = new ResourceDictionary
        {
            Source = new Uri("/DisplayCenter;component/Themes/HighContrast.xaml", UriKind.Relative),
        };
        Assert.IsType<SolidColorBrush>(highContrast["BgBrush"]);

        windows.ForEach(w => w.Close());
        h.Service.Dispose();
        application.Shutdown();

        static void Press(UIElement target, System.Windows.Input.Key key, RoutedEvent routedEvent) =>
            target.RaiseEvent(new System.Windows.Input.KeyEventArgs(
                System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(target)!, 0, key)
            {
                RoutedEvent = routedEvent,
            });

        void Settle()
        {
            foreach (var monitor in h.Service.Monitors)
            {
                Wait(monitor.Session.FlushAsync());
            }

            Pump();
        }

        void Wait(Task task)
        {
            var frame = new DispatcherFrame();
            task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
            Pump();
        }

        void Pump() => dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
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
}

using System.Media;
using System.Windows.Threading;
using DisplayCenter.App.Interop;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Overlay;

namespace DisplayCenter.App.Services;

/// <summary>The monitors the overlays can go on.</summary>
internal interface IScreenSource
{
    IReadOnlyList<OverlayScreen> Read();
}

/// <summary>Calls something once, later, on the UI thread. A new call replaces the one waiting.</summary>
internal interface ITickScheduler
{
    void Schedule(TimeSpan delay, Action tick);

    void Cancel();
}

internal interface IAlertSound
{
    void Play();
}

/// <summary>What the screen tools need from the system.</summary>
internal sealed record OverlayServices(
    IScreenSource Screens, IElapsedClock Clock, ITickScheduler Ticker, IAlertSound Sound)
{
    /// <summary>No screens, no ticking and no sound, for where the tools are not in use.</summary>
    public static OverlayServices None => new(new Nothing(), InterruptClock.Instance, new Nothing(), new Nothing());

    /// <summary>The frame counter's part; nothing unless given.</summary>
    public FrameServices Frames { get; init; } = FrameServices.None;

    public static OverlayServices Windows(FrameServices frames) => new(
        new WindowsScreenSource(), InterruptClock.Instance, new DispatcherTickScheduler(), new SystemAlertSound())
    {
        Frames = frames,
    };

    private sealed class Nothing : IScreenSource, ITickScheduler, IAlertSound
    {
        public IReadOnlyList<OverlayScreen> Read() => [];

        public void Schedule(TimeSpan delay, Action tick)
        {
        }

        public void Cancel()
        {
        }

        public void Play()
        {
        }
    }
}

internal sealed class WindowsScreenSource : IScreenSource
{
    public IReadOnlyList<OverlayScreen> Read()
    {
        var names = DisplayName.ReadAll();
        return
        [
            .. NativeMethods.Screens().Select(s =>
            {
                var name = names.FirstOrDefault(n => n.GdiName == s.GdiName);
                return new OverlayScreen(
                    name?.DevicePath is { Length: > 0 } path ? path : s.GdiName,
                    name?.FriendlyName is { Length: > 0 } friendly ? friendly : s.GdiName.TrimStart('\\', '.'),
                    s.Bounds,
                    s.Scale,
                    s.IsPrimary);
            }),
        ];
    }
}

internal sealed class DispatcherTickScheduler : ITickScheduler
{
    private DispatcherTimer? _timer;
    private Action? _tick;

    public void Schedule(TimeSpan delay, Action tick)
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer();
            _timer.Tick += (_, _) =>
            {
                _timer.Stop();
                _tick?.Invoke();
            };
        }

        _timer.Stop();
        _tick = tick;
        _timer.Interval = delay;
        _timer.Start();
    }

    public void Cancel() => _timer?.Stop();
}

internal sealed class SystemAlertSound : IAlertSound
{
    public void Play() => SystemSounds.Exclamation.Play();
}

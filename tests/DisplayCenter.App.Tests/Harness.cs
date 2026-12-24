using DisplayCenter.App.Services;
using DisplayCenter.App.ViewModels;
using DisplayCenter.Core.Tests;
using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Profiles;
using DisplayCenter.Core.Scheduling;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Settings;
using DisplayCenter.Core.Timing;

namespace DisplayCenter.App.Tests;

/// <summary>Stands in for the UI thread: posted work runs when the test pumps.</summary>
internal sealed class QueueDispatcher : IUiDispatcher
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _queue = new();

    public void Post(Action action) => _queue.Enqueue(action);

    public void Pump()
    {
        while (_queue.TryDequeue(out var action))
        {
            action();
        }
    }
}

/// <summary>Delays return at once, so that pacing and verification take no time.</summary>
internal sealed class InstantClock : IClock
{
    private long _now;

    public long GetTimestamp() => Interlocked.Read(ref _now);

    public TimeSpan GetElapsedTime(long startingTimestamp) => TimeSpan.FromTicks(GetTimestamp() - startingTimestamp);

    public bool Delay(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        Interlocked.Add(ref _now, duration.Ticks);
        return !cancellationToken.IsCancellationRequested;
    }
}

/// <summary>A wall clock and time zone a test sets. It starts on a Tuesday at noon, UTC.</summary>
internal sealed class FakeTime : TimeProvider
{
    public DateTimeOffset Utc { get; set; } = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    public TimeZoneInfo Zone { get; set; } = TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow() => Utc;

    public override TimeZoneInfo LocalTimeZone => Zone;
}

/// <summary>Remembers the one tick asked for; a test decides when it happens.</summary>
internal sealed class FakeTicker : ITickScheduler
{
    public TimeSpan? Waiting { get; private set; }

    private Action? _tick;

    public void Schedule(TimeSpan delay, Action tick) => (Waiting, _tick) = (delay, tick);

    public void Cancel() => (Waiting, _tick) = (null, null);

    public void Tick() => _tick?.Invoke();
}

internal sealed class FakeProbe : IProcessProbe
{
    public bool Running { get; set; }

    public bool IsConflictingToolRunning() => Running;
}

internal sealed class FakeClipboard : IClipboard
{
    public string? Text { get; private set; }

    public bool SetText(string text)
    {
        Text = text;
        return true;
    }
}

internal sealed class FakeRegistrar : IHotkeyRegistrar
{
    public event Action<int>? Pressed;

    /// <summary>Combinations "another program" has.</summary>
    public HashSet<string> Taken { get; } = [];

    public Dictionary<int, (string Gesture, bool Repeats)> Registered { get; } = [];

    public bool Register(int id, HotkeyGesture gesture, bool repeats)
    {
        if (Taken.Contains(gesture.ToString()))
        {
            return false;
        }

        Registered.Add(id, (gesture.ToString(), repeats));
        return true;
    }

    public void Unregister(int id) => Assert.True(Registered.Remove(id));

    public void Press(string gesture) =>
        Pressed?.Invoke(Registered.Single(r => r.Value.Gesture == gesture).Key);
}

internal sealed class FakeLayouts : IKeyboardLayouts
{
    /// <summary>Virtual keys that type something with AltGr.</summary>
    public HashSet<int> AltGr { get; } = ['Q'];

    public bool ProducesAltGrCharacter(int virtualKey, bool shift) => AltGr.Contains(virtualKey);
}

internal sealed class FakeRunRegistry : IRunRegistry
{
    public string? Command { get; set; }

    public byte[]? Approval { get; set; }

    public int Changes { get; private set; }

    public string? GetCommand() => Command;

    public void SetCommand(string command)
    {
        Command = command;
        Changes++;
    }

    public void DeleteCommand()
    {
        Command = null;
        Changes++;
    }

    public byte[]? GetApproval() => Approval;
}

/// <summary>The view models over simulated monitors, without any window.</summary>
internal sealed class Harness : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "dc-app-tests-" + Guid.NewGuid().ToString("N"));

    public Harness(Func<AppSettings, AppSettings>? settings = null, IUiDispatcher? ui = null)
    {
        Demo = new DemoMonitors();
        var store = SettingsStore();
        if (settings is not null)
        {
            store.Save(settings(new AppSettings()));
        }

        Settings = new SettingsService(store, Log.None);
        Service = new MonitorService(
            Demo,
            ui ?? Ui,
            null,
            () => MonitorService.SessionOptions(Settings.Current.ShowExperimental, Log.None) with
            {
                Clock = new InstantClock(),
                InputFollowUp = new() { Clock = InputClock },
            },
            Log.None);
        Context = new ViewModelContext(Service, Settings, ui ?? Ui, new FakeProbe(), Clipboard, Log.None)
        {
            Clock = Time,
        };
        Profiles = new ProfileService(
            ProfileStore(),
            Settings,
            Service,
            ui ?? Ui,
            Log.None,
            new ProfileApplierOptions { Clock = new InstantClock() });
        Hotkeys = new HotkeyService(Registrar, Layouts, Settings, Log.None);
        Schedule = new ScheduleService(ScheduleStore(), Service, Profiles, ui ?? Ui, Ticker, Wall, Log.None);
        StartupProfile = new StartupProfileService(Settings, Service, Profiles, Schedule, ui ?? Ui, Log.None);
        Model = new AppModel(
            Context, Profiles, Hotkeys, new StartupService(RunRegistry, ExePath, Log.None), Schedule);
        Monitors = Model.Monitors;
        Flyout = Model.Flyout;
        Main = Model.Main;
    }

    public const string ExePath = @"C:\Apps\Display Center\DisplayCenter.exe";

    /// <summary>Times the reads after an input switch: they happen only when a test says so.</summary>
    public ManualClock InputClock { get; } = new();

    /// <summary>Time as the view models see it: it passes only when a test says so.</summary>
    public InstantClock Time { get; } = new();

    /// <summary>The wall clock of the schedule.</summary>
    public FakeTime Wall { get; } = new();

    public FakeTicker Ticker { get; } = new();

    public ScheduleService Schedule { get; }

    /// <summary>Not started: a test chooses a profile first.</summary>
    public StartupProfileService StartupProfile { get; }

    public ScheduleStore ScheduleStore() => new(Path.Combine(_directory, "schedule.json"));

    public SettingsStore SettingsStore() => new(Path.Combine(_directory, "settings.json"));

    public ProfileStore ProfileStore() => new(Path.Combine(_directory, "profiles.json"));

    public AppModel Model { get; }

    public ProfileService Profiles { get; }

    public HotkeyService Hotkeys { get; }

    public FakeRegistrar Registrar { get; } = new();

    public FakeLayouts Layouts { get; } = new();

    public FakeRunRegistry RunRegistry { get; } = new();

    public QueueDispatcher Ui { get; } = new();

    public DemoMonitors Demo { get; }

    public SettingsService Settings { get; }

    public MonitorService Service { get; }

    public ViewModelContext Context { get; }

    public FakeClipboard Clipboard { get; } = new();

    public MonitorsViewModel Monitors { get; }

    public FlyoutViewModel Flyout { get; }

    public MainViewModel Main { get; }

    public MonitorViewModel Vg27 => Monitor("AUS27EA");

    public MonitorViewModel Vg24 => Monitor("AUS2420");

    public MonitorViewModel Silent => Monitor("GEN0001");

    public int WriteCount => Demo.Vg27.Writes.Count + Demo.Vg24.Writes.Count + Demo.Silent.Writes.Count;

    public MonitorViewModel Monitor(string model) => Monitors.Items.First(m => m.Managed.Id.Model == model);

    public static RangeFeatureViewModel Range(MonitorViewModel monitor, string id) =>
        Assert.IsType<RangeFeatureViewModel>(monitor.Feature(id));

    public async Task ScanAsync()
    {
        await Service.RescanAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Ui.Pump();
    }

    /// <summary>Waits for queued DDC work and delivers what it reported.</summary>
    public async Task SettleAsync()
    {
        Ui.Pump();

        foreach (var monitor in Service.Monitors)
        {
            await monitor.Session.FlushAsync().WaitAsync(TimeSpan.FromSeconds(30));
        }

        // Write continuations post to the UI after their session work finished.
        for (int i = 0; i < 5; i++)
        {
            await Task.Delay(10);
            Ui.Pump();
        }
    }

    public void Dispose()
    {
        StartupProfile.Dispose();
        Schedule.Dispose();
        Hotkeys.Dispose();
        Service.Dispose();
        Settings.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}

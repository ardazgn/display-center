using System.Collections.Concurrent;
using DisplayCenter.App.Services;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Simulation;

namespace DisplayCenter.App.Tests;

public sealed class SystemTests
{
    private const string Command = "\"" + Harness.ExePath + "\"";

    [Fact]
    public void Start_with_Windows_reflects_the_registry()
    {
        var registry = new FakeRunRegistry();
        var startup = new StartupService(registry, Harness.ExePath, Log.None);
        Assert.Equal(StartupState.Off, startup.State);

        startup.SetEnabled(true);
        Assert.Equal(Command, registry.Command);
        Assert.Equal(StartupState.On, startup.State);

        // Task Manager: the first byte is 2 when enabled and 3 when disabled.
        registry.Approval = [2, 0, 0, 0];
        Assert.Equal(StartupState.On, startup.State);
        registry.Approval = [3, 0, 0, 0];
        Assert.Equal(StartupState.DisabledByWindows, startup.State);

        startup.SetEnabled(false);
        Assert.Null(registry.Command);
        Assert.Equal(StartupState.Off, startup.State);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("\"D:\\old\\DisplayCenter.exe\"", null, Command)]
    [InlineData("\"D:\\old\\DisplayCenter.exe\"", (byte)3, "\"D:\\old\\DisplayCenter.exe\"")]
    public void A_moved_program_is_repointed_only_while_it_is_on(string? before, byte? approval, string? after)
    {
        var registry = new FakeRunRegistry { Command = before, Approval = approval is { } b ? [b] : null };

        new StartupService(registry, Harness.ExePath, Log.None).Repair();

        Assert.Equal(after, registry.Command);
    }

    [Fact]
    public void Demo_mode_cannot_change_startup()
    {
        var startup = new StartupService(null, Harness.ExePath, Log.None);

        startup.SetEnabled(true);
        startup.Repair();

        Assert.Equal(StartupState.Unavailable, startup.State);
    }

    [Fact]
    public async Task Settings_show_why_startup_is_off_and_never_fight_Windows()
    {
        using var h = new Harness();
        await h.ScanAsync();
        h.RunRegistry.Command = Command;
        h.RunRegistry.Approval = [3];

        h.Main.ShowSettings();

        Assert.False(h.Model.Settings.StartWithWindows);
        Assert.False(h.Model.Settings.CanChangeStartup);
        Assert.Contains("Task Manager", h.Model.Settings.StartupMessage, StringComparison.Ordinal);
        Assert.Equal(0, h.RunRegistry.Changes);
    }

    [Fact]
    public void A_second_instance_asks_the_first_to_show_itself()
    {
        string name = "dc-test-" + Guid.NewGuid().ToString("N");
        using var first = new SingleInstance(name);
        var requests = new BlockingCollection<InstanceRequest>();
        first.Listen(requests.Add);

        using var second = new SingleInstance(name);
        Assert.True(first.IsFirst);
        Assert.False(second.IsFirst);
        second.Signal(InstanceRequest.ShowWindow);
        Assert.True(requests.TryTake(out var one, TimeSpan.FromSeconds(10)));
        second.Signal(InstanceRequest.ShowPanel);
        Assert.True(requests.TryTake(out var two, TimeSpan.FromSeconds(10)));

        Assert.Equal((InstanceRequest.ShowWindow, InstanceRequest.ShowPanel), (one, two));
        Assert.NotEqual(SingleInstance.NameFor(true), SingleInstance.NameFor(false));
    }

    /// <summary>Delays that end when the test says so.</summary>
    private sealed class ManualDelay
    {
        private TaskCompletionSource? _current;

        public List<double> Seconds { get; } = [];

        public Task Wait(TimeSpan duration, CancellationToken token)
        {
            Seconds.Add(duration.TotalSeconds);
            var source = _current = new TaskCompletionSource();
            token.Register(() => source.TrySetCanceled(token));
            return source.Task;
        }

        public void Elapse() => _current!.TrySetResult();
    }

    [Fact]
    public async Task A_burst_of_notifications_is_one_rescan()
    {
        var delay = new ManualDelay();
        var calls = new List<bool>();
        using var scheduler = new RescanScheduler(
            patient =>
            {
                calls.Add(patient);
                return Task.FromResult(1);
            },
            Log.None,
            delay.Wait);

        scheduler.Notify(RescanReason.DisplayChange);
        scheduler.Notify(RescanReason.DeviceChange);
        scheduler.Notify(RescanReason.DisplayChange);
        Assert.Empty(calls);
        delay.Elapse();
        await scheduler.Running;

        // A display change asks once, silent monitor or not.
        Assert.Equal([false], calls);
        Assert.Equal([2, 2, 2], delay.Seconds);
    }

    [Fact]
    public async Task After_resume_silent_monitors_get_half_a_minute()
    {
        var delay = new ManualDelay();
        var calls = new List<bool>();
        using var scheduler = new RescanScheduler(
            patient =>
            {
                calls.Add(patient);
                return Task.FromResult(1);
            },
            Log.None,
            delay.Wait);

        scheduler.Notify(RescanReason.Resume);

        // A display change during the wait does not end the patience.
        scheduler.Notify(RescanReason.DisplayChange);
        while (!scheduler.Running.IsCompleted)
        {
            delay.Elapse();
            await Task.Delay(5);
        }

        Assert.Equal([true, true, true, true, false], calls);
        Assert.Equal([2, 2, 2, 4, 8, 16], delay.Seconds);
    }

    [Fact]
    public async Task Retrying_stops_once_every_monitor_answers()
    {
        var answers = new Queue<int>([2, 0]);
        using var scheduler = new RescanScheduler(
            _ => Task.FromResult(answers.Dequeue()), Log.None, (_, _) => Task.CompletedTask);

        scheduler.Notify(RescanReason.Unlock);
        await scheduler.Running;

        Assert.Empty(answers);
    }

    [Fact]
    public async Task A_silent_monitor_stays_loading_while_more_attempts_follow()
    {
        using var h = new Harness();
        await h.ScanAsync();

        int silent = await h.Service.RescanAsync(keepTrying: true);
        h.Ui.Pump();
        Assert.Equal(1, silent);
        Assert.True(h.Silent.IsLoading);

        await h.Service.RescanAsync(keepTrying: false);
        h.Ui.Pump();
        Assert.True(h.Silent.IsNotResponding);
    }

    [Fact]
    public async Task A_monitor_that_is_not_back_yet_counts_as_silent()
    {
        using var h = new Harness();
        await h.ScanAsync();
        h.Demo.Unplugged = true;

        Assert.Equal(3, await h.Service.RescanAsync(keepTrying: true));
        Assert.Equal(3, await h.Service.RescanAsync(keepTrying: false));
        Assert.Equal(0, await h.Service.RescanAsync());
    }

    [Fact]
    public async Task Rescans_resume_and_page_opens_write_nothing()
    {
        using var h = new Harness(s => s with { LinkedBrightness = true });
        await h.ScanAsync();
        h.Hotkeys.Start();
        using var scheduler = new RescanScheduler(
            patient => h.Service.RescanAsync(keepTrying: patient), Log.None, (_, _) => Task.CompletedTask);

        foreach (var reason in Enum.GetValues<RescanReason>())
        {
            scheduler.Notify(reason);
            await scheduler.Running;
            await h.SettleAsync();
        }

        h.Main.ShowProfiles();
        await h.Model.Profiles.NewAsync();
        h.Main.ShowSettings();
        h.Monitors.RescanCommand.Execute(null);
        await h.Monitors.RescanCommand.ExecutionTask!;
        await h.SettleAsync();

        Assert.Equal(0, h.WriteCount);
    }

    [Fact]
    public async Task Only_a_scan_the_user_asks_for_reads_the_capabilities_again()
    {
        using var h = new Harness();
        await h.ScanAsync();
        int reads = 0;
        h.Demo.Vg27.OnCall = call =>
        {
            if (call.Operation == SimulatedOperation.Capabilities)
            {
                Interlocked.Increment(ref reads);
            }
        };

        await h.Service.RescanAsync();
        Assert.Equal(0, reads);

        var before = h.Vg27.Managed.Session;
        await h.Monitors.RescanCommand.ExecuteAsync(null);
        await h.SettleAsync();

        Assert.Equal(1, reads);
        Assert.NotSame(before, h.Vg27.Managed.Session);
        Assert.NotNull(h.Vg27.Feature(FeatureCatalog.Ids.Sharpness));
    }
}

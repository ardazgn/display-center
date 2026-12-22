using DisplayCenter.Core.Ddc;
using DisplayCenter.Core.Discovery;
using DisplayCenter.Core.Features;
using DisplayCenter.Core.Laptop;
using DisplayCenter.Core.Sessions;
using DisplayCenter.Core.Simulation;

namespace DisplayCenter.Core.Tests;

public class DiscoveryTests
{
    private const uint DisplayPort = 10;
    private const uint Hdmi = 5;
    private const uint Embedded = 11;

    [Theory]
    [InlineData(10u, ConnectionKind.DisplayPort)]
    [InlineData(18u, ConnectionKind.DisplayPort)]
    [InlineData(5u, ConnectionKind.Hdmi)]
    [InlineData(4u, ConnectionKind.Dvi)]
    [InlineData(0u, ConnectionKind.Vga)]
    [InlineData(6u, ConnectionKind.Internal)]
    [InlineData(11u, ConnectionKind.Internal)]
    [InlineData(13u, ConnectionKind.Internal)]
    [InlineData(0x80000000u, ConnectionKind.Internal)]
    [InlineData(0xFFFFFFFFu, ConnectionKind.Other)]
    [InlineData(15u, ConnectionKind.Other)]
    public void Output_technologies_map_to_connections(uint technology, ConnectionKind expected) =>
        Assert.Equal(expected, MonitorMatcher.Connection(technology));

    [Fact]
    public void Screens_and_targets_are_paired_by_gdi_name()
    {
        var found = MonitorMatcher.Match(
            [Screen(1, primary: true), Screen(2)],
            [Target(2, "AUS2420", "b", Hdmi), Target(1, "AUS27EA", "a")]);

        Assert.Equal(
            [new MonitorId("AUS27EA", "a"), new MonitorId("AUS2420", "b")],
            found.Select(m => m.Id));
        Assert.True(found[0].IsPrimary);
        Assert.Equal(ConnectionKind.Hdmi, found[1].Connection);
        Assert.All(found, m => Assert.Equal(0, m.PhysicalIndex));
    }

    [Fact]
    public void A_screen_or_target_that_vanished_midway_is_left_out()
    {
        var found = MonitorMatcher.Match([Screen(1), Screen(2)], [Target(1, "AUS27EA", "a"), Target(3, "X", "c")]);

        Assert.Equal("a", Assert.Single(found).Id.Instance);
    }

    [Fact]
    public void A_screen_without_physical_monitors_is_listed_but_cannot_be_opened()
    {
        var found = MonitorMatcher.Match([Screen(1, count: 0)], [Target(1, "AUS27EA", "a")]);

        Assert.Null(Assert.Single(found).PhysicalIndex);
    }

    [Fact]
    public void Identity_falls_back_to_the_device_path_without_a_serial()
    {
        var found = MonitorMatcher.Match([Screen(1)], [Target(1, "AUS27EA", serial: null)]);

        Assert.Equal(Path(1, "AUS27EA"), Assert.Single(found).Id.Instance);
    }

    [Fact]
    public void Two_units_with_the_same_serial_are_told_apart_by_path()
    {
        var found = MonitorMatcher.Match(
            [Screen(1), Screen(2)], [Target(1, "AUS27EA", "same"), Target(2, "AUS27EA", "same")]);

        Assert.Equal([Path(1, "AUS27EA"), Path(2, "AUS27EA")], found.Select(m => m.Id.Instance));
    }

    [Fact]
    public void Equal_serials_of_different_models_are_no_conflict()
    {
        var found = MonitorMatcher.Match(
            [Screen(1), Screen(2)], [Target(1, "AUS27EA", "same"), Target(2, "AUS2420", "same")]);

        Assert.All(found, m => Assert.Equal("same", m.Id.Instance));
    }

    [Fact]
    public void Clones_of_one_model_are_paired_in_order()
    {
        var found = MonitorMatcher.Match([Screen(1, count: 2)], [Target(1, "AUS27EA", "a"), Target(1, "AUS27EA", "b")]);

        Assert.Equal([0, 1], found.Select(m => m.PhysicalIndex));
        Assert.All(found, m => Assert.False(m.IsPairingUncertain));
    }

    [Fact]
    public void Clones_of_different_models_are_flagged()
    {
        var found = MonitorMatcher.Match([Screen(1, count: 2)], [Target(1, "AUS27EA", "a"), Target(1, "DEL1234", "b")]);

        Assert.All(found, m => Assert.True(m.IsPairingUncertain));
    }

    [Fact]
    public void Clones_with_too_few_handles_are_not_guessed_at()
    {
        var found = MonitorMatcher.Match([Screen(1, count: 1)], [Target(1, "AUS27EA", "a"), Target(1, "AUS27EA", "b")]);

        Assert.All(found, m => Assert.Null(m.PhysicalIndex));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void A_panel_cloned_to_a_monitor_leaves_the_monitor_its_own_handle(int handles)
    {
        var found = MonitorMatcher.Match(
            [Screen(1, count: handles)],
            [Target(1, "BOE0001", "p", Embedded), Target(1, "AUS27EA", "a")]);

        Assert.Null(found[0].PhysicalIndex);
        Assert.Equal(handles - 1, found[1].PhysicalIndex);
    }

    [Fact]
    public void A_monitor_is_found_again_when_its_identity_changes_form()
    {
        var twins = MonitorMatcher.Match(
            [Screen(1), Screen(2)], [Target(1, "AUS27EA", "same"), Target(2, "AUS27EA", "same")]);
        var alone = MonitorMatcher.Match([Screen(1)], [Target(1, "AUS27EA", "same")]);

        // Identified by path while there were two; still found once the other is unplugged.
        Assert.Equal(Path(1, "AUS27EA"), MonitorMatcher.Find(alone, twins[0].Id)!.DevicePath);
        Assert.Null(MonitorMatcher.Find(alone, twins[1].Id));

        // Identified by serial while alone; ambiguous once there are two.
        Assert.Null(MonitorMatcher.Find(twins, alone[0].Id));
    }

    [Fact]
    public async Task A_detected_monitor_opens_a_session_and_releases_every_other_handle()
    {
        var api = new FakeDisplayApi(
            [Screen(1, count: 2)], [Target(1, "AUS27EA", "a"), Target(1, "AUS27EA", "b")]);
        var monitors = new MonitorEnumerator(api, new FakeWmi()).Enumerate();
        Assert.Equal(0, api.Opened);

        using (var session = monitors[1].OpenSession(new() { Clock = new FakeClock() }))
        {
            Assert.True(await session.RefreshAsync().Soon());
            Assert.Equal(1, Assert.Single(api.Alive).Index);
        }

        Assert.Empty(api.Alive);
    }

    [Fact]
    public void Reconnecting_looks_the_monitor_up_again()
    {
        var api = new FakeDisplayApi([Screen(1)], [Target(1, "AUS27EA", "a")]);
        var monitor = new MonitorEnumerator(api, new FakeWmi()).Enumerate()[0];
        using var channel = monitor.OpenChannel(clock: new FakeClock());
        Assert.Equal(70u, channel.Get(Vcp.Brightness).Current);

        // Moved to another screen, and the old handle is dead.
        api.Screens = [Screen(2)];
        api.Targets = [Target(2, "AUS27EA", "a")];
        api.Monitor.InvalidateHandles();

        Assert.Equal(70u, channel.Get(Vcp.Brightness).Current);
        Assert.Single(api.Alive);

        api.Targets = [];
        api.Monitor.InvalidateHandles();
        Assert.Throws<DdcException>(() => channel.Get(Vcp.Brightness));
    }

    [Fact]
    public void A_built_in_panel_uses_wmi()
    {
        var api = new FakeDisplayApi([Screen(1, count: 0)], [Target(1, "BOE0001", "p", Embedded)]);
        var wmi = new FakeWmi { Level = 55 };
        var monitor = Assert.Single(new MonitorEnumerator(api, wmi).Enumerate());

        Assert.True(monitor.IsInternal);
        using var channel = monitor.OpenChannel(clock: new FakeClock());
        Assert.Equal(55u, channel.Get(Vcp.Brightness).Current);
        Assert.Equal(0, api.Opened);
    }

    [Fact]
    public async Task An_uncertain_clone_gets_no_manufacturer_features()
    {
        var api = new FakeDisplayApi(
            [Screen(1, count: 2)], [Target(1, "AUS27EA", "a"), Target(1, "DEL1234", "b")]);
        var monitor = new MonitorEnumerator(api, new FakeWmi()).Enumerate()[0];

        using var session = monitor.OpenSession(Samples.Experimental());
        await session.RefreshAsync().Soon();

        Assert.NotNull(session.GetFeature(FeatureCatalog.Ids.Brightness));
        Assert.DoesNotContain(session.Features, f => f.Definition.IsAsus);
    }

    private static string Path(int screen, string model) => $@"\\?\DISPLAY#{model}#{screen}#{{guid}}";

    private static DisplayScreen Screen(int number, bool primary = false, int count = 1) =>
        new(number, $@"\\.\DISPLAY{number}", primary, count);

    private static DisplayTarget Target(int screen, string model, string? serial, uint technology = DisplayPort) =>
        new(
            $@"\\.\DISPLAY{screen}",
            Path(screen, model),
            model,
            technology,
            60,
            null,
            new Edid(model, serial, 0, null));

    private sealed class FakeDisplayApi(
        IReadOnlyList<DisplayScreen> screens, IReadOnlyList<DisplayTarget> targets) : IDisplayApi
    {
        private readonly List<FakeHandle> _handles = [];

        public IReadOnlyList<DisplayScreen> Screens { get; set; } = screens;

        public IReadOnlyList<DisplayTarget> Targets { get; set; } = targets;

        public SimulatedMonitor Monitor { get; } = Samples.Asus();

        public int Opened => _handles.Count;

        public IReadOnlyList<FakeHandle> Alive => [.. _handles.Where(h => !h.Disposed)];

        public IReadOnlyList<DisplayScreen> QueryScreens() => Screens;

        public IReadOnlyList<DisplayTarget> QueryTargets() => Targets;

        public IReadOnlyList<IDdcChannel> OpenPhysicalMonitors(DisplayScreen screen)
        {
            FakeHandle[] opened =
                [.. Enumerable.Range(0, screen.PhysicalCount).Select(i => new FakeHandle(Monitor.Open(), i))];
            _handles.AddRange(opened);
            return opened;
        }
    }

    private sealed class FakeHandle(IDdcChannel inner, int index) : IDdcChannel
    {
        public int Index { get; } = index;

        public bool Disposed { get; private set; }

        public VcpReply Get(byte code) => inner.Get(code);

        public void Set(byte code, uint value) => inner.Set(code, value);

        public string GetCapabilities() => inner.GetCapabilities();

        public void Dispose()
        {
            Assert.False(Disposed, "A handle was released twice.");
            Disposed = true;
        }
    }
}

internal sealed class FakeWmi : IWmiBrightness
{
    public int? Level { get; set; } = 50;

    public List<byte> Written { get; } = [];

    public int? Read(string devicePath) => Level;

    public bool Write(string devicePath, byte percent)
    {
        if (Level is null)
        {
            return false;
        }

        Written.Add(percent);
        Level = percent;
        return true;
    }
}

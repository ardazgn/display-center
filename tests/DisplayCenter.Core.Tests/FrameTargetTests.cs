using DisplayCenter.Core.Frames;

namespace DisplayCenter.Core.Tests;

public sealed class FrameTargetTests
{
    private const int Own = 99;

    private readonly FakeClock _clock = new();
    private readonly TargetSelector _selector;

    public FrameTargetTests() => _selector = new TargetSelector(Own, _clock);

    [Fact]
    public void A_program_becomes_the_target_after_staying_in_front()
    {
        var game = FakeWindows.Of(1);

        Assert.Null(_selector.Update(game));
        Wait(499);
        Assert.Null(_selector.Update(game));
        Wait(1);

        Assert.Equal(new FrameTarget(1, "game", true, true, true), _selector.Update(game));
    }

    [Fact]
    public void A_short_visit_does_not_change_the_target()
    {
        Choose(FakeWindows.Of(1));

        Assert.Equal((1, false), Shown(_selector.Update(FakeWindows.Of(2))));
        Wait(300);
        Assert.Equal((1, true), Shown(_selector.Update(FakeWindows.Of(1))));
        Wait(300);
        Assert.Equal(1, _selector.Update(FakeWindows.Of(2))!.ProcessId); // the wait starts again
        Wait(500);
        Assert.Equal(2, _selector.Update(FakeWindows.Of(2))!.ProcessId);
    }

    [Theory]
    [InlineData(Own, "DisplayCenter", "Window")]
    [InlineData(5, "explorer", "CabinetWClass")]
    [InlineData(5, "StartMenuExperienceHost", "Windows.UI.Core.CoreWindow")]
    [InlineData(5, null, "Progman")]
    [InlineData(5, null, "WorkerW")]
    [InlineData(0, null, "Idle")]
    public void Ourselves_the_shell_and_the_desktop_are_passed_over(int processId, string? name, string windowClass)
    {
        var other = new ForegroundWindow(processId, name, windowClass, true, false);
        Assert.Null(_selector.Update(other));
        Wait(1000);
        Assert.Null(_selector.Update(other));

        Choose(FakeWindows.Of(1));
        _selector.Update(other);
        Wait(1000);

        Assert.Equal((1, false), Shown(_selector.Update(other)));
        Assert.Equal((1, false), Shown(_selector.Update(null)));
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void Full_screen_means_covering_the_monitor_without_a_title_bar(bool covers, bool titleBar, bool expected)
    {
        var window = FakeWindows.Of(1, covers: covers, titleBar: titleBar);

        Choose(window);

        Assert.Equal(expected, _selector.Update(window)!.LooksFullScreen);
    }

    [Fact]
    public void The_monitor_reports_the_target_and_its_frames()
    {
        var etw = new FakeEtw();
        var windows = new FakeWindows { Window = FakeWindows.Of(1) };
        using var monitor = new FrameRateMonitor(new EtwFrameSource(etw), windows, Own, _clock, Time.PerSecond);
        Assert.Equal(FrameSourceState.Running, monitor.Start().State);
        monitor.Poll();
        Wait(1000);
        for (int i = 0; i <= 100; i++)
        {
            etw.Consumer!.Emit(PresentDecoder.DxgiProvider, PresentDecoder.DxgiPresent, 1, Time.Ms(i * 10), 0xA);
            etw.Consumer!.Emit(PresentDecoder.DxgiProvider, PresentDecoder.DxgiPresent, 2, Time.Ms(i * 10) + 5, 0xB);
        }

        var reading = monitor.Poll();

        Assert.Equal(1, reading.Target!.ProcessId);
        Assert.Equal(100, reading.Frames.Fps!.Value, 3);

        Wait(2000);
        Assert.False(monitor.Poll().Frames.HasData);
    }

    [Fact]
    public void The_target_carries_the_monitor_of_its_window()
    {
        var left = new DisplayCenter.Core.Overlay.PixelBox(0, 0, 2560, 1440);
        var right = new DisplayCenter.Core.Overlay.PixelBox(2560, 0, 1920, 1080);
        var window = FakeWindows.Of(1) with { Monitor = left };
        Choose(window);

        Assert.Equal(left, _selector.Update(window)!.Monitor);
        Assert.Equal(right, _selector.Update(window with { Monitor = right })!.Monitor);
        Assert.Equal(right, _selector.Update(null)!.Monitor);
    }

    private static (int, bool) Shown(FrameTarget? target) => (target!.ProcessId, target.IsForeground);

    private void Choose(ForegroundWindow window)
    {
        _selector.Update(window);
        Wait(500);
        _selector.Update(window);
    }

    private void Wait(int milliseconds) => _clock.Delay(TimeSpan.FromMilliseconds(milliseconds));
}

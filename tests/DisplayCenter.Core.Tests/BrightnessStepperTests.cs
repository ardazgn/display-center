using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Sessions;
using Ids = DisplayCenter.Core.Features.FeatureCatalog.Ids;

namespace DisplayCenter.Core.Tests;

public class BrightnessStepperTests
{
    private static readonly MonitorId A = new("AUS27EA", "a");
    private static readonly MonitorId B = new("AUS2420", "b");

    [Fact]
    public void Ten_quick_presses_add_up_even_if_the_reading_never_moves()
    {
        var stepper = new BrightnessStepper(new FakeClock());
        uint last = 0;

        for (int press = 0; press < 10; press++)
        {
            last = Assert.Single(stepper.Step([new(A, 7, 100)], 5)).Value;
        }

        Assert.Equal(57u, last);
    }

    [Fact]
    public async Task Quick_presses_through_a_session_land_on_the_exact_value()
    {
        var monitor = Samples.Asus();
        using var session = Samples.Session(monitor);
        await session.RefreshAsync().Soon();
        var stepper = new BrightnessStepper(new FakeClock());
        var writes = new List<Task>();

        for (int press = 0; press < 10; press++)
        {
            var now = session.GetFeature(Ids.Brightness)!;
            var target = stepper.Step([new(session.Id, now.Value!.Value, now.Maximum!.Value)], -3)[0];
            writes.Add(session.SetAsync(Ids.Brightness, target.Value));
        }

        await Task.WhenAll(writes).Soon();

        Assert.Equal(40u, monitor.CurrentValue(Features.Vcp.Brightness));
    }

    [Fact]
    public void Offsets_survive_reaching_either_end()
    {
        var stepper = new BrightnessStepper(new FakeClock());
        var readings = new[] { new BrightnessReading(A, 95, 100), new BrightnessReading(B, 85, 100) };

        (uint, uint) Press(int delta)
        {
            var targets = stepper.Step(readings, delta);
            readings = [new(A, targets[0].Value, 100), new(B, targets[1].Value, 100)];
            return (targets[0].Value, targets[1].Value);
        }

        Assert.Equal((100u, 95u), Press(10));
        Assert.Equal((95u, 85u), Press(-10));
        Assert.Equal((100u, 95u), Press(10));
        Assert.Equal((100u, 100u), Press(10));
        Assert.Equal((100u, 100u), Press(10)); // no further drift
        Assert.Equal((100u, 90u), Press(-10));

        for (int i = 0; i < 20; i++)
        {
            Press(-10);
        }

        Assert.Equal((10u, 0u), Press(10)); // the first press up is visible at once
    }

    [Fact]
    public void A_value_changed_elsewhere_is_taken_over_after_a_pause_or_a_reset()
    {
        var clock = new FakeClock();
        var stepper = new BrightnessStepper(clock);
        stepper.Step([new(A, 50, 100)], 10);

        Assert.Equal(70u, stepper.Step([new(A, 20, 100)], 10)[0].Value); // within a burst: stale
        clock.Delay(TimeSpan.FromSeconds(5));
        Assert.Equal(30u, stepper.Step([new(A, 20, 100)], 10)[0].Value);
        stepper.Reset();
        Assert.Equal(90u, stepper.Step([new(A, 80, 100)], 10)[0].Value);
    }

    [Fact]
    public void An_offset_beyond_the_end_is_remembered_across_a_pause()
    {
        var clock = new FakeClock();
        var stepper = new BrightnessStepper(clock);
        stepper.Step([new(A, 95, 100), new(B, 85, 100)], 10);
        clock.Delay(TimeSpan.FromHours(1));

        var down = stepper.Step([new(A, 100, 100), new(B, 95, 100)], -10);

        Assert.Equal([95u, 85u], down.Select(t => t.Value));
    }

    [Fact]
    public void Steps_are_percentage_points_of_each_monitor_range()
    {
        var targets = new BrightnessStepper(new FakeClock()).Step([new(A, 128, 255), new(B, 40, 100), new(B, 0, 0)], 10);

        Assert.Equal([153u, 50u], targets.Select(t => t.Value));
    }

    [Fact]
    public void Nothing_to_step_gives_nothing() => Assert.Empty(new BrightnessStepper().Step([], 10));
}

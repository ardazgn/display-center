using DisplayCenter.Core.Hotkeys;
using DisplayCenter.Core.Overlay;
using DisplayCenter.Core.Settings;

namespace DisplayCenter.Core.Tests;

public sealed class OverlayGeometryTests
{
    private static readonly OverlayScreen Main = new("a", "A", new PixelBox(0, 0, 2560, 1440), 1, true);
    private static readonly OverlayScreen Side = new("b", "B", new PixelBox(-1366, 200, 1365, 767), 1.5, false);

    [Theory]
    [InlineData(2560, 20, 1270)] // even on even: exact
    [InlineData(2561, 21, 1270)] // odd on odd: exact
    [InlineData(2560, 21, 1269)] // odd on even: half a pixel left
    [InlineData(2561, 20, 1270)] // even on odd: half a pixel left
    [InlineData(20, 41, -11)] // larger than the screen still rounds the same way
    public void Centring_uses_whole_pixels(int screen, int size, int left)
    {
        var (x, y) = OverlayGeometry.Center(new PixelBox(0, 0, screen, screen), size, size);

        Assert.Equal((left, left), (x, y));
        int twiceOff = (2 * x) + size - screen;
        Assert.Equal((size & 1) == (screen & 1) ? 0 : -1, twiceOff);
    }

    [Fact]
    public void Centring_follows_the_monitors_origin_and_the_offsets()
    {
        Assert.Equal((-689 + 3, 578 - 4), OverlayGeometry.Center(Side.Bounds, 11, 11, 3, -4));
    }

    [Theory]
    [InlineData(OverlayAnchor.TopLeft, 16, 16)]
    [InlineData(OverlayAnchor.Top, 1230, 16)]
    [InlineData(OverlayAnchor.TopRight, 2444, 16)]
    [InlineData(OverlayAnchor.Left, 16, 700)]
    [InlineData(OverlayAnchor.Center, 1230, 700)]
    [InlineData(OverlayAnchor.Right, 2444, 700)]
    [InlineData(OverlayAnchor.BottomLeft, 16, 1384)]
    [InlineData(OverlayAnchor.Bottom, 1230, 1384)]
    [InlineData(OverlayAnchor.BottomRight, 2444, 1384)]
    public void The_nine_places(OverlayAnchor anchor, int x, int y) =>
        Assert.Equal((x, y), OverlayGeometry.Place(Main, 100, 40, new OverlayPlacement { Anchor = anchor }));

    [Fact]
    public void The_margin_follows_the_scale_and_offsets_cannot_leave_the_monitor()
    {
        var at = new OverlayPlacement { Anchor = OverlayAnchor.TopLeft };
        Assert.Equal((-1366 + 24, 224), OverlayGeometry.Place(Side, 100, 40, at));
        Assert.Equal((-101, 200), OverlayGeometry.Place(Side, 100, 40, at with { OffsetX = 4000, OffsetY = -4000 }));
    }

    [Fact]
    public void A_missing_monitor_falls_back_to_the_primary_until_it_is_back()
    {
        Assert.Same(Side, OverlayGeometry.Resolve([Main, Side], "b"));
        Assert.Same(Main, OverlayGeometry.Resolve([Main], "b"));
        Assert.Same(Side, OverlayGeometry.Resolve([Main, Side], "B"));
        Assert.Same(Main, OverlayGeometry.Resolve([Side, Main], null));
        Assert.Same(Side, OverlayGeometry.Resolve([Side], null));
        Assert.Null(OverlayGeometry.Resolve([], null));
    }
}

public sealed class CrosshairRendererTests
{
    private static readonly CrosshairSettings Plain = new() { Outline = false, Color = "#FF8000" };

    private static int Alpha(PixelImage image, int x, int y) => image.Pixels[(((y * image.Width) + x) * 4) + 3];

    /// <summary>"#" for full, "+" for partly and "." for empty, one string per row.</summary>
    private static string[] Map(PixelImage image) =>
        [.. Enumerable.Range(0, image.Height).Select(y => new string(
            [.. Enumerable.Range(0, image.Width).Select(x => Alpha(image, x, y) switch { 0 => '.', 255 => '#', _ => '+' })]))];

    [Fact]
    public void A_cross_is_drawn_on_exact_pixels()
    {
        var image = CrosshairRenderer.Render(Plain with { Size = 2, Thickness = 2, Gap = 1 });

        Assert.Equal(
            [
                "...##...",
                "...##...",
                "........",
                "##....##",
                "##....##",
                "........",
                "...##...",
                "...##...",
            ],
            Map(image));
        Assert.Equal([0, 128, 255, 255], image.Pixels.Skip(3 * 4).Take(4).Select(b => (int)b));
    }

    [Fact]
    public void Without_a_gap_the_middle_is_filled_and_the_T_has_no_upper_arm()
    {
        var t = Plain with { Shape = CrosshairShape.T, Size = 2, Thickness = 1, Gap = 0 };

        Assert.Equal([".....", ".....", "#####", "..#..", "..#.."], Map(CrosshairRenderer.Render(t)));
    }

    [Fact]
    public void The_outline_surrounds_the_colour_in_black()
    {
        var image = CrosshairRenderer.Render(
            Plain with { Shape = CrosshairShape.Dot, Size = 2, Outline = true, OutlineThickness = 1 });

        Assert.Equal(["####", "####", "####", "####"], Map(image));
        Assert.Equal([0, 0, 0, 255], image.Pixels.Take(4).Select(b => (int)b));
        Assert.Equal([0, 128, 255, 255], image.Pixels.Skip(5 * 4).Take(4).Select(b => (int)b));
    }

    [Fact]
    public void Opacity_is_premultiplied()
    {
        var image = CrosshairRenderer.Render(Plain with { Shape = CrosshairShape.Dot, Size = 1, Opacity = 50 });

        Assert.Equal([0, 64, 128, 128], image.Pixels.Select(b => (int)b));
    }

    public static TheoryData<CrosshairShape, int, int, bool> Shapes()
    {
        var data = new TheoryData<CrosshairShape, int, int, bool>();
        foreach (var shape in Enum.GetValues<CrosshairShape>())
        {
            foreach (var (size, thickness) in new[] { (1, 1), (6, 2), (7, 2), (20, 3), (21, 4) })
            {
                data.Add(shape, size, thickness, false);
                data.Add(shape, size, thickness, true);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Shapes))]
    public void Every_shape_is_mirrored_about_the_middle(CrosshairShape shape, int size, int thickness, bool outline)
    {
        var image = CrosshairRenderer.Render(new CrosshairSettings
        {
            Shape = shape, Size = size, Thickness = thickness, Outline = outline, OutlineThickness = 2,
        });
        int n = image.Width;

        Assert.Equal(n, image.Height);
        int body = shape is CrosshairShape.Cross or CrosshairShape.T ? thickness + (2 * (4 + size)) : size;
        Assert.Equal(body + (outline ? 4 : 0), n);
        Assert.Contains(image.Pixels, b => b != 0);
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                Assert.Equal(Alpha(image, x, y), Alpha(image, n - 1 - x, y));
                if (shape != CrosshairShape.T)
                {
                    Assert.Equal(Alpha(image, x, y), Alpha(image, x, n - 1 - y));
                }
            }
        }
    }

    [Fact]
    public void A_circle_is_hollow_and_the_dot_variant_has_a_dot()
    {
        var circle = CrosshairRenderer.Render(Plain with { Shape = CrosshairShape.Circle, Size = 20, Thickness = 2 });
        var withDot = CrosshairRenderer.Render(Plain with { Shape = CrosshairShape.CircleDot, Size = 20, Thickness = 2 });

        Assert.Equal(0, Alpha(circle, 10, 10));
        Assert.Equal(255, Alpha(circle, 10, 0));
        Assert.Equal(255, Alpha(withDot, 9, 9));
        Assert.Equal(255, Alpha(withDot, 10, 10));
        Assert.Equal(0, Alpha(withDot, 10, 5));
    }
}

public sealed class CountdownTimerTests
{
    private sealed class Clock : IElapsedClock
    {
        public TimeSpan Now { get; set; } = TimeSpan.FromHours(5);

        public void Pass(double seconds) => Now += TimeSpan.FromSeconds(seconds);
    }

    private readonly Clock _clock = new();

    private CountdownTimer Timer(int seconds) => new(_clock) { Duration = TimeSpan.FromSeconds(seconds) };

    [Fact]
    public void Time_passes_only_while_running()
    {
        var timer = Timer(60);
        _clock.Pass(100);
        Assert.Equal((TimerState.Ready, "01:00"), (timer.State, timer.Text(false)));

        timer.Start();
        _clock.Pass(10.5);
        timer.Start();
        Assert.Equal(("00:50", "00:10"), (timer.Text(false), timer.Text(true)));

        timer.Pause();
        _clock.Pass(1000);
        Assert.Equal((TimerState.Paused, "00:50"), (timer.State, timer.Text(false)));
        Assert.Null(timer.UntilNextChange(false));

        timer.Start();
        _clock.Pass(0.5);
        Assert.Equal(TimeSpan.FromSeconds(11), timer.Elapsed);
        Assert.Equal(TimeSpan.FromSeconds(1), timer.UntilNextChange(false));
    }

    [Fact]
    public void A_long_jump_such_as_sleep_finishes_it_and_nothing_goes_past_the_end()
    {
        var timer = Timer(90);
        timer.Start();
        _clock.Pass(8 * 3600);

        Assert.Equal((TimerState.Finished, "00:00", "01:30"), (timer.State, timer.Text(false), timer.Text(true)));
        Assert.Equal(TimeSpan.Zero, timer.Remaining);
        Assert.Null(timer.UntilNextChange(false));
        timer.Pause();
        Assert.Equal(TimerState.Finished, timer.State);

        timer.Start();
        Assert.Equal((TimerState.Running, "01:30"), (timer.State, timer.Text(false)));
    }

    [Fact]
    public void The_next_change_comes_at_the_digit_or_the_end()
    {
        var timer = Timer(10);
        timer.Start();
        _clock.Pass(2.25);
        Assert.Equal(TimeSpan.FromSeconds(0.75), timer.UntilNextChange(false));
        Assert.Equal(TimeSpan.FromSeconds(0.75), timer.UntilNextChange(true));
        _clock.Pass(7.5);
        Assert.Equal(TimeSpan.FromSeconds(0.25), timer.UntilNextChange(false));
    }

    [Fact]
    public void A_new_duration_sets_it_back_and_is_kept_within_a_second_and_a_day()
    {
        var timer = Timer(10);
        timer.Start();
        _clock.Pass(3);
        timer.Duration = TimeSpan.FromSeconds(10);
        Assert.Equal(TimerState.Running, timer.State);

        timer.Duration = TimeSpan.Zero;
        Assert.Equal((TimerState.Ready, TimeSpan.FromSeconds(1)), (timer.State, timer.Duration));
        timer.Duration = TimeSpan.FromDays(3);
        Assert.Equal("24:00:00", timer.Text(false));
        timer.Duration = TimeSpan.FromHours(1);
        timer.Start();
        _clock.Pass(1);
        Assert.Equal(("0:59:59", "0:00:01"), (timer.Text(false), timer.Text(true)));
    }

    [Fact]
    public void The_real_clock_moves_forward()
    {
        var before = InterruptClock.Instance.Now;
        Thread.Sleep(40);

        Assert.InRange(InterruptClock.Instance.Now - before, TimeSpan.FromMilliseconds(15), TimeSpan.FromSeconds(30));
    }
}

public sealed class OverlaySettingsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "dc-overlay-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private AppSettings Load(string json)
    {
        Directory.CreateDirectory(_directory);
        string file = Path.Combine(_directory, "settings.json");
        File.WriteAllText(file, json);
        return new SettingsStore(file).Load();
    }

    [Fact]
    public void An_old_file_loads_unchanged_with_both_tools_off()
    {
        var settings = Load("""{ "language": "tr", "brightnessStep": 5 }""");

        Assert.Equal((LanguageChoice.Tr, 5), (settings.Language, settings.BrightnessStep));
        Assert.Equal(new CrosshairSettings(), settings.Crosshair);
        Assert.Equal(new TimerSettings(), settings.Timer);
        Assert.False(settings.Crosshair.Enabled);
        Assert.False(settings.Timer.Visible);
    }

    [Fact]
    public void Values_are_clamped_and_unknown_names_fall_back()
    {
        var settings = Load("""
            {
              "crosshair": { "enabled": true, "shape": "star", "color": "blue", "size": 9999, "thickness": -1,
                "gap": -5, "outlineThickness": 90, "opacity": 0, "monitor": " ", "offsetX": 100000, "offsetY": -100000 },
              "timer": { "durationSeconds": 0, "textSize": 1, "color": "abc", "endColor": null,
                "backgroundOpacity": 500, "placement": { "anchor": 42, "offsetX": -99999 } }
            }
            """);

        Assert.Equal(
            new CrosshairSettings
            {
                Enabled = true, Size = 200, Thickness = 1, Gap = 0, OutlineThickness = 5, Opacity = 10,
                OffsetX = 500, OffsetY = -500,
            },
            settings.Crosshair);
        Assert.Equal(
            new TimerSettings
            {
                DurationSeconds = 1, TextSize = 12, Color = "#AABBCC", BackgroundOpacity = 100,
                Placement = new OverlayPlacement { OffsetX = -4000 },
            }.Normalized() with { Placement = settings.Timer.Placement },
            settings.Timer);
        Assert.Equal((-4000, true), (settings.Timer.Placement.OffsetX, Enum.IsDefined(settings.Timer.Placement.Anchor)));
    }

    [Fact]
    public void Missing_objects_give_defaults_and_settings_survive_saving()
    {
        Assert.Equal(new TimerSettings(), Load("""{ "crosshair": null, "timer": null }""").Timer);

        var store = new SettingsStore(Path.Combine(_directory, "saved.json"));
        var saved = new AppSettings
        {
            Crosshair = new CrosshairSettings { Enabled = true, Shape = CrosshairShape.CircleDot, Monitor = "x" },
            Timer = new TimerSettings
            {
                Visible = true, CountUp = true, Sound = true,
                Placement = new OverlayPlacement { Anchor = OverlayAnchor.BottomRight, Monitor = "y" },
            },
        };
        Assert.True(store.Save(saved));
        var loaded = store.Load();

        Assert.Equal(saved.Crosshair, loaded.Crosshair);
        Assert.Equal(saved.Timer, loaded.Timer);
    }

    [Theory]
    [InlineData("#00ff7f", "#00FF7F")]
    [InlineData(" 123 ", "#112233")]
    [InlineData("#12345", null)]
    [InlineData("#GGGGGG", null)]
    [InlineData("", null)]
    public void Colour_codes(string text, string? stored) =>
        Assert.Equal(stored ?? "#FF00FF", OverlayColor.Normalize(text, OverlayColor.Magenta));

    [Fact]
    public void The_new_actions_round_trip_and_have_no_default_keys()
    {
        var map = HotkeyMap.FromEntries([], new NoLayouts());
        foreach (var action in new[]
        {
            HotkeyAction.ToggleCrosshair, HotkeyAction.StartPauseTimer, HotkeyAction.ResetTimer,
            HotkeyAction.ToggleTimer,
        })
        {
            Assert.True(HotkeyAction.TryParse(action.ToString(), out var parsed));
            Assert.Equal(action, parsed);
            Assert.Null(map.Get(action));
        }
    }

    private sealed class NoLayouts : IKeyboardLayouts
    {
        public bool ProducesAltGrCharacter(int virtualKey, bool shift) => false;
    }
}

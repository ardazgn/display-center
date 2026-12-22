using DisplayCenter.App.Interop;

namespace DisplayCenter.App.Tests;

public sealed class InteropTests
{
    private static readonly PixelRect Screen = new(0, 0, 1920, 1080);
    private static readonly PixelSize Panel = new(360, 500);

    public static TheoryData<int, int, int, int, int, int> Taskbars => new()
    {
        // Work area, expected position.
        { 0, 0, 1920, 1032, 1548, 520 },
        { 0, 48, 1920, 1080, 1548, 60 },
        { 48, 0, 1920, 1080, 60, 568 },
        { 0, 0, 1872, 1080, 1500, 568 },
    };

    [Theory]
    [MemberData(nameof(Taskbars))]
    public void The_panel_sits_beside_the_taskbar_on_any_edge(int left, int top, int right, int bottom, int x, int y)
    {
        var area = new ScreenArea(Screen, new PixelRect(left, top, right, bottom), 1);

        Assert.Equal(new PixelPoint(x, y), FlyoutPlacement.Place(area, new PixelPoint(1700, 1060), Panel));
    }

    [Fact]
    public void Margins_scale_with_the_screen_and_screens_left_of_the_primary_work()
    {
        var area = new ScreenArea(new(-2560, 0, 0, 1440), new(-2560, 0, 0, 1368), 1.5);

        var position = FlyoutPlacement.Place(area, new PixelPoint(-200, 1400), new PixelSize(540, 750));

        Assert.Equal(new PixelPoint(-558, 600), position);
    }

    [Fact]
    public void A_hidden_taskbar_is_found_from_where_the_icon_was_clicked()
    {
        var area = new ScreenArea(Screen, Screen, 1);

        Assert.Equal(TaskbarEdge.Top, FlyoutPlacement.Edge(area, new PixelPoint(1500, 5)));
        Assert.Equal(new PixelPoint(1548, 520), FlyoutPlacement.Place(area, new PixelPoint(1700, 1075), Panel));
    }

    [Fact]
    public void A_panel_taller_than_the_screen_starts_at_the_top()
    {
        var area = new ScreenArea(Screen, new PixelRect(0, 0, 1920, 1032), 1);

        Assert.Equal(0, FlyoutPlacement.Place(area, new PixelPoint(1700, 1060), new PixelSize(360, 2000)).Y);
    }

    [Fact]
    public void Clicking_the_tray_icon_closes_an_open_panel_and_does_not_reopen_it()
    {
        long now = 1000;
        var toggle = new FlyoutToggle(() => now);

        toggle.Pressed(isOpen: false);
        Assert.True(toggle.Released());

        // Pressing on the taskbar deactivates and closes the panel before the icon hears about it.
        now = 5000;
        toggle.Closed();
        toggle.Pressed(isOpen: false);
        now = 5600; // The button was held down for a while.
        Assert.False(toggle.Released());

        // Or the press arrives first.
        toggle.Pressed(isOpen: true);
        Assert.False(toggle.Released());

        // Closed long ago: opens.
        now = 9000;
        toggle.Pressed(isOpen: false);
        Assert.True(toggle.Released());
    }
}

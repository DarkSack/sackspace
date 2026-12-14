using SackSpace.Core;

namespace SackSpace.Tests;

public class MonitorDragTests
{
    [Theory]
    [InlineData(-1360, -39, 1, -1000, 161, 320, 180)]
    [InlineData(0, 0, 1.25, 450, 300, 320, 220)]
    [InlineData(1287, 1080, 1, 1647, 1280, 320, 180)]
    public void Moving_to_another_monitor_keeps_the_grab_offset_and_logical_size(
        double left, double top, double scale, double cursorX, double cursorY, double x, double y)
    {
        var panel = new Rect(24, 96, 320, 200);
        var moved = LayoutMath.DragToMonitor(panel, new Rect(left, top, 1920, 1080), scale, cursorX, cursorY, 40, 20);
        Assert.Equal(new Rect(x, y, 320, 200), moved);
    }

    [Fact]
    public void A_drop_at_the_destination_edge_stays_inside_the_work_area()
    {
        var area = new Rect(0, 72, 1280, 728);
        var raw = LayoutMath.DragToMonitor(new Rect(0, 0, 320, 200), new Rect(1287, 1080, 1280, 800), 1, 2550, 1870, 40, 20);
        var moved = LayoutMath.SnapMove(raw, [], area);
        Assert.Equal(area.Right, moved.Right);
        Assert.Equal(area.Bottom, moved.Bottom);
        Assert.Equal(320, moved.Width);
        Assert.Equal(200, moved.Height);
    }
}

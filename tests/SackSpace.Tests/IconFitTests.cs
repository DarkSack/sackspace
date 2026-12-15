using SackSpace.Core.Dock;

namespace SackSpace.Tests;

public class IconFitTests
{
    private const int N = 100;

    private static IconFit Draw(Func<int, int, bool> inside)
    {
        var px = new byte[N * N * 4];
        for (var y = 0; y < N; y++)
            for (var x = 0; x < N; x++)
                if (inside(x, y)) px[(y * N + x) * 4 + 3] = 255;
        return IconFit.Measure(px, N, N, N * 4);
    }

    private static bool Circle(int x, int y) => Math.Pow(x - 49.5, 2) + Math.Pow(y - 49.5, 2) <= 2500;

    [Fact]
    public void A_circle_is_drawn_bigger_than_a_square_so_both_weigh_the_same()
    {
        var square = Draw((_, _) => true);
        var circle = Draw(Circle);
        Assert.Equal(IconFit.Side, square.Scale, 3);
        Assert.InRange(circle.Scale, 0.92, 0.93); // 0.82 · 2/√π
    }

    [Fact]
    public void An_icon_with_air_around_it_is_enlarged_and_centred()
    {
        var fit = Draw((x, y) => x >= 10 && x < 60 && y >= 30 && y < 80);
        Assert.Equal(IconFit.Side * 2, fit.Scale, 3);
        Assert.Equal(0.35, fit.CenterX, 3);
        Assert.Equal(0.55, fit.CenterY, 3);
    }

    [Fact]
    public void A_thin_icon_never_outgrows_its_cell()
    {
        var fit = Draw((_, y) => y is >= 45 and < 55);
        Assert.Equal(IconFit.Longest, fit.Scale, 3);
    }

    [Fact]
    public void An_empty_image_is_drawn_as_it_comes() => Assert.Equal(IconFit.Whole, Draw((_, _) => false));
}

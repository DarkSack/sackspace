namespace SackSpace.Core.Dock;

/// <summary>
/// How to draw an app's icon so every icon looks the same size. Shell icons fill their square very
/// differently (a full-bleed tile, a circle, a folder with air around it), so equal squares look uneven.
/// </summary>
/// <param name="Scale">The image's side, in cells.</param>
/// <param name="CenterX">Centre of what is drawn, 0 to 1 across the image.</param>
/// <param name="CenterY">Centre of what is drawn, 0 to 1 down the image.</param>
public readonly record struct IconFit(double Scale, double CenterX, double CenterY)
{
    /// <summary>A solid square takes this much of the cell's side; other shapes get the same area.</summary>
    public const double Side = 0.82;
    /// <summary>No icon gets wider or taller than this part of the cell.</summary>
    public const double Longest = 0.94;

    public static readonly IconFit Whole = new(Side, 0.5, 0.5);

    /// <summary>Same area for all, centred on what is drawn, from a 32-bit image with alpha in the last byte.</summary>
    public static IconFit Measure(ReadOnlySpan<byte> pixels, int width, int height, int stride)
    {
        int left = width, top = height, right = -1, bottom = -1;
        long sum = 0;
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
            {
                var a = pixels[y * stride + x * 4 + 3];
                sum += a;
                if (a < 40) continue; // soft shadows and glows do not count as the icon's edge
                if (x < left) left = x;
                if (x > right) right = x;
                if (y < top) top = y;
                if (y > bottom) bottom = y;
            }
        if (right < 0) return Whole;
        var area = sum / (255.0 * width * height);
        var longest = Math.Max((right - left + 1) / (double)width, (bottom - top + 1) / (double)height);
        var scale = Math.Min(Side / Math.Sqrt(area), Longest / longest);
        return new IconFit(scale, (left + right + 1) / 2.0 / width, (top + bottom + 1) / 2.0 / height);
    }
}

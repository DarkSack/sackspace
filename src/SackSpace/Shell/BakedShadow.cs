using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace SackSpace.Shell;

/// <summary>
/// A panel's drop shadow, drawn once into a bitmap. A live DropShadowEffect is
/// recomputed in software on every frame its panel moves or fades (the app renders in
/// software), which made every animation crawl; a bitmap costs nothing to redraw.
/// Past the corners a shadow is the same all along, so one small bitmap serves every
/// larger size, its middle stretched: one per size took 1 MB per panel, kept for good.
/// The shadow spills outside the element's bounds by Pad.
/// </summary>
public sealed class BakedShadow : FrameworkElement
{
    public const double Pad = 40;
    private static readonly Dictionary<(int W, int H, int R, int Dpi), ImageSource> Cache = new();

    public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
        nameof(Radius), typeof(double), typeof(BakedShadow), new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Radius
    {
        get => (double)GetValue(RadiusProperty);
        set => SetValue(RadiusProperty, value);
    }

    public BakedShadow()
    {
        IsHitTestVisible = false;
        // Baked at the drag strength; at rest it shows at 62 % (≈ the old 0.26 opacity).
        Opacity = 0.62;
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); // no seams between the nine pieces
        SetResourceReference(OpacityProperty, "ShadowOpacity"); // the theme's «shadow»
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 8 || h < 8) return;
        var scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var bmp = (BitmapSource)Get(w, h, Radius, scale);
        var (xs, px) = Cuts(w, Radius, scale, bmp.PixelWidth);
        var (ys, py) = Cuts(h, Radius, scale, bmp.PixelHeight);
        for (var i = 0; i < px.Length - 1; i++)
            for (var j = 0; j < py.Length - 1; j++)
                dc.DrawImage(px.Length == 2 && py.Length == 2 ? bmp : new CroppedBitmap(bmp, new Int32Rect(px[i], py[j], px[i + 1] - px[i], py[j + 1] - py[j])),
                    new Rect(new Point(xs[i], ys[j]), new Point(xs[i + 1], ys[j + 1])));
    }

    /// <summary>The longest side worth drawing: both ends with the shadow's reach inside, and a middle to stretch.</summary>
    public static double Longest(double radius) => 2 * (Math.Round(radius) + Reach) + 8;
    /// <summary>How far inside the edge the blur still changes.</summary>
    public const double Reach = 44;

    /// <summary>Where one side is cut, on the element and on the bitmap: whole if it fits, else end, middle, end.</summary>
    private static (double[] At, int[] Pixel) Cuts(double length, double radius, double scale, int pixels)
    {
        if (length <= Longest(radius)) return ([-Pad, length + Pad], [0, pixels]);
        var end = (int)Math.Round((Pad + Math.Round(radius) + Reach) * scale);
        return ([-Pad, end / scale - Pad, length + Pad - end / scale, length + Pad], [0, end, pixels - end, pixels]);
    }

    /// <summary>The shadow of that size, or of the largest one worth drawing: its middle is for stretching.</summary>
    public static ImageSource Get(double w, double h, double radius, double scale)
    {
        w = Math.Min(w, Longest(radius));
        h = Math.Min(h, Longest(radius));
        var key = ((int)Math.Round(w), (int)Math.Round(h), (int)Math.Round(radius), (int)Math.Round(scale * 96));
        if (Cache.TryGetValue(key, out var cached)) return cached;
        if (Cache.Count > 64) Cache.Clear(); // shortcut: a resize drag bakes one per size; dropping all is fine at this size

        var shape = new Border
        {
            Width = Math.Max(1, key.Item1 - 4), Height = Math.Max(1, key.Item2 - 4), CornerRadius = new CornerRadius(radius),
            Background = Brushes.Black, Margin = new Thickness(Pad + 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Effect = new DropShadowEffect { BlurRadius = 32, ShadowDepth = 5, Direction = 270, Opacity = 0.42, RenderingBias = RenderingBias.Quality },
        };
        var size = new Size(key.Item1 + 2 * Pad, key.Item2 + 2 * Pad);
        var root = new Grid { Width = size.Width, Height = size.Height };
        root.Children.Add(shape);
        root.Measure(size);
        root.Arrange(new Rect(size));
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        bmp.Freeze();
        return Cache[key] = bmp;
    }
}

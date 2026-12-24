using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SackSpace.Shell;

namespace SackSpace.Docking;

/// <summary>
/// The body of the Dock and of its previews: shadow outside, lit edge, shine on top, and the fill.
/// With live glass under it the fill is all but transparent (it still takes the clicks) and the shadow
/// is cut out where the glass shows. It can grow along the bar without a new layout.
/// </summary>
internal sealed class DockPlate : FrameworkElement
{
    private ImageSource[]? _slices;
    private ImageSource? _sliced;

    public static readonly DependencyProperty GrowProperty = DependencyProperty.Register(nameof(Grow), typeof(double), typeof(DockPlate),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, (d, _) => ((DockPlate)d).ShapeChanged?.Invoke()));

    /// <summary>DIPs added at each end of the bar (negative: shorter than its place).</summary>
    public double Grow { get => (double)GetValue(GrowProperty); set => SetValue(GrowProperty, value); }

    public event Action? ShapeChanged;

    public double Corner { get; set; } = 16;
    public bool Vertical { get; set; }
    /// <summary>The fill; null = live glass is under this plate.</summary>
    public Color? Fill { get; set; }

    /// <summary>What is drawn, in this element's own coordinates.</summary>
    public Rect Shape => Vertical
        ? new Rect(0, -Grow, ActualWidth, Math.Max(0, ActualHeight + 2 * Grow))
        : new Rect(-Grow, 0, Math.Max(0, ActualWidth + 2 * Grow), ActualHeight);

    protected override void OnRender(DrawingContext dc)
    {
        var r = Shape;
        if (r.Width < 8 || r.Height < 8) return;
        var corner = Math.Min(Corner, Math.Min(r.Width, r.Height) / 2);
        DrawShadow(dc, r, corner);

        // One step of alpha is invisible and still catches the pointer in a layered window.
        dc.DrawRoundedRectangle(new SolidColorBrush(Fill ?? Color.FromArgb(1, 0, 0, 0)), null, r, corner, corner);
        dc.DrawRoundedRectangle((Brush)FindResource("GlassHighlightBrush"), null, r, corner, corner);

        // A dark hairline outside and the lit rim inside: the edge reads over light and dark windows alike.
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), 1), Rect.Inflate(r, 0.5, 0.5), corner + 0.5, corner + 0.5);
        var rim = ((Thickness)FindResource("RimThickness")).Top;
        if (rim > 0)
        {
            var inner = Math.Max(0, corner - rim / 2);
            dc.DrawRoundedRectangle(null, new Pen((Brush)FindResource("GlassBorderBrush"), rim), Rect.Inflate(r, -rim / 2, -rim / 2), inner, inner);
        }
    }

    /// <summary>The baked shadow in three slices, so it follows the plate as it grows without baking another.</summary>
    private void DrawShadow(DrawingContext dc, Rect r, double corner)
    {
        var strength = (double)FindResource("ShadowOpacity");
        if (strength <= 0) return;
        const double pad = BakedShadow.Pad;
        // The bitmap is no longer than the shadow needs: the middle slice is stretched to the plate.
        var along = Math.Min(Vertical ? ActualHeight : ActualWidth, BakedShadow.Longest(corner));
        var cap = Math.Min(pad + corner + BakedShadow.Reach, (along + 2 * pad) / 2 - 1);
        var baked = BakedShadow.Get(ActualWidth, ActualHeight, corner, VisualTreeHelper.GetDpi(this).DpiScaleX);
        if (baked != _sliced)
        {
            _sliced = baked;
            var bmp = Hollow((BitmapSource)baked, corner);
            int length = Vertical ? bmp.PixelHeight : bmp.PixelWidth, other = Vertical ? bmp.PixelWidth : bmp.PixelHeight;
            var end = (int)Math.Round(cap / (along + 2 * pad) * length);
            ImageSource Cut(int from, int size) => new CroppedBitmap(bmp, Vertical ? new Int32Rect(0, from, other, size) : new Int32Rect(from, 0, size, other));
            _slices = [Cut(0, end), Cut(end, length - 2 * end), Cut(length - end, end)];
        }
        var all = Rect.Inflate(r, pad, pad);
        Rect Part(double from, double size) => Vertical ? new Rect(all.X, all.Y + from, all.Width, size) : new Rect(all.X + from, all.Y, size, all.Height);
        var total = Vertical ? all.Height : all.Width;

        dc.PushOpacity(strength);
        dc.DrawImage(_slices![0], Part(0, cap));
        if (total > 2 * cap) dc.DrawImage(_slices[1], Part(cap, total - 2 * cap));
        dc.DrawImage(_slices[2], Part(total - cap, cap));
        dc.Pop();
    }

    /// <summary>The shadow with the plate's shape cut out, so it does not darken the glass. Cut once here: a clip on every frame nearly doubled the cost of magnifying.</summary>
    private RenderTargetBitmap Hollow(BitmapSource baked, double corner)
    {
        const double pad = BakedShadow.Pad;
        var all = new Rect(0, 0, baked.Width, baked.Height);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(all), new RectangleGeometry(Rect.Inflate(all, -pad, -pad), corner, corner)));
            dc.DrawImage(baked, all);
            dc.Pop();
        }
        var bmp = new RenderTargetBitmap(baked.PixelWidth, baked.PixelHeight, baked.DpiX, baked.DpiY, PixelFormats.Pbgra32);
        bmp.Render(visual);
        bmp.Freeze();
        return bmp;
    }
}

namespace SackSpace.Core.Themes;

/// <summary>WCAG contrast, for raising a panel's tint until its text reads over the wallpaper behind it.</summary>
public static class Contrast
{
    public const double Text = 4.5;
    /// <summary>Never more than this: the panel stays glass.</summary>
    public const double MaxOpacity = 0.95;

    public static double Ratio(Argb a, Argb b)
    {
        double la = a.Luminance, lb = b.Luminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The tint laid over the backdrop at that opacity, blended the way WPF draws it (in sRGB).</summary>
    public static Argb Over(Argb backdrop, Argb tint, double opacity)
    {
        byte Mix(byte b, byte t) => (byte)Math.Round(b + (t - b) * opacity);
        return new Argb(255, Mix(backdrop.R, tint.R), Mix(backdrop.G, tint.G), Mix(backdrop.B, tint.B));
    }

    /// <summary>
    /// The lowest opacity, from <paramref name="opacity"/> up, at which the text reaches 4.5:1 over the
    /// tinted backdrop; <see cref="MaxOpacity"/> if it never does (or the given one, if higher).
    /// </summary>
    public static double OpacityFor(Argb backdrop, Argb tint, Argb text, double opacity)
    {
        for (var o = opacity; o < MaxOpacity; o += 0.01)
            if (Ratio(Over(backdrop, tint, o), text) >= Text) return Math.Round(o, 2);
        return Math.Max(opacity, MaxOpacity);
    }
}

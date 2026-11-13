using System.Globalization;

namespace TurboSkimmer.Imaging;

/// <summary>An sRGB colour with 8 bits per channel. <see cref="ToString"/> gives "#RRGGBB".</summary>
public readonly record struct Rgb(byte R, byte G, byte B)
{
    /// <summary>The linear value of each 8-bit sRGB channel value. A table, because Math.Pow is slow.</summary>
    private static readonly double[] LinearChannel = BuildLinearTable();

    /// <summary>#000000.</summary>
    public static Rgb Black => new(0, 0, 0);

    /// <summary>#FFFFFF.</summary>
    public static Rgb White => new(255, 255, 255);

    /// <summary>The relative luminance from WCAG 2: 0 for black, 1 for white.</summary>
    public double RelativeLuminance =>
        (0.2126 * LinearChannel[R]) + (0.7152 * LinearChannel[G]) + (0.0722 * LinearChannel[B]);

    /// <summary>The WCAG 2 contrast ratio of two colours: 1 (same luminance) to 21 (black and white).
    /// The order of the arguments does not matter.</summary>
    public static double ContrastRatio(Rgb a, Rgb b)
    {
        double la = a.RelativeLuminance;
        double lb = b.RelativeLuminance;
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>The squared Euclidean distance in RGB space: 0 to 195075.</summary>
    public int DistanceSquared(Rgb other)
    {
        int dr = R - other.R;
        int dg = G - other.G;
        int db = B - other.B;
        return (dr * dr) + (dg * dg) + (db * db);
    }

    /// <summary>The colour as "#RRGGBB" with upper-case hex digits.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");

    private static double[] BuildLinearTable()
    {
        double[] table = new double[256];
        for (int i = 0; i < table.Length; i++)
        {
            // WCAG 2.2 uses 0.04045 (older texts say 0.03928). No 8-bit value lies between them.
            double s = i / 255.0;
            table[i] = s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return table;
    }
}

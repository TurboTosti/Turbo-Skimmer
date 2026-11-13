using TurboSkimmer.Geometry;

namespace TurboSkimmer.Imaging;

/// <summary>
/// Finds the background and text colour of a word box (R5, R6). It works for dark text on light, light text
/// on dark (R23) and anti-aliased text, because it only asks which pixels differ most from the background.
/// </summary>
/// <remarks>
/// A 1440p page has about 1500 words, so this runs about 1500 times per overlay. It uses 256-bin histograms on
/// the stack instead of sorted lists: no heap allocation per word, and linear time.
/// </remarks>
public static class ColorSampler
{
    /// <summary>The default ring width: the background comes from the pixels 1 to 3 px outside the box.</summary>
    public const int DefaultRing = 3;

    /// <summary>Below this WCAG contrast ratio the colours are not reliable.</summary>
    public const double MinReliableContrast = 1.4;

    /// <summary>The text colour is the mean of this percentage of box pixels: the ones farthest from the background.</summary>
    public const int ForegroundPercent = 15;

    /// <summary>The text colour uses at least this many pixels (or all pixels of a smaller box).</summary>
    public const int MinForegroundPixels = 4;

    private const int Bins = 256;

    /// <summary>Samples the background and text colour of one word box.</summary>
    /// <param name="pixels">The captured image.</param>
    /// <param name="box">The word box in image pixels. Parts outside the image are ignored.</param>
    /// <param name="ring">The width of the background ring around the box, at least 1.</param>
    /// <returns>The colours. <see cref="WordColors.IsReliable"/> is false when the box has no pixels in the
    /// image or the contrast ratio is below <see cref="MinReliableContrast"/>.</returns>
    public static WordColors Sample(PixelBuffer pixels, PixelRect box, int ring = DefaultRing)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(ring, 1);

        PixelRect inside = box.Intersect(pixels.Bounds);
        if (inside.IsEmpty)
        {
            return new WordColors(Rgb.Black, Rgb.Black, 1.0, IsReliable: false);
        }

        Rgb background = SampleBackground(pixels, inside, ring);
        Rgb foreground = SampleForeground(pixels, inside, background);
        double contrast = Rgb.ContrastRatio(background, foreground);
        return new WordColors(background, foreground, contrast, contrast >= MinReliableContrast);
    }

    /// <summary>The per-channel median of the ring around the box (clipped to the image). If the ring has no
    /// pixels (the box covers the image), the median of the box border pixels.</summary>
    private static Rgb SampleBackground(PixelBuffer pixels, PixelRect inside, int ring)
    {
        // Three histograms in one block: blue at 0, green at 256, red at 512.
        Span<int> histogram = stackalloc int[3 * Bins];
        int count = AddRing(pixels, inside, ring, histogram);
        if (count == 0)
        {
            count = AddBorder(pixels, inside, histogram);
        }

        return new Rgb(
            Median(histogram.Slice(2 * Bins, Bins), count),
            Median(histogram.Slice(Bins, Bins), count),
            Median(histogram[..Bins], count));
    }

    private static int AddRing(PixelBuffer pixels, PixelRect inside, int ring, Span<int> histogram)
    {
        PixelRect outer = inside.Inflate(ring, ring).Intersect(pixels.Bounds);
        int count = 0;
        for (int y = outer.Y; y < outer.Bottom; y++)
        {
            if (y < inside.Y || y >= inside.Bottom)
            {
                count += AddSpan(pixels, y, outer.X, outer.Right, histogram);
            }
            else
            {
                count += AddSpan(pixels, y, outer.X, inside.X, histogram);
                count += AddSpan(pixels, y, inside.Right, outer.Right, histogram);
            }
        }

        return count;
    }

    private static int AddBorder(PixelBuffer pixels, PixelRect inside, Span<int> histogram)
    {
        int count = AddSpan(pixels, inside.Y, inside.X, inside.Right, histogram);
        if (inside.Height > 1)
        {
            count += AddSpan(pixels, inside.Bottom - 1, inside.X, inside.Right, histogram);
        }

        for (int y = inside.Y + 1; y < inside.Bottom - 1; y++)
        {
            count += AddSpan(pixels, y, inside.X, inside.X + 1, histogram);
            if (inside.Width > 1)
            {
                count += AddSpan(pixels, y, inside.Right - 1, inside.Right, histogram);
            }
        }

        return count;
    }

    /// <summary>Adds the pixels x0..x1-1 of row y to the three channel histograms.</summary>
    private static int AddSpan(PixelBuffer pixels, int y, int x0, int x1, Span<int> histogram)
    {
        if (x1 <= x0)
        {
            return 0;
        }

        ReadOnlySpan<byte> row = pixels.Data.AsSpan(
            (y * pixels.Stride) + (x0 * PixelBuffer.BytesPerPixel), (x1 - x0) * PixelBuffer.BytesPerPixel);
        for (int i = 0; i < row.Length; i += PixelBuffer.BytesPerPixel)
        {
            histogram[row[i]]++;
            histogram[Bins + row[i + 1]]++;
            histogram[(2 * Bins) + row[i + 2]]++;
        }

        return x1 - x0;
    }

    /// <summary>The lower median of <paramref name="count"/> values in a histogram.</summary>
    private static byte Median(ReadOnlySpan<int> histogram, int count)
    {
        int target = (count - 1) / 2;
        int cumulative = 0;
        for (int value = 0; value < Bins; value++)
        {
            cumulative += histogram[value];
            if (cumulative > target)
            {
                return (byte)value;
            }
        }

        return Bins - 1;
    }

    /// <summary>The mean of the box pixels farthest from the background: the top 15%, at least 4 pixels.</summary>
    /// <remarks>The distance is the mean absolute channel difference (0..255), so it fits a 256-bin histogram.
    /// Each bin also sums the colours of its pixels, so one pass over the box is enough.</remarks>
    private static Rgb SampleForeground(PixelBuffer pixels, PixelRect inside, Rgb background)
    {
        Span<int> counts = stackalloc int[Bins];
        Span<long> sums = stackalloc long[3 * Bins];
        AddDistances(pixels, inside, background, counts, sums);

        long total = inside.Area;
        long wanted = Math.Min(total, Math.Max(MinForegroundPixels, CeilPercent(total, ForegroundPercent)));
        return MeanOfFarthest(counts, sums, wanted);
    }

    private static void AddDistances(PixelBuffer pixels, PixelRect inside, Rgb background, Span<int> counts, Span<long> sums)
    {
        int bgB = background.B;
        int bgG = background.G;
        int bgR = background.R;
        int rowBytes = inside.Width * PixelBuffer.BytesPerPixel;
        for (int y = inside.Y; y < inside.Bottom; y++)
        {
            ReadOnlySpan<byte> row = pixels.Data.AsSpan((y * pixels.Stride) + (inside.X * PixelBuffer.BytesPerPixel), rowBytes);
            for (int i = 0; i < row.Length; i += PixelBuffer.BytesPerPixel)
            {
                int b = row[i];
                int g = row[i + 1];
                int r = row[i + 2];
                int distance = (Abs(b - bgB) + Abs(g - bgG) + Abs(r - bgR)) / 3;
                counts[distance]++;
                int s = 3 * distance;
                sums[s] += b;
                sums[s + 1] += g;
                sums[s + 2] += r;
            }
        }
    }

    /// <summary>Walks the distance bins from far to near until <paramref name="wanted"/> pixels are in. The last
    /// bin can be taken in part: it then adds its mean colour for the pixels still needed.</summary>
    private static Rgb MeanOfFarthest(ReadOnlySpan<int> counts, ReadOnlySpan<long> sums, long wanted)
    {
        double sumB = 0;
        double sumG = 0;
        double sumR = 0;
        long remaining = wanted;
        for (int distance = Bins - 1; distance >= 0 && remaining > 0; distance--)
        {
            int count = counts[distance];
            if (count == 0)
            {
                continue;
            }

            double share = count <= remaining ? 1.0 : (double)remaining / count;
            int s = 3 * distance;
            sumB += sums[s] * share;
            sumG += sums[s + 1] * share;
            sumR += sums[s + 2] * share;
            remaining -= Math.Min(count, remaining);
        }

        return new Rgb(ToByte(sumR / wanted), ToByte(sumG / wanted), ToByte(sumB / wanted));
    }

    /// <summary>ceil(total × percent / 100) in integers, so no floating-point error adds a pixel.</summary>
    private static long CeilPercent(long total, int percent) => ((total * percent) + 99) / 100;

    private static int Abs(int value)
    {
        int mask = value >> 31;
        return (value ^ mask) - mask;
    }

    private static byte ToByte(double value) => (byte)Math.Clamp((int)Math.Round(value, MidpointRounding.AwayFromZero), 0, 255);
}

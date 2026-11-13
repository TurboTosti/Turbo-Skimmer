using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.TestSupport;

/// <summary>
/// Builds synthetic BGRA buffers in memory for tests: solid colours, rectangles, blocky anti-aliased text,
/// noise and outlier pixels. Nothing is written to disk (R17).
/// </summary>
internal static class TestImages
{
    /// <summary>Glyph size in cells. Text advances 6 cells per character (one empty column between glyphs).</summary>
    public const int GlyphColumns = 5;

    /// <summary>Glyph height in cells.</summary>
    public const int GlyphRows = 7;

    /// <summary>The value of row padding bytes, so a reader that uses them gives visibly wrong colours.</summary>
    public const byte PaddingMarker = 0x7F;

    private static readonly Dictionary<char, string[]> Glyphs = new()
    {
        ['D'] = ["####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####."],
        ['E'] = ["#####", "#....", "#....", "####.", "#....", "#....", "#####"],
        ['H'] = ["#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['L'] = ["#....", "#....", "#....", "#....", "#....", "#....", "#####"],
        ['O'] = [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
        ['R'] = ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
        ['T'] = ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
        ['W'] = ["#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#"],
        ['X'] = ["#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#"],
    };

    /// <summary>A buffer of one colour. <paramref name="stridePadding"/> extra bytes per row get <see cref="PaddingMarker"/>.</summary>
    public static PixelBuffer Solid(int width, int height, Rgb color, int stridePadding = 0)
    {
        int stride = (width * PixelBuffer.BytesPerPixel) + stridePadding;
        byte[] data = new byte[stride * height];
        Array.Fill(data, PaddingMarker);
        var buffer = new PixelBuffer(width, height, stride, data);
        FillRect(buffer, buffer.Bounds, color);
        return buffer;
    }

    /// <summary>A solid buffer with rectangles drawn on it, in order.</summary>
    public static PixelBuffer WithRects(int width, int height, Rgb background, params (PixelRect Rect, Rgb Color)[] rects)
    {
        PixelBuffer buffer = Solid(width, height, background);
        foreach ((PixelRect rect, Rgb color) in rects)
        {
            FillRect(buffer, rect, color);
        }

        return buffer;
    }

    /// <summary>Fills the part of <paramref name="rect"/> that lies inside the buffer.</summary>
    public static void FillRect(PixelBuffer buffer, PixelRect rect, Rgb color)
    {
        PixelRect clipped = rect.Intersect(buffer.Bounds);
        for (int y = clipped.Y; y < clipped.Bottom; y++)
        {
            for (int x = clipped.X; x < clipped.Right; x++)
            {
                buffer.SetPixel(x, y, color);
            }
        }
    }

    /// <summary>The width in pixels of <paramref name="text"/> drawn with <see cref="DrawText"/>.</summary>
    public static double TextWidth(string text, double cell) => ((text.Length * (GlyphColumns + 1)) - 1) * cell;

    /// <summary>
    /// Draws blocky text with exact anti-aliasing. Each glyph cell is a square of <paramref name="cell"/> px at a
    /// fractional position. A pixel gets the mix of its old colour and <paramref name="color"/> by the area the
    /// cells cover, like anti-aliased text on a screen. Known letters: D E H L O R T W X, and spaces.
    /// </summary>
    /// <returns>The ink box: the smallest rectangle that holds every pixel the text touches.</returns>
    public static PixelRect DrawText(PixelBuffer buffer, double x, double y, double cell, string text, Rgb color)
    {
        PixelRect area = PixelRect.FromDouble(x, y, TextWidth(text, cell), GlyphRows * cell);
        double[] coverage = new double[area.Width * area.Height];
        for (int k = 0; k < text.Length; k++)
        {
            if (text[k] == ' ')
            {
                continue;
            }

            if (!Glyphs.TryGetValue(text[k], out string[]? glyph))
            {
                throw new ArgumentException($"The test font has no glyph for '{text[k]}'.", nameof(text));
            }

            for (int row = 0; row < GlyphRows; row++)
            {
                for (int column = 0; column < GlyphColumns; column++)
                {
                    if (glyph[row][column] == '#')
                    {
                        double cellX = x + (((k * (GlyphColumns + 1)) + column) * cell);
                        AddCell(coverage, area, cellX, y + (row * cell), cell);
                    }
                }
            }
        }

        return Blend(buffer, area, coverage, color);
    }

    /// <summary>The pixels at distance 1..<paramref name="ring"/> outside <paramref name="box"/>, inside <paramref name="bounds"/>.</summary>
    public static List<PixelPoint> RingPixels(PixelRect box, int ring, PixelRect bounds)
    {
        var points = new List<PixelPoint>();
        PixelRect outer = box.Inflate(ring, ring).Intersect(bounds);
        for (int y = outer.Y; y < outer.Bottom; y++)
        {
            for (int x = outer.X; x < outer.Right; x++)
            {
                if (!box.Contains(x, y))
                {
                    points.Add(new PixelPoint(x, y));
                }
            }
        }

        return points;
    }

    /// <summary>Sets floor(<paramref name="fraction"/> × count) randomly chosen points to outlier colours.
    /// With no <paramref name="outlier"/> colour, each gets a random colour.</summary>
    /// <returns>The number of points changed.</returns>
    public static int ScatterOutliers(PixelBuffer buffer, IReadOnlyList<PixelPoint> points, double fraction, int seed, Rgb? outlier = null)
    {
        var random = new Random(seed);
        PixelPoint[] shuffled = [.. points];
        random.Shuffle(shuffled);
        int count = (int)Math.Floor(Math.Round(points.Count * fraction, 9));
        for (int i = 0; i < count; i++)
        {
            Rgb color = outlier ?? new Rgb((byte)random.Next(256), (byte)random.Next(256), (byte)random.Next(256));
            buffer.SetPixel(shuffled[i].X, shuffled[i].Y, color);
        }

        return count;
    }

    /// <summary>Adds uniform noise of ±<paramref name="amplitude"/> to every channel of every pixel.</summary>
    public static void AddNoise(PixelBuffer buffer, int amplitude, int seed)
    {
        var random = new Random(seed);
        for (int y = 0; y < buffer.Height; y++)
        {
            for (int x = 0; x < buffer.Width; x++)
            {
                Rgb c = buffer.GetPixel(x, y);
                buffer.SetPixel(x, y, new Rgb(Jitter(c.R), Jitter(c.G), Jitter(c.B)));
            }
        }

        byte Jitter(byte value) => (byte)Math.Clamp(value + random.Next(-amplitude, amplitude + 1), 0, 255);
    }

    /// <summary>Parses "#RRGGBB" (test data only).</summary>
    public static Rgb Hex(string hex) => new(
        Convert.ToByte(hex.Substring(1, 2), 16),
        Convert.ToByte(hex.Substring(3, 2), 16),
        Convert.ToByte(hex.Substring(5, 2), 16));

    /// <summary>Adds the area that the cell [x, x+size) × [y, y+size) covers in each pixel.</summary>
    private static void AddCell(double[] coverage, PixelRect area, double x, double y, double size)
    {
        double right = x + size;
        double bottom = y + size;
        for (int py = (int)Math.Floor(y); py < (int)Math.Ceiling(bottom); py++)
        {
            double coverY = Math.Min(bottom, py + 1) - Math.Max(y, py);
            for (int px = (int)Math.Floor(x); px < (int)Math.Ceiling(right); px++)
            {
                double coverX = Math.Min(right, px + 1) - Math.Max(x, px);
                coverage[((py - area.Y) * area.Width) + (px - area.X)] += coverX * coverY;
            }
        }
    }

    private static PixelRect Blend(PixelBuffer buffer, PixelRect area, double[] coverage, Rgb color)
    {
        PixelRect ink = PixelRect.Empty;
        for (int py = area.Y; py < area.Bottom; py++)
        {
            for (int px = area.X; px < area.Right; px++)
            {
                double a = Math.Min(1.0, coverage[((py - area.Y) * area.Width) + (px - area.X)]);
                if (a <= 1e-9 || !buffer.Bounds.Contains(px, py))
                {
                    continue;
                }

                Rgb old = buffer.GetPixel(px, py);
                buffer.SetPixel(px, py, new Rgb(Mix(old.R, color.R, a), Mix(old.G, color.G, a), Mix(old.B, color.B, a)));
                ink = ink.Union(new PixelRect(px, py, 1, 1));
            }
        }

        return ink;
    }

    private static byte Mix(byte from, byte to, double amount) =>
        (byte)Math.Round(from + ((to - from) * amount), MidpointRounding.AwayFromZero);
}

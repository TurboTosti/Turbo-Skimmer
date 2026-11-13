using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Core.Tests.TestSupport;

/// <summary>
/// Builds a synthetic OCR page and its pixels for layout tests. A word box comes from the fake ink metrics at a
/// known font size and baseline, rounded to whole pixels like a real OCR box. Inside each box, every second
/// column gets the text colour, so <see cref="ColorSampler"/> finds the background and the text colour.
/// Nothing is written to disk (R17).
/// </summary>
internal sealed class LayoutPage(Rgb background)
{
    /// <summary>The margin around the content when the page sizes itself.</summary>
    public const int Margin = 8;

    private readonly List<List<OcrWordBox>> lines = [];
    private readonly List<(PixelRect Rect, Rgb Color)> fills = [];
    private readonly List<(PixelRect Box, Rgb Ink)> words = [];

    /// <summary>Fills a background area (for example a dark half) before the words are drawn.</summary>
    public LayoutPage Fill(PixelRect rect, Rgb color)
    {
        fills.Add((rect, color));
        return this;
    }

    /// <summary>Starts a new OCR line. The next words go into it.</summary>
    public LayoutPage NewLine()
    {
        lines.Add([]);
        return this;
    }

    /// <summary>Adds a word with a given box to the current line. With no <paramref name="ink"/>, the box gets no
    /// text pixels (a word that is not there).</summary>
    public LayoutPage Word(string text, PixelRect box, Rgb? ink)
    {
        if (lines.Count == 0)
        {
            NewLine();
        }

        lines[^1].Add(new OcrWordBox(text, box));
        if (ink is { } color)
        {
            words.Add((box, color));
        }

        return this;
    }

    /// <summary>Adds a new line of words at a known font size and baseline (see <see cref="LineBoxes"/>).</summary>
    /// <returns>The word boxes.</returns>
    public PixelRect[] Line(IReadOnlyList<string> texts, double x, double baseline, double size, Rgb ink,
        double scaleX = 1, double boxPadding = 0)
    {
        PixelRect[] boxes = LineBoxes(texts, x, baseline, size, scaleX, boxPadding);
        Words(texts, boxes, ink);
        return boxes;
    }

    /// <summary>Adds a new line with the given words and boxes.</summary>
    public LayoutPage Words(IReadOnlyList<string> texts, IReadOnlyList<PixelRect> boxes, Rgb? ink)
    {
        NewLine();
        for (int i = 0; i < texts.Count; i++)
        {
            Word(texts[i], boxes[i], ink);
        }

        return this;
    }

    /// <summary>The boxes of a line of words at a known font size and baseline. The pen starts at
    /// <paramref name="x"/>; between two words there is a gap of max(6, 0.4 × size) px, so the colour ring of
    /// a box does not reach the next word.</summary>
    public static PixelRect[] LineBoxes(IReadOnlyList<string> texts, double x, double baseline, double size,
        double scaleX = 1, double boxPadding = 0)
    {
        var boxes = new PixelRect[texts.Count];
        double pen = x;
        double gap = Math.Max(6, 0.4 * size) + boxPadding;
        for (int i = 0; i < texts.Count; i++)
        {
            boxes[i] = BoxAt(texts[i], pen, baseline, size, scaleX, boxPadding);
            pen += (FakeTextMeasurer.MetricsOf(texts[i]).Advance * size * scaleX) + gap;
        }

        return boxes;
    }

    /// <summary>The box of <paramref name="text"/> drawn with the fake metrics: its ink, grown by
    /// <paramref name="boxPadding"/>, with each edge rounded to the nearest pixel.</summary>
    public static PixelRect BoxAt(string text, double penX, double baseline, double size, double scaleX = 1, double boxPadding = 0)
    {
        InkMetrics m = FakeTextMeasurer.MetricsOf(text);
        return PixelRect.FromLTRB(
            Snap(penX + (m.InkLeft * size * scaleX) - boxPadding),
            Snap(baseline + (m.InkTop * size) - boxPadding),
            Snap(penX + (m.InkRight * size * scaleX) + boxPadding),
            Snap(baseline + (m.InkBottom * size) + boxPadding));
    }

    /// <summary>Makes the page and its pixels. Without a size, the page fits the word boxes and fills plus
    /// <paramref name="margin"/>.</summary>
    public (OcrPage Page, PixelBuffer Pixels) Build(int? width = null, int? height = null, int margin = Margin)
    {
        PixelRect content = PixelRect.Empty;
        foreach (PixelRect rect in lines.SelectMany(line => line.Select(word => word.Bounds)).Concat(fills.Select(f => f.Rect)))
        {
            content = content.Union(rect);
        }

        int w = width ?? Math.Max(1, content.Right + margin);
        int h = height ?? Math.Max(1, content.Bottom + margin);
        PixelBuffer pixels = TestImages.Solid(w, h, background);
        foreach ((PixelRect rect, Rgb color) in fills)
        {
            TestImages.FillRect(pixels, rect, color);
        }

        foreach ((PixelRect box, Rgb ink) in words)
        {
            PaintStrokes(pixels, box, ink);
        }

        OcrLineBox[] ocrLines = [.. lines.Select(line => new OcrLineBox([.. line]))];
        return (new OcrPage(w, h, ocrLines), pixels);
    }

    /// <summary>Every second column of the box (inside the image) gets the text colour.</summary>
    private static void PaintStrokes(PixelBuffer pixels, PixelRect box, Rgb ink)
    {
        PixelRect inside = box.Intersect(pixels.Bounds);
        for (int y = inside.Y; y < inside.Bottom; y++)
        {
            for (int x = inside.X; x < inside.Right; x++)
            {
                if ((x - box.X) % 2 == 0)
                {
                    pixels.SetPixel(x, y, ink);
                }
            }
        }
    }

    /// <summary>Rounds to the nearest pixel edge. Rounding to 9 decimals first removes float noise, so an edge
    /// at 99.99999999999999 is 100.</summary>
    private static int Snap(double value) =>
        (int)Math.Round(Math.Round(value, 9), MidpointRounding.AwayFromZero);
}

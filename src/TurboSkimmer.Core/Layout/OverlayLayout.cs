using System.Runtime.InteropServices;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Layout;

/// <summary>
/// Fits the redrawn words onto the OCR word boxes (D5): one font size and one baseline per OCR line, and one
/// horizontal scale per word, so each redrawn word fills its original box.
/// </summary>
/// <remarks>
/// The line fit uses medians, so one word with a wrong OCR box does not move the whole line. A box has whole
/// pixels, so a fitted size can be up to about 1 / (ink height per px) px off; the redrawn ink edges then
/// still stay within 1 px of the original ink (see the Core tests).
/// </remarks>
public static class OverlayLayout
{
    /// <summary>Products such as 25 × 0.06 can be 1.4999999999999998 in floating point. Rounding to this many
    /// decimals first keeps the midpoint rounding of the cover padding stable.</summary>
    private const int RoundDecimals = 9;

    /// <summary>Builds the overlay scene for one capture.</summary>
    /// <param name="page">The OCR result of the capture, in capture pixels.</param>
    /// <param name="pixels">The captured image. It must have the size of <paramref name="page"/>.</param>
    /// <param name="options">The layout options. They are validated first.</param>
    /// <param name="measurer">Measures the ink of each word. It is called on this thread, one time per distinct split.</param>
    /// <returns>The scene. Words without letters, without ink or with unreliable colours are not in it.</returns>
    /// <exception cref="ArgumentException">The page and the pixels have different sizes, or an option is invalid.</exception>
    public static OverlayScene Build(OcrPage page, PixelBuffer pixels, LayoutOptions options, ITextMeasurer measurer)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(measurer);
        options.Validate();
        if (page.Width != pixels.Width || page.Height != pixels.Height)
        {
            throw new ArgumentException(
                $"The OCR page is {page.Width}x{page.Height} px, but the pixels are {pixels.Width}x{pixels.Height} px. " +
                "Both must come from the same capture.", nameof(page));
        }

        var builder = new SceneBuilder(pixels, options, measurer, page.WordCount);
        foreach (OcrLineBox line in page.Lines)
        {
            builder.AddLine(line);
        }

        return new OverlayScene(pixels.Width, pixels.Height, builder.Words, builder.TextLines);
    }

    /// <summary>The cover padding: max(1, round(size × ratio)) pixels, with the midpoint rounded away from zero.</summary>
    private static int CoverPadding(double fontSizePx, double ratio) =>
        Math.Max(1, (int)Math.Round(Math.Round(fontSizePx * ratio, RoundDecimals), MidpointRounding.AwayFromZero));

    /// <summary>The median of the values; the mean of the two middle values for an even count. Sorts the list.</summary>
    private static double Median(List<double> values)
    {
        Span<double> sorted = CollectionsMarshal.AsSpan(values);
        sorted.Sort();
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>A word with letters and ink, and the font size its box gives.</summary>
    private readonly record struct MeasuredWord(WordSplit Split, PixelRect Box, InkMetrics Ink, double SizeEstimate);

    /// <summary>The state of one <see cref="Build"/> call. The lists are used again for each line, so a page
    /// allocates them only one time.</summary>
    private sealed class SceneBuilder(PixelBuffer pixels, LayoutOptions options, ITextMeasurer measurer, int wordCapacity)
    {
        private readonly Dictionary<WordSplit, InkMetrics> metrics = [];
        private readonly List<MeasuredWord> lineWords = [];
        private readonly List<double> estimates = [];

        public List<OverlayWord> Words { get; } = new(wordCapacity);

        public List<PixelRect> TextLines { get; } = [];

        public void AddLine(OcrLineBox line)
        {
            PixelRect bounds = line.Bounds.Intersect(pixels.Bounds);
            if (!bounds.IsEmpty)
            {
                TextLines.Add(bounds);
            }

            CollectWords(line);
            if (lineWords.Count == 0)
            {
                return;
            }

            double size = FitSize();
            double baseline = FitBaseline(size);
            foreach (MeasuredWord word in lineWords)
            {
                AddWord(word, size, baseline);
            }
        }

        /// <summary>Keeps the words that can be fitted: a box, letters, ink and a positive size estimate. Words
        /// without letters do not vote for the line size: punctuation has so little ink that its box gives a
        /// far wrong size, and the line has nothing to redraw without letter words.</summary>
        private void CollectWords(OcrLineBox line)
        {
            lineWords.Clear();
            double padding2 = 2 * options.BoxPaddingPx;
            foreach (OcrWordBox word in line.Words)
            {
                if (word.Bounds.IsEmpty)
                {
                    continue;
                }

                WordSplit split = BoldSplitter.Split(word.Text, options.BoldRatio, options.SyllableLanguage);
                if (!split.HasLetters)
                {
                    continue;
                }

                InkMetrics ink = Measure(split);
                if (!ink.HasInk)
                {
                    continue;
                }

                double size = (word.Bounds.Height - padding2) / ink.InkHeight;
                if (size > 0 && double.IsFinite(size))
                {
                    lineWords.Add(new MeasuredWord(split, word.Bounds, ink, size));
                }
            }
        }

        /// <summary>Size estimate per word = (box height − 2 × padding) / ink height. The line size is their
        /// median, clamped to MinFontPx..MaxFontPx.</summary>
        private double FitSize()
        {
            estimates.Clear();
            foreach (MeasuredWord word in lineWords)
            {
                estimates.Add(word.SizeEstimate);
            }

            return Math.Clamp(Median(estimates), options.MinFontPx, options.MaxFontPx);
        }

        /// <summary>Baseline estimate per word = box bottom − padding − ink bottom × size. The line baseline is
        /// their median. Box bottoms are exclusive, so the bottom is the lower pixel edge of the box.</summary>
        private double FitBaseline(double size)
        {
            estimates.Clear();
            foreach (MeasuredWord word in lineWords)
            {
                estimates.Add(word.Box.Bottom - options.BoxPaddingPx - (word.Ink.InkBottom * size));
            }

            return Median(estimates);
        }

        /// <summary>Samples the colours and adds the word when they are reliable. The scale fits the ink width
        /// to the box width; the origin puts the left ink edge on the left box edge.</summary>
        private void AddWord(MeasuredWord word, double size, double baseline)
        {
            WordColors colors = ColorSampler.Sample(pixels, word.Box);
            if (!colors.IsReliable)
            {
                return;
            }

            double padding = options.BoxPaddingPx;
            double scaleX = Math.Clamp(
                (word.Box.Width - (2 * padding)) / (word.Ink.InkWidth * size), options.MinScaleX, options.MaxScaleX);
            double originX = word.Box.X + padding - (word.Ink.InkLeft * size * scaleX);
            int coverPadding = CoverPadding(size, options.CoverPaddingRatio);
            PixelRect cover = word.Box.Inflate(coverPadding, coverPadding).Intersect(pixels.Bounds);
            Words.Add(new OverlayWord(
                word.Split, word.Box, cover, colors.Background, colors.Foreground, size, originX, baseline, scaleX));
        }

        private InkMetrics Measure(WordSplit split)
        {
            if (!metrics.TryGetValue(split, out InkMetrics ink))
            {
                ink = measurer.Measure(split, options.FontFamily);
                metrics.Add(split, ink);
            }

            return ink;
        }
    }
}

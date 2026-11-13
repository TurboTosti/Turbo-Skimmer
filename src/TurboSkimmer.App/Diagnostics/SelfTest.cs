using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Diagnostics;

/// <summary>
/// The self-test (R16, R22, R23): synthetic pages go through the full overlay pipeline in memory. It shows no
/// window, captures no screen and writes no file. <c>TurboSkimmer.exe --self-test</c> runs it.
/// </summary>
/// <remarks>
/// <para>For each page (light and dark, 100% sizes 14-20 px and 150% sizes 21-30 px): OCR, then
/// <see cref="OverlayLayout"/> with <see cref="WpfTextMeasurer"/>, then <see cref="OverlayRenderer"/>. The overlay
/// is blended over the page as a layered window would show it, and OCR reads the result again. Each redrawn word
/// must be read again with the same text at the same place (R22).</para>
/// <para>The offset of a word is the largest distance between an edge of the box that OCR reads on the overlay
/// and the same edge of the original OCR box, in whole pixels.</para>
/// <para>Run it on an STA thread: WPF text and rendering run only there. OCR runs on thread-pool threads.</para>
/// </remarks>
internal static class SelfTest
{
    /// <summary>At least this part of the redrawn words must be read again with the same text and place (R22).</summary>
    public const double MinMatchedShare = 0.90;

    /// <summary>The median offset must be at most this many pixels (R22).</summary>
    public const double MaxMedianOffsetPx = 1.5;

    /// <summary>The 95th percentile of the offsets must be at most this many pixels (R22).</summary>
    public const double MaxP95OffsetPx = 3;

    /// <summary>At least this part of the OCR words with letters must be redrawn, so the alignment check does not
    /// pass on an almost empty overlay.</summary>
    public const double MinRedrawnShare = 0.95;

    /// <summary>The cover colour may differ from the page background by at most this much per channel (R23).</summary>
    public const int MaxCoverError = 6;

    /// <summary>Cover pixels must have at least this alpha. Anti-aliased text on an opaque cover gets alpha 253 or
    /// 254 in <see cref="RenderTargetBitmap"/> (measured); 1% of the original then shows through, which nobody
    /// can see.</summary>
    public const int MinCoverAlpha = 250;

    /// <summary>The sampled text colour may differ from the real one by at most this much per channel (R23).</summary>
    public const int MaxTextColorError = 40;

    /// <summary>At least this part of the words of each theme and scale must have a text colour within
    /// <see cref="MaxTextColorError"/> (docs/PLAN.md, note for T6).</summary>
    public const double MinTextColorShare = 0.95;

    /// <summary>OCR, layout and render of a dense 2560x1440 page must take less than this (R16).</summary>
    public const double MaxPipelineMs = 2000;

    /// <summary>Above this time the self-test gives a warning: with capture and display, the hotkey can then take
    /// more than 1 second (R16).</summary>
    public const double WarnPipelineMs = 1000;

    private const int PageWidth = 1280;
    private const int PageHeight = 720;

    /// <summary>The smallest box overlap (intersection over union) for two boxes of the same word.</summary>
    private const double MinMatchOverlap = 0.3;

    private static readonly PageCase[] Pages =
    [
        new(SyntheticTheme.Light, 100, 14, 101), new(SyntheticTheme.Light, 100, 17, 102), new(SyntheticTheme.Light, 100, 20, 103),
        new(SyntheticTheme.Light, 150, 21, 104), new(SyntheticTheme.Light, 150, 25, 105), new(SyntheticTheme.Light, 150, 30, 106),
        new(SyntheticTheme.Dark, 100, 14, 201), new(SyntheticTheme.Dark, 100, 17, 202), new(SyntheticTheme.Dark, 100, 20, 203),
        new(SyntheticTheme.Dark, 150, 21, 204), new(SyntheticTheme.Dark, 150, 25, 205), new(SyntheticTheme.Dark, 150, 30, 206),
    ];

    /// <summary>The style of the default settings: the self-test checks what a new user gets.</summary>
    private static readonly OverlayStyle Style = OverlayStyle.Default;

    /// <summary>Runs every page and the speed test with the layout of the default settings, and returns the
    /// report. It never throws for a failed check: a missing OCR language gives
    /// <see cref="SelfTestOutcome.NoOcrLanguage"/>, and any other error gives <see cref="SelfTestOutcome.Fail"/>
    /// with the reason.</summary>
    /// <exception cref="InvalidOperationException">The current thread is not an STA thread.</exception>
    public static SelfTestReport Run() => Run(LayoutOptions.FromSettings(new AppSettings()));

    /// <summary>Runs the self-test with other layout options, for example to calibrate
    /// <see cref="LayoutOptions.BoxPaddingPx"/>.</summary>
    /// <exception cref="InvalidOperationException">The current thread is not an STA thread.</exception>
    internal static SelfTestReport Run(LayoutOptions layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            throw new InvalidOperationException("SelfTest.Run needs an STA thread: WPF text and rendering run only there.");
        }

        var measurements = new List<string>();
        try
        {
            var ocr = new OcrService();
            measurements.Add($"OCR languages: {string.Join(", ", ocr.GetLanguages().Select(language => language.Tag))}");
            RunOnPool(async () =>
            {
                await ocr.WarmUpAsync(OcrService.AutoLanguage).ConfigureAwait(false);
                return true;
            });
            var measurer = new WpfTextMeasurer();
            measurements.Add(Text($"Layout: box padding {layout.BoxPaddingPx:0.###} px, cover padding {layout.CoverPaddingRatio:0.###} of the font size, bold ratio {layout.BoldRatio:0.##}"));
            List<PageResult> pages = [.. Pages.Select(page => RunPage(page, layout, ocr, measurer))];
            SpeedResult speed = RunSpeed(layout, ocr);
            return Evaluate(pages, speed, measurements);
        }
        catch (OcrUnavailableException error)
        {
            return SelfTestReport.Stopped(SelfTestOutcome.NoOcrLanguage, measurements, error.Message);
        }
        catch (Exception error)
        {
            // The self-test reads only synthetic pages, so the message holds no screen text (R17).
            return SelfTestReport.Stopped(SelfTestOutcome.Fail, measurements,
                $"The self-test stopped with {error.GetType().Name}: {error.Message}");
        }
    }

    /// <summary>Runs one page through the pipeline and measures the result against the page.</summary>
    private static PageResult RunPage(PageCase page, LayoutOptions layout, OcrService ocr, WpfTextMeasurer measurer)
    {
        SyntheticPageResult source = SyntheticPage.Render(new SyntheticPageOptions(PageWidth, PageHeight)
        {
            Theme = page.Theme,
            FontSizePx = page.FontSizePx,
            Seed = page.Seed,
        });
        var watch = Stopwatch.StartNew();
        OcrPage first = Recognize(ocr, source.Pixels);
        double ocrMs = Lap(watch);
        OverlayScene scene = OverlayLayout.Build(first, source.Pixels, layout, measurer);
        double layoutMs = Lap(watch);
        BitmapSource overlay = OverlayRenderer.Render(scene, Style);
        double renderMs = Lap(watch);

        int stride = overlay.PixelWidth * PixelBuffer.BytesPerPixel;
        byte[] overlayPixels = new byte[stride * overlay.PixelHeight];
        overlay.CopyPixels(overlayPixels, stride, 0);
        PixelBuffer blended = Copy(source.Pixels);
        Bgra.BlendPremultipliedOver(blended, overlayPixels, stride);
        OcrPage second = Recognize(ocr, blended);

        var result = new PageResult(page, source.Words.Count, first.WordCount, CountLetterWords(first, layout.BoldRatio), scene.Words.Count,
            ocrMs, layoutMs, renderMs);
        Measure(result, scene, source, second, new OverlayPixels(overlayPixels, stride), measurer);
        return result;
    }

    /// <summary>Compares each redrawn word with the words OCR reads on the overlay, with the overlay pixels, and
    /// with the real words of the page.</summary>
    private static void Measure(
        PageResult result, OverlayScene scene, SyntheticPageResult source, OcrPage second, OverlayPixels overlay, WpfTextMeasurer measurer)
    {
        (Rgb background, Rgb text) = SyntheticPage.ThemeColors(result.Page.Theme);
        Dictionary<string, List<PixelRect>> reread = IndexByText(second.Lines.SelectMany(line => line.Words), word => word.Text, word => word.Bounds);
        Dictionary<string, List<SyntheticWord>> truth = IndexByText(source.Words, word => word.Text, word => word);
        foreach (OverlayWord word in scene.Words)
        {
            string wordText = string.Concat(word.Split.Lead, word.Split.Bold, word.Split.Rest);
            if (TryBestOverlap(reread, wordText, word.Box, box => box, out PixelRect found))
            {
                result.Offsets.Add(EdgeDistance(found, word.Box));
            }

            (int coverError, int coverAlpha) = overlay.CoverError(word.Cover, background);
            result.CoverErrors.Add(coverError);
            result.LowestCoverAlpha = Math.Min(result.LowestCoverAlpha, coverAlpha);
            result.TextErrors.Add(MaxChannelDifference(word.Foreground, text));
            result.DrawnTextErrors.Add(MaxChannelDifference(overlay.StrongestInk(word.Box, word.Background), text));
            if (TryBestOverlap(truth, wordText, word.Box, candidate => candidate.InkBox, out SyntheticWord? real))
            {
                result.Fit.Add(word, real, measurer.Measure(word.Split, Style.FontFamily), result.Page.FontSizePx);
            }
        }
    }

    /// <summary>OCR, layout and render of a dense 2560x1440 light page (the T4 speed page), after the pages
    /// above warmed up the OCR engine and the code.</summary>
    private static SpeedResult RunSpeed(LayoutOptions layout, OcrService ocr)
    {
        SyntheticPageResult page = SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 });

        // Empty caches: the first hotkey press after the app starts measures and formats every word too.
        var measurer = new WpfTextMeasurer();
        WordGlyphs.ClearCache();
        var watch = Stopwatch.StartNew();
        OcrPage result = Recognize(ocr, page.Pixels);
        double ocrMs = Lap(watch);
        OverlayScene scene = OverlayLayout.Build(result, page.Pixels, layout, measurer);
        double layoutMs = Lap(watch);
        _ = OverlayRenderer.Render(scene, Style);
        double renderMs = Lap(watch);
        return new SpeedResult(page.Words.Count, result.WordCount, scene.Words.Count, ocrMs, layoutMs, renderMs);
    }

    private static SelfTestReport Evaluate(List<PageResult> pages, SpeedResult speed, List<string> measurements)
    {
        var checks = new List<SelfTestCheck>();
        var warnings = new List<string>();
        measurements.Add("Offset = the largest distance between an edge of the box that OCR reads on the overlay and the same edge of the original OCR box.");
        foreach (PageResult page in pages)
        {
            measurements.AddRange(page.Describe());
            checks.Add(page.AlignmentCheck());
            checks.Add(page.CoverCheck());
        }

        foreach (IGrouping<(SyntheticTheme Theme, int Scale), PageResult> group in pages.GroupBy(page => (page.Page.Theme, page.Page.Scale)))
        {
            checks.Add(TextColorCheck(group.Key.Theme, group.Key.Scale, [.. group.SelectMany(page => page.TextErrors)],
                [.. group.SelectMany(page => page.DrawnTextErrors)]));
        }

        foreach (IGrouping<int, PageResult> group in pages.GroupBy(page => page.Page.Scale))
        {
            measurements.AddRange(FitErrors.Describe(group.Key, group.Select(page => page.Fit)));
        }

        measurements.Add(speed.Describe());
        checks.Add(speed.Check());
        if (speed.TotalMs > WarnPipelineMs)
        {
            warnings.Add(Text($"OCR, layout and render of the 2560x1440 page took {speed.TotalMs:F0} ms, more than {WarnPipelineMs:F0} ms. With the screen capture, the hotkey can then take more than 1 second."));
        }

        SelfTestOutcome outcome = checks.TrueForAll(check => check.Passed) ? SelfTestOutcome.Pass : SelfTestOutcome.Fail;
        return new SelfTestReport(outcome, measurements, checks, warnings);
    }

    /// <summary>The text colour check (R23): the colour that <see cref="ColorSampler"/> found, and the strongest
    /// text pixel that the overlay really drew, against the real text colour of the page.</summary>
    private static SelfTestCheck TextColorCheck(SyntheticTheme theme, int scale, List<double> sampled, List<double> drawn)
    {
        double sampledWithin = Share(sampled, error => error <= MaxTextColorError);
        double drawnWithin = Share(drawn, error => error <= MaxTextColorError);
        Stats sampledStats = Stats.Of(sampled);
        Stats drawnStats = Stats.Of(drawn);
        bool passed = sampled.Count > 0 && sampledWithin >= MinTextColorShare && drawnWithin >= MinTextColorShare;
        return new SelfTestCheck(Text($"Text colour {Name(theme)} {scale}%"), passed,
            Text($"sampled colour of {sampledWithin:P1} of {sampled.Count} words within {MaxTextColorError} per channel (limit {MinTextColorShare:P0}), error median {sampledStats.Median:F0}, 95th percentile {sampledStats.P95:F0}, max {sampledStats.Max:F0}; strongest drawn text pixel within {MaxTextColorError} for {drawnWithin:P1}, error median {drawnStats.Median:F0}, max {drawnStats.Max:F0}"));
    }

    /// <summary>Runs OCR on a thread-pool thread. The STA thread only waits, so no WinRT callback needs it.</summary>
    private static OcrPage Recognize(OcrService ocr, PixelBuffer pixels) =>
        RunOnPool(() => ocr.RecognizeAsync(pixels, OcrService.AutoLanguage));

    private static T RunOnPool<T>(Func<Task<T>> work) => Task.Run(work).GetAwaiter().GetResult();

    private static double Lap(Stopwatch watch)
    {
        double ms = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        return ms;
    }

    private static PixelBuffer Copy(PixelBuffer pixels) =>
        new(pixels.Width, pixels.Height, pixels.Stride, (byte[])pixels.Data.Clone());

    private static int CountLetterWords(OcrPage page, double boldRatio) =>
        page.Lines.Sum(line => line.Words.Count(word => BoldSplitter.Split(word.Text, boldRatio).HasLetters));

    private static Dictionary<string, List<T>> IndexByText<TSource, T>(IEnumerable<TSource> items, Func<TSource, string> text, Func<TSource, T> value)
    {
        var index = new Dictionary<string, List<T>>(StringComparer.Ordinal);
        foreach (TSource item in items)
        {
            string key = text(item);
            if (!index.TryGetValue(key, out List<T>? list))
            {
                list = [];
                index.Add(key, list);
            }

            list.Add(value(item));
        }

        return index;
    }

    /// <summary>Finds the item with the same text whose box overlaps <paramref name="box"/> most, if the overlap
    /// is at least <see cref="MinMatchOverlap"/>.</summary>
    private static bool TryBestOverlap<T>(
        Dictionary<string, List<T>> index, string text, PixelRect box, Func<T, PixelRect> bounds, [MaybeNullWhen(false)] out T best)
    {
        best = default;
        if (!index.TryGetValue(text, out List<T>? candidates))
        {
            return false;
        }

        bool found = false;
        double bestOverlap = MinMatchOverlap;
        foreach (T candidate in candidates)
        {
            double overlap = IntersectionOverUnion(bounds(candidate), box);
            if (overlap >= bestOverlap)
            {
                best = candidate;
                bestOverlap = overlap;
                found = true;
            }
        }

        return found;
    }

    private static double IntersectionOverUnion(PixelRect a, PixelRect b)
    {
        long intersection = a.Intersect(b).Area;
        long union = a.Area + b.Area - intersection;
        return union > 0 ? (double)intersection / union : 0;
    }

    private static int EdgeDistance(PixelRect a, PixelRect b) =>
        Math.Max(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)), Math.Max(Math.Abs(a.Right - b.Right), Math.Abs(a.Bottom - b.Bottom)));

    private static int MaxChannelDifference(Rgb a, Rgb b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private static double Share(List<double> values, Func<double, bool> predicate) =>
        values.Count == 0 ? 0 : (double)values.Count(predicate) / values.Count;

    private static string Name(SyntheticTheme theme) => theme == SyntheticTheme.Dark ? "dark" : "light";

    /// <summary>Formats numbers with a dot as the decimal separator on every PC.</summary>
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>One self-test page.</summary>
    /// <param name="Theme">Light or dark.</param>
    /// <param name="Scale">The Windows scale the font size stands for: 100 or 150 (%).</param>
    /// <param name="FontSizePx">The font size in pixels.</param>
    /// <param name="Seed">The word choice. Fixed, so each run reads the same words.</param>
    private sealed record PageCase(SyntheticTheme Theme, int Scale, double FontSizePx, int Seed)
    {
        public override string ToString() => Text($"{Name(Theme)} {Scale}% {FontSizePx:0.#} px");
    }

    /// <summary>The overlay pixels of one page, premultiplied BGRA.</summary>
    private readonly record struct OverlayPixels(byte[] Data, int Stride)
    {
        /// <summary>The largest per-channel difference between the fill colour of a cover and the page
        /// background, and the smallest alpha in the cover.</summary>
        /// <remarks>The fill is the most common pixel value in the cover. All fill pixels have exactly one value,
        /// and anti-aliased text pixels have many values, so this works also when text covers most of a small
        /// cover (a median does not). A fill that is not opaque gives the error 255.</remarks>
        /// <summary>The colour of the pixel in <paramref name="box"/> that differs most from
        /// <paramref name="background"/>: the inside of a glyph stroke, in the colour that the overlay drew.</summary>
        public Rgb StrongestInk(PixelRect box, Rgb background)
        {
            Rgb strongest = background;
            int best = -1;
            for (int y = box.Y; y < box.Bottom; y++)
            {
                for (int x = box.X; x < box.Right; x++)
                {
                    int i = (y * Stride) + (x * PixelBuffer.BytesPerPixel);
                    var color = new Rgb(Data[i + 2], Data[i + 1], Data[i]);
                    int distance = MaxChannelDifference(color, background);
                    if (distance > best)
                    {
                        best = distance;
                        strongest = color;
                    }
                }
            }

            return strongest;
        }

        public (int Error, int MinAlpha) CoverError(PixelRect cover, Rgb background)
        {
            if (cover.IsEmpty)
            {
                return (0, 255);
            }

            var counts = new Dictionary<uint, int>();
            int minAlpha = 255;
            for (int y = cover.Y; y < cover.Bottom; y++)
            {
                ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(Data.AsSpan(y * Stride, Stride)).Slice(cover.X, cover.Width);
                foreach (uint pixel in row)
                {
                    counts[pixel] = counts.GetValueOrDefault(pixel) + 1;
                    minAlpha = Math.Min(minAlpha, (int)(pixel >> 24));
                }
            }

            // Little-endian BGRA: blue is the low byte, alpha the high byte.
            uint fill = counts.MaxBy(entry => entry.Value).Key;
            if (fill >> 24 != 255)
            {
                return (255, minAlpha);
            }

            var color = new Rgb((byte)(fill >> 16), (byte)(fill >> 8), (byte)fill);
            return (MaxChannelDifference(color, background), minAlpha);
        }
    }

    /// <summary>The measured values of one page.</summary>
    private sealed class PageResult(
        PageCase page, int pageWords, int ocrWords, int letterWords, int redrawn, double ocrMs, double layoutMs, double renderMs)
    {
        public PageCase Page { get; } = page;

        /// <summary>The offsets of the redrawn words that OCR read again with the same text.</summary>
        public List<double> Offsets { get; } = [];

        public List<double> CoverErrors { get; } = [];

        public int LowestCoverAlpha { get; set; } = 255;

        /// <summary>Per word: the sampled text colour minus the real text colour, largest channel.</summary>
        public List<double> TextErrors { get; } = [];

        /// <summary>Per word: the strongest drawn text pixel minus the real text colour, largest channel.</summary>
        public List<double> DrawnTextErrors { get; } = [];

        public FitErrors Fit { get; } = new();

        private double RedrawnShare => letterWords == 0 ? 0 : (double)redrawn / letterWords;

        private double MatchedShare => redrawn == 0 ? 0 : (double)Offsets.Count / redrawn;

        public IEnumerable<string> Describe()
        {
            Stats offsets = Stats.Of(Offsets);
            yield return Text($"{Page}: {pageWords} words on the page, OCR read {ocrWords} ({letterWords} with letters), {redrawn} redrawn; OCR {ocrMs:F0} ms, layout {layoutMs:F0} ms, render {renderMs:F0} ms");
            yield return Text($"{Page}: OCR read {Offsets.Count} of {redrawn} redrawn words again ({MatchedShare:P1}); offset median {offsets.Median:0.#} px, 95th percentile {offsets.P95:0.#} px, max {offsets.Max:0.#} px");
        }

        public SelfTestCheck AlignmentCheck()
        {
            Stats offsets = Stats.Of(Offsets);
            bool passed = RedrawnShare >= MinRedrawnShare && MatchedShare >= MinMatchedShare &&
                offsets.Median <= MaxMedianOffsetPx && offsets.P95 <= MaxP95OffsetPx;
            return new SelfTestCheck(Text($"Alignment {Page}"), passed,
                Text($"{MatchedShare:P1} of the redrawn words read again (limit {MinMatchedShare:P0}), offset median {offsets.Median:0.#} px (limit {MaxMedianOffsetPx:0.#}), 95th percentile {offsets.P95:0.#} px (limit {MaxP95OffsetPx:0.#}); {RedrawnShare:P1} of the words redrawn (limit {MinRedrawnShare:P0})"));
        }

        public SelfTestCheck CoverCheck()
        {
            Stats errors = Stats.Of(CoverErrors);
            bool passed = CoverErrors.Count > 0 && errors.Max <= MaxCoverError && LowestCoverAlpha >= SelfTest.MinCoverAlpha;
            return new SelfTestCheck(Text($"Cover colour {Page}"), passed,
                Text($"largest difference from the page background {errors.Max:F0} per channel (limit {MaxCoverError}), smallest cover alpha {LowestCoverAlpha} (limit {SelfTest.MinCoverAlpha})"));
        }
    }

    /// <summary>The fit of the redrawn words against the real words (docs/PLAN.md, notes for T6): the font size,
    /// the baseline, the redrawn ink edges, and the space between the OCR box and the real ink.</summary>
    /// <remarks>The ink edges are the glyph outlines as drawn: on the snapped baseline
    /// (<see cref="OverlayRenderer.SnapBaseline"/>). Rasterised glyphs can differ from the outlines by a fraction
    /// of a pixel; the alignment check measures what OCR really reads.</remarks>
    private sealed class FitErrors
    {
        private readonly List<double> _size = [];
        private readonly List<double> _baseline = [];
        private readonly List<double> _drawnBaseline = [];
        private readonly List<double>[] _ink = [[], [], [], []];
        private readonly List<double>[] _boxPadding = [[], [], [], []];

        /// <summary>Adds one word. Positive ink errors: the redrawn edge is right of or below the real edge.
        /// Positive box padding: the OCR box is larger than the real ink on that side.</summary>
        public void Add(OverlayWord word, SyntheticWord real, InkMetrics ink, double realSize)
        {
            double size = word.FontSizePx;
            double width = size * word.ScaleX;
            double baseline = OverlayRenderer.SnapBaseline(word.BaselineY);
            _size.Add(size - realSize);
            _baseline.Add(word.BaselineY - real.BaselineY);
            _drawnBaseline.Add(baseline - real.BaselineY);
            _ink[0].Add(word.OriginX + (ink.InkLeft * width) - real.InkBounds.Left);
            _ink[1].Add(baseline + (ink.InkTop * size) - real.InkBounds.Top);
            _ink[2].Add(word.OriginX + (ink.InkRight * width) - real.InkBounds.Right);
            _ink[3].Add(baseline + (ink.InkBottom * size) - real.InkBounds.Bottom);
            _boxPadding[0].Add(real.InkBounds.Left - word.Box.X);
            _boxPadding[1].Add(real.InkBounds.Top - word.Box.Y);
            _boxPadding[2].Add(word.Box.Right - real.InkBounds.Right);
            _boxPadding[3].Add(word.Box.Bottom - real.InkBounds.Bottom);
        }

        public static IEnumerable<string> Describe(int scale, IEnumerable<FitErrors> pages)
        {
            FitErrors[] all = [.. pages];
            List<double> size = [.. all.SelectMany(fit => fit._size)];
            List<double> baseline = [.. all.SelectMany(fit => fit._baseline)];
            List<double> drawn = [.. all.SelectMany(fit => fit._drawnBaseline)];
            yield return Text($"Fit {scale}% ({size.Count} words): font size error mean {Mean(size):+0.00;-0.00} px, 95% within {Stats.OfAbsolute(size).P95:0.00} px; fitted baseline error mean {Mean(baseline):+0.00;-0.00} px, 95% within {Stats.OfAbsolute(baseline).P95:0.00} px; drawn (snapped) baseline exact for {Share(drawn, error => error == 0):P1}");
            yield return Text($"Fit {scale}%: redrawn ink edge minus real ink edge {Sides(all, fit => fit._ink)}");
            yield return Text($"Fit {scale}%: OCR box padding around the real ink {Sides(all, fit => fit._boxPadding)}");
        }

        private static string Sides(FitErrors[] all, Func<FitErrors, List<double>[]> lists)
        {
            string[] names = ["left", "top", "right", "bottom"];
            return string.Join(", ", names.Select((name, side) =>
            {
                List<double> values = [.. all.SelectMany(fit => lists(fit)[side])];
                return Text($"{name} mean {Mean(values):+0.00;-0.00} (95% within {Stats.OfAbsolute(values).P95:0.00})");
            }));
        }

        private static double Mean(List<double> values) => values.Count == 0 ? 0 : values.Average();
    }

    /// <summary>The times of the speed page.</summary>
    private sealed record SpeedResult(int PageWords, int OcrWords, int Redrawn, double OcrMs, double LayoutMs, double RenderMs)
    {
        public double TotalMs => OcrMs + LayoutMs + RenderMs;

        public string Describe() => Text(
            $"Speed, 2560x1440 light page at 16 px ({PageWords} words, OCR read {OcrWords}, {Redrawn} redrawn): OCR {OcrMs:F0} ms, layout {LayoutMs:F0} ms, render {RenderMs:F0} ms, total {TotalMs:F0} ms");

        public SelfTestCheck Check() => new("Speed 2560x1440", TotalMs < MaxPipelineMs,
            Text($"OCR + layout + render {TotalMs:F0} ms (limit {MaxPipelineMs:F0} ms, warning above {WarnPipelineMs:F0} ms)"));
    }

    /// <summary>Median, 95th percentile (nearest rank) and maximum.</summary>
    private readonly record struct Stats(double Median, double P95, double Max)
    {
        public static Stats Of(IEnumerable<double> values)
        {
            double[] sorted = [.. values.Order()];
            if (sorted.Length == 0)
            {
                return new Stats(double.NaN, double.NaN, double.NaN);
            }

            int middle = sorted.Length / 2;
            double median = sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
            int rank = (int)Math.Ceiling(0.95 * sorted.Length) - 1;
            return new Stats(median, sorted[Math.Clamp(rank, 0, sorted.Length - 1)], sorted[^1]);
        }

        public static Stats OfAbsolute(IEnumerable<double> values) => Of(values.Select(Math.Abs));
    }
}

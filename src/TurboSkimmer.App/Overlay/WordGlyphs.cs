using System.Windows;
using System.Windows.Media;
using TurboSkimmer.Bolding;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Overlay;

/// <summary>
/// One redrawn word as WPF glyph runs at <see cref="ReferenceSizePx"/>, with the pen origin at (0, 0) on the
/// baseline, and its ink metrics. <see cref="WpfTextMeasurer"/> and <see cref="OverlayRenderer"/> both use it, so
/// the measured ink and the drawn ink come from the same glyphs (D5).
/// </summary>
/// <remarks>
/// <para>Why: WPF formats a line of text in about 40 µs, and a dense 1440p page has about 3600 words, but only a
/// few hundred distinct ones. So each distinct word is formatted one time. <see cref="Draw"/> makes new glyph runs
/// at the drawn em size from the cached ones: the glyph indices stay, and the advances and offsets are scaled.
/// <see cref="TextFormattingMode.Ideal"/> scales advances linearly, so this gives the glyph runs that WPF
/// formats at that size. Measured on 1280x720 pages: the same pixels as <c>DrawText</c> (mean difference
/// 0.05 of 255) in about 1/5 of the time.</para>
/// <para>Do not draw the 100 px glyph runs with a scale transform instead: WPF then rasterises the glyphs in
/// another way, and OCR reads the top edge up to 0.8 px higher.</para>
/// <para>Thread rules: glyph runs are WPF objects. The cache is per thread, and <see cref="Get"/> and
/// <see cref="Draw"/> need an STA thread.</para>
/// </remarks>
internal sealed class WordGlyphs
{
    /// <summary>The font size of the cached glyph runs. A large size gives precise ink metrics.</summary>
    public const double ReferenceSizePx = 100;

    /// <summary>The largest number of cached words per thread. When the cache is full, it starts again empty,
    /// so live mode cannot fill the memory.</summary>
    public const int MaxCacheEntries = 20_000;

    /// <summary>The em size grid of the drawn glyphs, in pixels (see <see cref="Draw"/>).</summary>
    public const double SizeStepPx = 0.25;

    /// <summary>The stretch grid of the drawn glyphs (see <see cref="Draw"/>).</summary>
    public const double StretchStep = 0.02;

    [ThreadStatic]
    private static Dictionary<(string FontFamily, WordSplit Split, bool SeparateRest), WordGlyphs>? t_cache;

    /// <summary>The glyph runs at <see cref="ReferenceSizePx"/>, or null when the text is not plain glyph runs.</summary>
    private readonly (GlyphRun Run, bool IsRest)[]? _runs;
    private readonly int _glyphCount;
    private readonly WordSplit _split;
    private readonly string _fontFamily;

    private WordGlyphs(WordSplit split, string fontFamily, (GlyphRun Run, bool IsRest)[]? runs, InkMetrics metrics)
    {
        _split = split;
        _fontFamily = fontFamily;
        _runs = runs;
        _glyphCount = runs?.Sum(run => run.Run.GlyphIndices.Count) ?? 0;
        Metrics = metrics;
    }

    /// <summary>The ink metrics for a font size of 1 px: the bounds of the glyph outlines, and the advance.</summary>
    public InkMetrics Metrics { get; }

    /// <summary>The number of cached words on the calling thread.</summary>
    public static int CacheCount => t_cache?.Count ?? 0;

    /// <summary>Empties the cache of the calling thread. The self-test uses it to time a first capture after
    /// the start of the app.</summary>
    public static void ClearCache() => t_cache?.Clear();

    /// <summary>The glyphs of the word, from the cache of this thread or newly formatted.</summary>
    /// <param name="split">The word split: Lead and Rest in normal weight, Bold in bold weight.</param>
    /// <param name="fontFamily">The font family name. WPF uses a fallback font when the family is missing.</param>
    /// <param name="separateRest">Keep Rest runs separate so they can use a different brush.</param>
    public static WordGlyphs Get(WordSplit split, string fontFamily, bool separateRest = false)
    {
        t_cache ??= [];
        var key = (fontFamily, split, separateRest);
        if (!t_cache.TryGetValue(key, out WordGlyphs? glyphs))
        {
            glyphs = Create(split, fontFamily, separateRest);
            if (t_cache.Count >= MaxCacheEntries)
            {
                t_cache.Clear();
            }

            t_cache.Add(key, glyphs);
        }

        return glyphs;
    }

    /// <summary>Draws the word with the ink box that the layout fitted: the ink of the word at
    /// <paramref name="sizePx"/>, with its pen origin at (<paramref name="originX"/>, <paramref name="baselineY"/>),
    /// stretched by <paramref name="scaleX"/> around the origin.</summary>
    /// <remarks>
    /// <para>WPF rasterises the glyphs again for each new combination of em size and stretch, and a fit gives
    /// each line its own size and each word its own stretch. Measured on a dense 1440p page with a new fit per
    /// capture: 450-800 ms per render with exact values, 75-140 ms with these steps. So the glyphs use an em size
    /// on a <see cref="SizeStepPx"/> grid and a stretch on a <see cref="StretchStep"/> grid. The rest of the
    /// stretch (at most half a step of the ink width) goes into the gaps between the glyphs, so the left and the
    /// right ink edges stay exact. The em size step moves the top ink edge by at most 0.1 px.</para>
    /// </remarks>
    /// <param name="baselineY">The baseline. Give a whole pixel, as WPF text does: a baseline between two pixels
    /// blurs the glyphs and moves their ink.</param>
    public void Draw(DrawingContext context, Brush brush, double sizePx, double scaleX, double originX, double baselineY,
        Brush? restBrush = null)
    {
        if (_runs is null || !(Metrics.InkWidth > 0))
        {
            DrawAsText(context, brush, sizePx, scaleX, originX, baselineY, restBrush);
            return;
        }

        // The ink box that the layout wants.
        double inkLeft = originX + (Metrics.InkLeft * sizePx * scaleX);
        double inkWidth = Metrics.InkWidth * sizePx * scaleX;

        double emSize = Math.Max(SizeStepPx, Math.Round(sizePx / SizeStepPx) * SizeStepPx);
        double naturalWidth = Metrics.InkWidth * emSize;
        double stretch = Math.Max(StretchStep, Math.Round(inkWidth / naturalWidth / StretchStep) * StretchStep);
        double gap = _glyphCount > 1 ? ((inkWidth / stretch) - naturalWidth) / (_glyphCount - 1) : 0;
        if (stretch != 1)
        {
            var transform = new ScaleTransform(stretch, 1, inkLeft, baselineY);
            transform.Freeze();
            context.PushTransform(transform);
        }

        double scale = emSize / ReferenceSizePx;
        double penX = inkLeft - (Metrics.InkLeft * emSize);
        int glyphsLeft = _glyphCount;
        foreach ((GlyphRun run, bool isRest) in _runs)
        {
            context.DrawGlyphRun(isRest ? restBrush ?? brush : brush,
                Resize(run, scale, penX, baselineY, gap, ref glyphsLeft, out double added));
            penX += added;
        }

        if (stretch != 1)
        {
            context.Pop();
        }
    }

    /// <summary>The exact way for text that is not plain glyph runs: format it at the final size.</summary>
    private void DrawAsText(DrawingContext context, Brush brush, double sizePx, double scaleX, double originX, double baselineY,
        Brush? restBrush)
    {
        var transform = new ScaleTransform(scaleX, 1, originX, baselineY);
        transform.Freeze();
        context.PushTransform(transform);
        FormattedText text = OverlayText.Format(_split, _fontFamily, sizePx, brush, restBrush);
        context.DrawText(text, new Point(originX, baselineY - text.Baseline));
        context.Pop();
    }

    /// <summary>The run at <paramref name="scale"/> times its size, moved by (x, y), with <paramref name="gap"/>
    /// added after each glyph except the last glyph of the word.</summary>
    /// <param name="glyphsLeft">The glyphs of the word from this run on. It goes down by the glyphs of this run.</param>
    /// <param name="added">The width that the gaps of this run added.</param>
    private static GlyphRun Resize(GlyphRun run, double scale, double x, double y, double gap, ref int glyphsLeft, out double added)
    {
        IList<double> advances = run.AdvanceWidths;
        double[] scaledAdvances = new double[advances.Count];
        added = 0;
        for (int i = 0; i < scaledAdvances.Length; i++)
        {
            glyphsLeft--;
            double extra = glyphsLeft > 0 ? gap : 0;
            scaledAdvances[i] = (advances[i] * scale) + extra;
            added += extra;
        }

        Point[]? scaledOffsets = null;
        if (run.GlyphOffsets is { } offsets)
        {
            scaledOffsets = new Point[offsets.Count];
            for (int i = 0; i < scaledOffsets.Length; i++)
            {
                scaledOffsets[i] = new Point(offsets[i].X * scale, offsets[i].Y * scale);
            }
        }

        var origin = new Point(x + (run.BaselineOrigin.X * scale), y + (run.BaselineOrigin.Y * scale));
        return new GlyphRun(run.GlyphTypeface, run.BidiLevel, run.IsSideways, run.FontRenderingEmSize * scale,
            run.PixelsPerDip, run.GlyphIndices, origin, scaledAdvances, scaledOffsets, run.Characters,
            run.DeviceFontName, run.ClusterMap, run.CaretStops, run.Language);
    }

    private static WordGlyphs Create(WordSplit split, string fontFamily, bool separateRest)
    {
        FormattedText text = OverlayText.Format(split, fontFamily, ReferenceSizePx, Brushes.Black,
            separateRest ? Brushes.White : null);
        double advance = text.WidthIncludingTrailingWhitespace / ReferenceSizePx;
        var origin = new Point(0, -text.Baseline);
        var drawing = new DrawingGroup();
        using (DrawingContext context = drawing.Open())
        {
            context.DrawText(text, origin);
        }

        var runs = new List<(GlyphRun Run, bool IsRest)>();
        bool plain = CollectRuns(drawing, runs);
        Rect ink = plain ? OutlineBounds(runs) : text.BuildGeometry(origin).Bounds;
        InkMetrics metrics = ink.IsEmpty
            ? new InkMetrics(0, 0, 0, 0, advance)
            : new InkMetrics(ink.Left / ReferenceSizePx, ink.Top / ReferenceSizePx, ink.Right / ReferenceSizePx,
                ink.Bottom / ReferenceSizePx, advance);
        return new WordGlyphs(split, fontFamily, plain ? [.. runs] : null, metrics);
    }

    /// <summary>The bounds of the glyph outlines: the same bounds as <c>FormattedText.BuildGeometry</c>, which
    /// <see cref="Diagnostics.SyntheticPage"/> uses for the real ink. Empty when no glyph has ink.</summary>
    private static Rect OutlineBounds(List<(GlyphRun Run, bool IsRest)> runs)
    {
        Rect bounds = Rect.Empty;
        foreach ((GlyphRun run, _) in runs)
        {
            bounds.Union(run.BuildGeometry().Bounds);
        }

        return bounds;
    }

    /// <summary>Collects the glyph runs of plain text. Returns false when the drawing has anything else (a
    /// transform, a clip, an opacity or another drawing type): then the word is drawn as text. A guideline set
    /// is allowed: WPF adds one to snap the baseline, and <see cref="Draw"/> gets a whole-pixel baseline.</summary>
    private static bool CollectRuns(Drawing drawing, List<(GlyphRun Run, bool IsRest)> runs)
    {
        switch (drawing)
        {
            case GlyphRunDrawing glyphs:
                // The marker identifies Rest after WPF splits runs for scripts and fallback fonts.
                runs.Add((glyphs.GlyphRun, Equals(glyphs.ForegroundBrush, Brushes.White)));
                return true;
            case DrawingGroup group when IsPlain(group):
                foreach (Drawing child in group.Children)
                {
                    if (!CollectRuns(child, runs))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return false;
        }
    }

    private static bool IsPlain(DrawingGroup group) =>
        (group.Transform is null || group.Transform.Value.IsIdentity) && group.ClipGeometry is null &&
        group.Opacity == 1 && group.OpacityMask is null;
}

using System.Globalization;
using TurboSkimmer.Bolding;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Core.Tests.TestSupport;

/// <summary>
/// A text measurer with simple per-letter metrics, for a font size of 1 px. Bold letters are wider than normal
/// letters. All values are multiples of 0.04, so at font sizes that are multiples of 12.5 (or 25 for the side
/// bearing) the ink edges land on whole pixels.
/// </summary>
internal sealed class FakeTextMeasurer : ITextMeasurer
{
    /// <summary>The ink top of capitals, digits and the ascender letters b d f h k l t.</summary>
    public const double AscentTop = -0.72;

    /// <summary>The ink top of the other lowercase letters.</summary>
    public const double XHeightTop = -0.48;

    /// <summary>The ink bottom of the descender letters g j p q y.</summary>
    public const double DescentBottom = 0.24;

    /// <summary>The advance of a normal text element.</summary>
    public const double NormalAdvance = 0.52;

    /// <summary>The advance of a bold text element.</summary>
    public const double BoldAdvance = 0.64;

    /// <summary>The space between the advance box and the ink, on the left and on the right of each glyph.</summary>
    public const double SideBearing = 0.04;

    private const string Ascenders = "bdfhklt";
    private const string Descenders = "gjpqy";

    /// <summary>The number of <see cref="Measure"/> calls.</summary>
    public int Calls { get; private set; }

    /// <summary>The font family of the last call.</summary>
    public string? LastFontFamily { get; private set; }

    /// <summary>Fixed results for whole words (Lead + Bold + Rest), for tests of bad measurer output.</summary>
    public Dictionary<string, InkMetrics> Overrides { get; } = [];

    /// <summary>The metrics of a word as <see cref="OverlayLayout"/> measures it.</summary>
    public static InkMetrics MetricsOf(string word, double ratio = BoldSplitter.DefaultRatio) =>
        new FakeTextMeasurer().Measure(BoldSplitter.Split(word, ratio), "Fake");

    /// <inheritdoc />
    public InkMetrics Measure(WordSplit split, string fontFamily)
    {
        Calls++;
        LastFontFamily = fontFamily;
        if (Overrides.TryGetValue(split.Lead + split.Bold + split.Rest, out InkMetrics fixedMetrics))
        {
            return fixedMetrics;
        }

        var ink = new InkBox();
        double pen = 0;
        pen = AddRun(split.Lead, NormalAdvance, pen, ref ink);
        pen = AddRun(split.Bold, BoldAdvance, pen, ref ink);
        pen = AddRun(split.Rest, NormalAdvance, pen, ref ink);
        return ink.HasInk ? new InkMetrics(ink.Left, ink.Top, ink.Right, ink.Bottom, pen) : new InkMetrics(0, 0, 0, 0, pen);
    }

    /// <summary>The vertical ink of one glyph, or null for a space.</summary>
    public static (double Top, double Bottom)? GlyphInk(char c) => c switch
    {
        ' ' => null,
        '.' => (-0.08, 0),
        ',' => (-0.08, 0.16),
        '-' => (-0.32, -0.24),
        '(' or ')' or '[' or ']' => (AscentTop, DescentBottom),
        '\'' or '"' => (AscentTop, -0.48),
        _ when char.IsUpper(c) || char.IsDigit(c) || Ascenders.Contains(c, StringComparison.Ordinal) => (AscentTop, 0),
        _ when Descenders.Contains(c, StringComparison.Ordinal) => (XHeightTop, DescentBottom),
        _ => (XHeightTop, 0),
    };

    private static double AddRun(string text, double advance, double pen, ref InkBox ink)
    {
        for (int i = 0; i < text.Length; i += StringInfo.GetNextTextElementLength(text, i))
        {
            if (GlyphInk(text[i]) is { } glyph)
            {
                ink.Add(pen + SideBearing, glyph.Top, pen + advance - SideBearing, glyph.Bottom);
            }

            pen += advance;
        }

        return pen;
    }

    private struct InkBox
    {
        public bool HasInk;
        public double Left;
        public double Top;
        public double Right;
        public double Bottom;

        public void Add(double left, double top, double right, double bottom)
        {
            Left = HasInk ? Math.Min(Left, left) : left;
            Top = HasInk ? Math.Min(Top, top) : top;
            Right = HasInk ? Math.Max(Right, right) : right;
            Bottom = HasInk ? Math.Max(Bottom, bottom) : bottom;
            HasInk = true;
        }
    }
}

using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Diagnostics;

/// <summary>The colours of a synthetic page.</summary>
public enum SyntheticTheme
{
    /// <summary>Dark text (#1F1F1F) on near-white (#FAFAFA).</summary>
    Light,

    /// <summary>Light text (#D4D4D4) on dark grey (#1E1E1E).</summary>
    Dark,
}

/// <summary>How to render a synthetic page. All sizes are in pixels.</summary>
/// <param name="Width">The page width in pixels, at least 1.</param>
/// <param name="Height">The page height in pixels, at least 1.</param>
internal sealed record SyntheticPageOptions(int Width, int Height)
{
    /// <summary>The colours.</summary>
    public SyntheticTheme Theme { get; init; } = SyntheticTheme.Light;

    /// <summary>The font family name. WPF uses a fallback font when the family is missing.</summary>
    public string FontFamily { get; init; } = "Segoe UI";

    /// <summary>The font size (em size) in pixels.</summary>
    public double FontSizePx { get; init; } = 16;

    /// <summary>The distance from one baseline to the next, as a multiple of <see cref="FontSizePx"/>.</summary>
    public double LineSpacing { get; init; } = 1.5;

    /// <summary>The empty border on all four sides, in pixels.</summary>
    public int Margin { get; init; } = 20;

    /// <summary>Null: the words come from the word list in a fixed order. A number: a random choice from the
    /// word list with this seed. Both are repeatable.</summary>
    public int? Seed { get; init; }
}

/// <summary>One word on a synthetic page.</summary>
/// <param name="Text">The word.</param>
/// <param name="InkBox">The smallest pixel rectangle that contains the glyph outlines of the word. WPF filters
/// text horizontally when it anti-aliases, so ink can reach 1 px left or right of this box (not above or below).
/// Windows OCR boxes are within 1 px of it.</param>
/// <param name="Line">The line index, 0 for the top line.</param>
/// <param name="InkBounds">The exact bounds of the glyph outlines, in pixels. <paramref name="InkBox"/> is this
/// rectangle rounded out to whole pixels. The self-test measures sub-pixel fit errors against it.</param>
/// <param name="BaselineY">The y of the baseline, in pixels. It is a whole number.</param>
internal sealed record SyntheticWord(string Text, PixelRect InkBox, int Line, Rect InkBounds, double BaselineY);

/// <summary>A rendered synthetic page and the words on it.</summary>
/// <param name="Pixels">The page: BGRA, top-down, alpha 255.</param>
/// <param name="Words">The words, line by line from the top left.</param>
internal sealed record SyntheticPageResult(PixelBuffer Pixels, IReadOnlyList<SyntheticWord> Words);

/// <summary>
/// Renders lines of known words into a <see cref="PixelBuffer"/> with WPF, so OCR, layout and the self-test
/// can be checked without a window and without a screen capture.
/// </summary>
/// <remarks>
/// <para><b>Call <see cref="Render"/> on an STA thread.</b> WPF text and <see cref="RenderTargetBitmap"/>
/// need one; on any other thread <see cref="Render"/> throws <see cref="InvalidOperationException"/>.</para>
/// <para>The page uses 96 DPI, so one WPF unit is one pixel, and <see cref="TextFormattingMode.Ideal"/>, like the
/// overlay renderer. Each baseline is on a whole pixel. Words are separated by one space of the font.</para>
/// </remarks>
internal static class SyntheticPage
{
    /// <summary>Common English words of 2 to 13 letters. OCR reads dictionary words more reliably than random
    /// letters, and real screens show dictionary words. No word is only "I", "l", "O" or a digit.</summary>
    private static readonly string[] WordList =
    [
        "the", "quick", "brown", "fox", "jumps", "over", "lazy", "dog", "reading", "window", "screen", "monitor",
        "letter", "number", "Paper", "garden", "Morning", "evening", "kitchen", "table", "chair", "light", "dark",
        "summer", "winter", "travel", "between", "through", "because", "should", "would", "could", "people",
        "government", "information", "development", "important", "different", "following", "without", "program",
        "problem", "however", "another", "Several", "special", "general", "company", "system", "service", "question",
        "Example", "picture", "country", "student", "family", "result", "change", "market", "history", "station",
        "account", "control", "network", "process", "project", "support", "research", "practice", "simple",
        "message", "weather", "mountain", "river", "Ocean", "forest", "village", "bridge", "castle", "harbour",
        "yellow", "purple", "orange", "silver", "golden", "bright", "gentle", "steady", "careful", "honest",
        "quiet", "clever", "friendly", "Monday", "Tuesday", "Friday", "January", "October", "December", "London",
        "Paris", "Berlin", "Amsterdam", "keyboard", "printer", "document", "settings", "language", "computer",
        "website", "pattern", "texture", "surface", "balance", "journey", "harvest", "festival", "concert", "theatre",
        "library", "museum", "airport", "hospital", "school", "teacher", "doctor", "farmer", "builder", "painter",
        "writer", "singer", "dancer", "player", "runner", "swimmer", "climber", "sailor", "pilot", "driver",
        "is", "to", "of", "and", "in", "on", "at", "by", "we", "be", "as", "or", "an", "it", "so", "up", "no", "go",
        "can", "was", "for", "are", "his", "her", "you", "they", "this", "that", "with", "have", "from", "word",
        "what", "when", "were", "your", "said", "each", "which", "their", "will", "other", "about", "many", "then",
        "them", "these", "some", "make", "like", "into", "time", "look", "more", "write", "see", "way", "find",
        "long", "down", "day", "did", "get", "come", "made", "may", "part", "new", "sound", "take", "only", "little",
        "work", "know", "place", "year", "live", "back", "give", "most", "very", "after", "thing", "just", "name",
        "good", "sentence", "great", "think", "help", "line", "turn", "cause", "much", "mean", "before", "move",
        "right", "boy", "old", "too", "same", "tell", "does", "set", "three", "want", "well", "also", "play",
        "small", "end", "put", "home", "read", "hand", "port", "large", "spell", "add", "even", "land", "here",
        "must", "big", "high", "such", "follow", "act", "why", "ask", "men", "went", "kind", "off", "need",
        "house", "try", "again", "animal", "point", "mother", "world", "near", "build", "self", "earth", "father",
        "head", "stand", "own", "page", "found", "answer", "grow", "study", "still", "learn", "plant",
        "cover", "food", "sun", "four", "thought", "let", "keep", "eye", "never", "last", "door", "city",
        "tree", "cross", "since", "hard", "start", "might", "story", "saw", "far", "sea", "draw", "left", "late",
        "run", "while", "press", "close", "night", "real", "life", "few", "stop", "open", "seem", "together", "next",
        "white", "children", "begin", "got", "walk", "paper", "group", "always", "music", "those", "both", "mark",
        "book", "carry", "took", "science", "eat", "room", "friend", "began", "idea", "fish", "north", "once", "base",
        "hear", "horse", "cut", "sure", "watch", "colour", "face", "wood", "main", "enough", "plain", "girl", "usual",
        "young", "ready", "above", "ever", "red", "list", "though", "feel", "talk", "bird", "soon", "body",
    ];

    private static readonly Color LightBackground = Color.FromRgb(0xFA, 0xFA, 0xFA);
    private static readonly Color LightText = Color.FromRgb(0x1F, 0x1F, 0x1F);
    private static readonly Color DarkBackground = Color.FromRgb(0x1E, 0x1E, 0x1E);
    private static readonly Color DarkText = Color.FromRgb(0xD4, 0xD4, 0xD4);

    /// <summary>The background and the text colour of a theme.</summary>
    public static (Rgb Background, Rgb Text) ThemeColors(SyntheticTheme theme)
    {
        (Color background, Color text) = theme == SyntheticTheme.Dark ? (DarkBackground, DarkText) : (LightBackground, LightText);
        return (new Rgb(background.R, background.G, background.B), new Rgb(text.R, text.G, text.B));
    }

    /// <summary>Renders a page full of words. Run it on an STA thread.</summary>
    /// <exception cref="InvalidOperationException">The current thread is not an STA thread.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is not positive or the margin is negative.</exception>
    public static SyntheticPageResult Render(SyntheticPageOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Validate(options);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            throw new InvalidOperationException("SyntheticPage.Render needs an STA thread: WPF text rendering runs only there.");
        }

        (Color background, Color text) = options.Theme == SyntheticTheme.Dark
            ? (DarkBackground, DarkText)
            : (LightBackground, LightText);
        var visual = new DrawingVisual();
        TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Ideal);
        List<SyntheticWord> words;
        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawRectangle(Frozen(background), null, new Rect(0, 0, options.Width, options.Height));
            words = DrawLines(context, options, Frozen(text));
        }

        var bitmap = new RenderTargetBitmap(options.Width, options.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var pixels = new PixelBuffer(options.Width, options.Height);
        bitmap.CopyPixels(pixels.Data, pixels.Stride, 0);
        // On an opaque background WPF still gives anti-aliased text pixels alpha 254.
        Bgra.SetOpaque(pixels.Data);
        return new SyntheticPageResult(pixels, words);
    }

    private static void Validate(SyntheticPageOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Width, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfLessThan(options.Height, 1, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.Margin, nameof(options));
        if (!(options.FontSizePx > 0) || !(options.LineSpacing > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The font size and the line spacing must be positive.");
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(options.FontFamily, nameof(options));
    }

    /// <summary>Fills the page with lines of words, inside the margins. Returns each word with its ink box.</summary>
    private static List<SyntheticWord> DrawLines(DrawingContext context, SyntheticPageOptions options, Brush brush)
    {
        var typeface = new Typeface(new FontFamily(options.FontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        double spaceWidth = Format(" ", typeface, options.FontSizePx, brush).WidthIncludingTrailingWhitespace;
        double pitch = options.FontSizePx * options.LineSpacing;
        double lineHeight = Format("Hg", typeface, options.FontSizePx, brush).Height;
        Func<string> nextWord = WordSource(options.Seed);
        double right = options.Width - options.Margin;
        var words = new List<SyntheticWord>();
        string pending = nextWord();
        int line = 0;
        for (double top = options.Margin; top + lineHeight <= options.Height - options.Margin; top += pitch, line++)
        {
            double x = options.Margin;
            while (true)
            {
                FormattedText formatted = Format(pending, typeface, options.FontSizePx, brush);
                if (x + formatted.Width > right)
                {
                    break;
                }

                // A whole-pixel baseline, as on a real screen at 100% scale.
                double baseline = Math.Round(top + formatted.Baseline);
                var origin = new Point(x, baseline - formatted.Baseline);
                context.DrawText(formatted, origin);
                Rect ink = formatted.BuildGeometry(origin).Bounds;
                words.Add(new SyntheticWord(
                    pending, PixelRect.FromDouble(ink.X, ink.Y, ink.Width, ink.Height), line, ink, baseline));
                x += formatted.WidthIncludingTrailingWhitespace + spaceWidth;
                pending = nextWord();
            }
        }

        return words;
    }

    private static FormattedText Format(string text, Typeface typeface, double size, Brush brush) =>
        new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, size, brush,
            null, TextFormattingMode.Ideal, pixelsPerDip: 1.0);

    /// <summary>The word order: the list in order without a seed, else a seeded random choice.</summary>
    private static Func<string> WordSource(int? seed)
    {
        if (seed is int value)
        {
            var random = new Random(value);
            return () => WordList[random.Next(WordList.Length)];
        }

        int next = 0;
        return () => WordList[next++ % WordList.Length];
    }

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}

using System.Globalization;
using TurboSkimmer.Geometry;

namespace TurboSkimmer.Ocr;

// Privacy (R17): recognised text must never reach a log or an exception message. These types therefore
// override ToString: it shows sizes and counts, never the text.

/// <summary>One recognised word and its box in image pixels.</summary>
/// <param name="Text">The recognised text of the word. Never log it.</param>
/// <param name="Bounds">The word box in image pixels.</param>
public sealed record OcrWordBox(string Text, PixelRect Bounds)
{
    /// <summary>The recognised text of the word. Never log it.</summary>
    public string Text { get; init; } = Text ?? throw new ArgumentNullException(nameof(Text));

    /// <summary>Shows the text length and the box, not the text (R17).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"OcrWordBox {{ Length = {Text.Length}, Bounds = {Bounds} }}");
}

/// <summary>One recognised line: its words from left to right.</summary>
/// <param name="Words">The words of the line.</param>
public sealed record OcrLineBox(IReadOnlyList<OcrWordBox> Words)
{
    /// <summary>The words of the line.</summary>
    public IReadOnlyList<OcrWordBox> Words { get; init; } = Words ?? throw new ArgumentNullException(nameof(Words));

    /// <summary>The union of the word boxes, or <see cref="PixelRect.Empty"/> for a line without words.</summary>
    public PixelRect Bounds
    {
        get
        {
            PixelRect bounds = PixelRect.Empty;
            foreach (OcrWordBox word in Words)
            {
                bounds = bounds.Union(word.Bounds);
            }

            return bounds;
        }
    }

    /// <summary>The words joined by single spaces. Never log it.</summary>
    public string Text => string.Join(' ', Words.Select(word => word.Text));

    /// <summary>Two lines are equal when they have equal words in the same order.</summary>
    public bool Equals(OcrLineBox? other) =>
        other is not null && (ReferenceEquals(this, other) || Words.SequenceEqual(other.Words));

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (OcrWordBox word in Words)
        {
            hash.Add(word);
        }

        return hash.ToHashCode();
    }

    /// <summary>Shows the word count and the bounds, not the text (R17).</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"OcrLineBox {{ Words = {Words.Count}, Bounds = {Bounds} }}");
}

/// <summary>The OCR result of one image: its size and its lines, in image pixels.</summary>
/// <param name="Width">The width of the image in pixels.</param>
/// <param name="Height">The height of the image in pixels.</param>
/// <param name="Lines">The recognised lines.</param>
public sealed record OcrPage(int Width, int Height, IReadOnlyList<OcrLineBox> Lines)
{
    /// <summary>The width of the image in pixels, not negative.</summary>
    public int Width { get; init; } = Width >= 0 ? Width : throw new ArgumentOutOfRangeException(nameof(Width), Width, "The width must not be negative.");

    /// <summary>The height of the image in pixels, not negative.</summary>
    public int Height { get; init; } = Height >= 0 ? Height : throw new ArgumentOutOfRangeException(nameof(Height), Height, "The height must not be negative.");

    /// <summary>The recognised lines.</summary>
    public IReadOnlyList<OcrLineBox> Lines { get; init; } = Lines ?? throw new ArgumentNullException(nameof(Lines));

    /// <summary>The BCP-47 tag of the language that the OCR engine used for this page (for example "en-US"), also
    /// when the setting is "auto". Null when it is not known. The layout uses it for syllable breaks (R31).</summary>
    /// <remarks>A copy made with <c>with</c> (for example <see cref="Offset"/>) keeps the tag.</remarks>
    public string? LanguageTag { get; init; }

    /// <summary>The number of words on all lines.</summary>
    public int WordCount => Lines.Sum(line => line.Words.Count);

    /// <summary>Returns a copy with every word box moved by (<paramref name="dx"/>, <paramref name="dy"/>), for
    /// example from tile coordinates to image coordinates. Width and Height stay the same.</summary>
    public OcrPage Offset(int dx, int dy)
    {
        var lines = new OcrLineBox[Lines.Count];
        for (int i = 0; i < lines.Length; i++)
        {
            IReadOnlyList<OcrWordBox> words = Lines[i].Words;
            var moved = new OcrWordBox[words.Count];
            for (int j = 0; j < moved.Length; j++)
            {
                moved[j] = words[j] with { Bounds = words[j].Bounds.Offset(dx, dy) };
            }

            lines[i] = new OcrLineBox(moved);
        }

        return this with { Lines = lines };
    }

    /// <summary>Two pages are equal when they have the same size, the same language tag (the case does not matter)
    /// and equal lines in the same order.</summary>
    public bool Equals(OcrPage? other) =>
        other is not null &&
        (ReferenceEquals(this, other) ||
         (Width == other.Width && Height == other.Height &&
          string.Equals(LanguageTag, other.LanguageTag, StringComparison.OrdinalIgnoreCase) &&
          Lines.SequenceEqual(other.Lines)));

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Width);
        hash.Add(Height);
        hash.Add(LanguageTag, StringComparer.OrdinalIgnoreCase);
        foreach (OcrLineBox line in Lines)
        {
            hash.Add(line);
        }

        return hash.ToHashCode();
    }

    /// <summary>Shows the size and the counts, not the text (R17).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"OcrPage {{ Width = {Width}, Height = {Height}, Lines = {Lines.Count}, Words = {WordCount} }}");
}

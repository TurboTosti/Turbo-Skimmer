using System.Globalization;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Layout;

// Privacy (R17): a scene holds recognised text. ToString shows sizes and counts, never the text.

/// <summary>
/// One word that the overlay redraws (R5, R6, R7, D5). All coordinates are capture pixels: (0, 0) is the top-left
/// pixel of the captured <see cref="PixelBuffer"/>.
/// </summary>
/// <param name="Split">The word split for drawing: Lead and Rest in normal weight, Bold in bold weight.</param>
/// <param name="Box">The OCR word box.</param>
/// <param name="Cover">The rectangle to fill with <paramref name="Background"/> before the word is drawn: the box
/// grown by the cover padding and clipped to the capture.</param>
/// <param name="Background">The background colour around the word (R5).</param>
/// <param name="Foreground">The text colour of the word (R6).</param>
/// <param name="FontSizePx">The font size in pixels. All words of one OCR line have the same size.</param>
/// <param name="OriginX">The x of the pen origin of the word, before the horizontal scale.</param>
/// <param name="BaselineY">The y of the baseline. All words of one OCR line have the same baseline.</param>
/// <param name="ScaleX">The horizontal scale around <paramref name="OriginX"/>, so the word fills its box.</param>
public sealed record OverlayWord(
    WordSplit Split,
    PixelRect Box,
    PixelRect Cover,
    Rgb Background,
    Rgb Foreground,
    double FontSizePx,
    double OriginX,
    double BaselineY,
    double ScaleX)
{
    /// <summary>Shows the geometry and the colours, not the text (R17).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"OverlayWord {{ Length = {(Split.Lead?.Length ?? 0) + (Split.Bold?.Length ?? 0) + (Split.Rest?.Length ?? 0)}, Box = {Box}, " +
        $"Cover = {Cover}, Background = {Background}, Foreground = {Foreground}, FontSizePx = {FontSizePx:0.###}, " +
        $"OriginX = {OriginX:0.###}, BaselineY = {BaselineY:0.###}, ScaleX = {ScaleX:0.###} }}");
}

/// <summary>
/// Everything the overlay draws for one capture (D5): the redrawn words and the text line bounds. The overlay
/// has the size of the capture, and every coordinate is a capture pixel.
/// </summary>
/// <param name="Width">The width of the capture in pixels.</param>
/// <param name="Height">The height of the capture in pixels.</param>
/// <param name="Words">The words to redraw, line by line, from left to right. Words without letters and words
/// with unreliable colours are not here, so the original stays visible.</param>
/// <param name="TextLines">The bounds of each OCR line that has a word in the capture, also lines without a
/// redrawn word (numbers, low contrast): the dim mask (T11) must not darken any text.</param>
public sealed record OverlayScene(int Width, int Height, IReadOnlyList<OverlayWord> Words, IReadOnlyList<PixelRect> TextLines)
{
    /// <summary>The width of the capture in pixels, not negative.</summary>
    public int Width { get; init; } = Width >= 0 ? Width : throw new ArgumentOutOfRangeException(nameof(Width), Width, "The width must not be negative.");

    /// <summary>The height of the capture in pixels, not negative.</summary>
    public int Height { get; init; } = Height >= 0 ? Height : throw new ArgumentOutOfRangeException(nameof(Height), Height, "The height must not be negative.");

    /// <summary>The words to redraw.</summary>
    public IReadOnlyList<OverlayWord> Words { get; init; } = Words ?? throw new ArgumentNullException(nameof(Words));

    /// <summary>The bounds of the text lines.</summary>
    public IReadOnlyList<PixelRect> TextLines { get; init; } = TextLines ?? throw new ArgumentNullException(nameof(TextLines));

    /// <summary>A scene of the given size with no words and no lines.</summary>
    public static OverlayScene Empty(int width, int height) => new(width, height, [], []);

    /// <summary>Two scenes are equal when they have the same size and equal words and lines in the same order.</summary>
    public bool Equals(OverlayScene? other) =>
        other is not null &&
        (ReferenceEquals(this, other) ||
         (Width == other.Width && Height == other.Height &&
          Words.SequenceEqual(other.Words) && TextLines.SequenceEqual(other.TextLines)));

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Width);
        hash.Add(Height);
        foreach (OverlayWord word in Words)
        {
            hash.Add(word);
        }

        foreach (PixelRect line in TextLines)
        {
            hash.Add(line);
        }

        return hash.ToHashCode();
    }

    /// <summary>Shows the size and the counts, not the text (R17).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"OverlayScene {{ Width = {Width}, Height = {Height}, Words = {Words.Count}, TextLines = {TextLines.Count} }}");
}

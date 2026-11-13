namespace TurboSkimmer.Layout;

/// <summary>
/// The ink box and the advance of one word in a font, for a font size of 1 px (D5). Multiply by the font size
/// to get pixels. The values are relative to the pen origin on the baseline: x grows to the right and y grows
/// down, so <see cref="InkTop"/> is negative for ink above the baseline and <see cref="InkBottom"/> is positive
/// for descenders.
/// </summary>
/// <param name="InkLeft">The left edge of the ink. Positive when the first glyph has a left side bearing.</param>
/// <param name="InkTop">The top edge of the ink, negative above the baseline.</param>
/// <param name="InkRight">The right edge of the ink.</param>
/// <param name="InkBottom">The bottom edge of the ink: 0 on the baseline, positive below it.</param>
/// <param name="Advance">The distance from the pen origin to the pen position after the word.</param>
public readonly record struct InkMetrics(double InkLeft, double InkTop, double InkRight, double InkBottom, double Advance)
{
    /// <summary>The ink width per 1 px font size.</summary>
    public double InkWidth => InkRight - InkLeft;

    /// <summary>The ink height per 1 px font size.</summary>
    public double InkHeight => InkBottom - InkTop;

    /// <summary>True when every value is a finite number and the ink has a positive width and height. The
    /// layout can fit only such a word: a word without ink gives no size and no horizontal scale.</summary>
    public bool HasInk =>
        double.IsFinite(InkLeft) && double.IsFinite(InkTop) && double.IsFinite(InkRight) &&
        double.IsFinite(InkBottom) && double.IsFinite(Advance) && InkWidth > 0 && InkHeight > 0;
}

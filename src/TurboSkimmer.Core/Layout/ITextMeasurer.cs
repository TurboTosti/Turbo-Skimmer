using TurboSkimmer.Bolding;

namespace TurboSkimmer.Layout;

/// <summary>
/// Measures the ink of a word as the overlay draws it (D5). The WPF version (T6) uses the real font; Core tests
/// use a fake. Core does not know fonts, so the layout gets the metrics through this interface.
/// </summary>
/// <remarks>
/// <see cref="OverlayLayout.Build"/> calls <see cref="Measure"/> on the caller's thread, one time for each
/// distinct <see cref="WordSplit"/> in a page. The result must therefore depend only on the split and the font.
/// </remarks>
public interface ITextMeasurer
{
    /// <summary>Measures <c>Lead + Bold + Rest</c> as one run of text: <see cref="WordSplit.Bold"/> in bold weight,
    /// <see cref="WordSplit.Lead"/> and <see cref="WordSplit.Rest"/> in normal weight.</summary>
    /// <param name="split">The word, split by <see cref="BoldSplitter"/>.</param>
    /// <param name="fontFamily">The font family name, for example "Segoe UI".</param>
    /// <returns>The ink metrics for a font size of 1 px. Return metrics without ink (see
    /// <see cref="InkMetrics.HasInk"/>) when the word has no visible glyphs: the layout then skips the word.</returns>
    InkMetrics Measure(WordSplit split, string fontFamily);
}

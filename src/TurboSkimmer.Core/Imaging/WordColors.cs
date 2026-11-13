namespace TurboSkimmer.Imaging;

/// <summary>The colours of one word on the screen, from <see cref="ColorSampler"/>.</summary>
/// <param name="Background">The colour around the word (R5): the cover rectangle gets this colour.</param>
/// <param name="Foreground">The text colour (R6): the redrawn word gets this colour.</param>
/// <param name="Contrast">The WCAG 2 contrast ratio of the two colours, 1 to 21.</param>
/// <param name="IsReliable">False when the word box has no pixels or the contrast is too low to trust the
/// colours. The overlay then does not redraw the word, so the original stays visible (D5).</param>
public readonly record struct WordColors(Rgb Background, Rgb Foreground, double Contrast, bool IsReliable);

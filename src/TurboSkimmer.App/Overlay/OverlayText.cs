using System.Globalization;
using System.Windows;
using System.Windows.Media;
using TurboSkimmer.Bolding;

namespace TurboSkimmer.Overlay;

/// <summary>
/// Makes the WPF text of one redrawn word. <see cref="WpfTextMeasurer"/> and <see cref="OverlayRenderer"/> both
/// use it, so the measured ink and the drawn ink come from the same text (D5).
/// </summary>
/// <remarks>Call it on an STA thread. The brush must be frozen when the text goes to another thread.</remarks>
internal static class OverlayText
{
    /// <summary>Lead + Bold + Rest as one line: <see cref="WordSplit.Bold"/> in bold weight, the rest in normal
    /// weight, <see cref="TextFormattingMode.Ideal"/>, 1 WPF unit = 1 px.</summary>
    /// <param name="split">The word split. Null parts count as empty.</param>
    /// <param name="fontFamily">The font family name. WPF uses a fallback font when the family is missing.</param>
    /// <param name="sizePx">The font size (em size) in pixels.</param>
    /// <param name="brush">The text brush.</param>
    /// <param name="restBrush">An optional brush for Rest only.</param>
    public static FormattedText Format(WordSplit split, string fontFamily, double sizePx, Brush brush, Brush? restBrush = null)
    {
        string lead = split.Lead ?? string.Empty;
        string bold = split.Bold ?? string.Empty;
        string text = string.Concat(lead, bold, split.Rest);
        var typeface = new Typeface(new FontFamily(fontFamily), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, sizePx,
            brush, null, TextFormattingMode.Ideal, pixelsPerDip: 1.0);
        if (bold.Length > 0)
        {
            formatted.SetFontWeight(FontWeights.Bold, lead.Length, bold.Length);
        }

        if (restBrush is not null && !string.IsNullOrEmpty(split.Rest))
        {
            formatted.SetForegroundBrush(restBrush, lead.Length + bold.Length, split.Rest.Length);
        }

        return formatted;
    }
}

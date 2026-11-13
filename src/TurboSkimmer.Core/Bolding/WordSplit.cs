using System.Globalization;

namespace TurboSkimmer.Bolding;

/// <summary>
/// One word split for drawing (R7, R10): <paramref name="Lead"/> stays normal, <paramref name="Bold"/> is drawn
/// bold, <paramref name="Rest"/> stays normal. Lead + Bold + Rest is always the original word.
/// </summary>
/// <param name="Lead">Everything before the first letter: punctuation, digits, quotes.</param>
/// <param name="Bold">From the first letter up to and including the last bold letter.</param>
/// <param name="Rest">Everything after the bold part.</param>
public readonly record struct WordSplit(string Lead, string Bold, string Rest)
{
    /// <summary>True when the word has at least one letter. A word without letters is not redrawn (D5).</summary>
    public bool HasLetters => !string.IsNullOrEmpty(Bold);

    /// <summary>Shows the part lengths, not the text: the word comes from the screen (R17).</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"WordSplit {{ Lead = {Lead?.Length ?? 0} chars, Bold = {Bold?.Length ?? 0} chars, Rest = {Rest?.Length ?? 0} chars }}");
}

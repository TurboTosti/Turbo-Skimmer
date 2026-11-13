using System.Globalization;
using System.Text;

namespace TurboSkimmer.Bolding;

/// <summary>
/// The bolding rule (R10): count letters only; leading punctuation and digits stay unchanged; 1 to 3 letters
/// give 1 bold letter, 4 letters give 2, and 5 or more give ceil(letters × ratio).
/// </summary>
/// <remarks>
/// The rule works on text elements (what the user sees as one character), so a letter with a combining accent
/// or a letter outside the Basic Multilingual Plane (a surrogate pair) is never cut in two.
/// </remarks>
public static class BoldSplitter
{
    /// <summary>The smallest bold ratio.</summary>
    public const double MinRatio = 0.1;

    /// <summary>The largest bold ratio.</summary>
    public const double MaxRatio = 0.9;

    /// <summary>The default bold ratio (R11).</summary>
    public const double DefaultRatio = 0.5;

    /// <summary>Products such as 10 × 0.3 give 3.0000000000000004 in floating point. Rounding to this many
    /// decimals before the ceiling keeps the result at 3.</summary>
    private const int RatioDecimals = 9;

    /// <summary>Splits a word into its normal lead, its bold part and its normal rest.</summary>
    /// <param name="word">The word as the OCR engine read it.</param>
    /// <param name="ratio">The bold ratio for words of 5 or more letters, <see cref="MinRatio"/> to <see cref="MaxRatio"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ratio is outside 0.1 to 0.9, or NaN.</exception>
    public static WordSplit Split(string word, double ratio)
    {
        ArgumentNullException.ThrowIfNull(word);
        RequireRatio(ratio);

        (int letters, int firstLetter) = CountLetters(word);
        if (letters == 0)
        {
            return new WordSplit(word, string.Empty, string.Empty);
        }

        int boldEnd = EndOfLetter(word, firstLetter, BoldLetterCount(letters, ratio));
        return new WordSplit(word[..firstLetter], word[firstLetter..boldEnd], word[boldEnd..]);
    }

    /// <summary>The number of bold letters for a word with <paramref name="letters"/> letters (R10).</summary>
    /// <returns>0 for no letters; otherwise 1 to <paramref name="letters"/>.</returns>
    public static int BoldLetterCount(int letters, double ratio)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(letters);
        RequireRatio(ratio);

        int count = letters switch
        {
            0 => 0,
            <= 3 => 1,
            4 => 2,
            _ => (int)Math.Ceiling(Math.Round(letters * ratio, RatioDecimals)),
        };
        return letters == 0 ? 0 : Math.Clamp(count, 1, letters);
    }

    /// <summary>True when the text element that starts at <paramref name="index"/> is a letter: its first code
    /// point is a letter. Combining marks after it belong to the same text element.</summary>
    private static bool IsLetterAt(string word, int index)
    {
        Rune.DecodeFromUtf16(word.AsSpan(index), out Rune rune, out _);
        return Rune.IsLetter(rune);
    }

    /// <summary>Counts the letters and finds the start of the first one (-1 when there is none).</summary>
    private static (int Letters, int FirstLetter) CountLetters(string word)
    {
        int letters = 0;
        int firstLetter = -1;
        for (int index = 0; index < word.Length; index += StringInfo.GetNextTextElementLength(word, index))
        {
            if (IsLetterAt(word, index))
            {
                letters++;
                if (firstLetter < 0)
                {
                    firstLetter = index;
                }
            }
        }

        return (letters, firstLetter);
    }

    /// <summary>The index just after the <paramref name="count"/>-th letter, counted from <paramref name="start"/>.
    /// Non-letters between the letters (the hyphen in "e-mail") are inside that range.</summary>
    private static int EndOfLetter(string word, int start, int count)
    {
        int seen = 0;
        int index = start;
        while (index < word.Length)
        {
            int length = StringInfo.GetNextTextElementLength(word, index);
            if (IsLetterAt(word, index) && ++seen == count)
            {
                return index + length;
            }

            index += length;
        }

        return word.Length;
    }

    private static void RequireRatio(double ratio)
    {
        if (!(ratio >= MinRatio && ratio <= MaxRatio))
        {
            throw new ArgumentOutOfRangeException(nameof(ratio), ratio,
                $"The bold ratio must be between {MinRatio.ToString(CultureInfo.InvariantCulture)} and {MaxRatio.ToString(CultureInfo.InvariantCulture)}.");
        }
    }
}

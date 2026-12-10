using System.Globalization;
using System.Text;

namespace TurboSkimmer.Bolding;

/// <summary>
/// The bolding rule (R10): count letters only; leading punctuation and digits stay unchanged; 1 to 3 letters
/// give 1 bold letter, 4 letters give 2, and 5 or more give ceil(letters × ratio). With a syllable language
/// (R31), the bold part ends at the syllable break closest to that count.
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

    /// <summary>Runs of letters up to this many UTF-16 units use a stack buffer for their breaks.</summary>
    private const int StackLimit = 256;

    /// <summary>Splits a word into its normal lead, its bold part and its normal rest.</summary>
    /// <param name="word">The word as the OCR engine read it.</param>
    /// <param name="ratio">The bold ratio for words of 5 or more letters, <see cref="MinRatio"/> to <see cref="MaxRatio"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ratio is outside 0.1 to 0.9, or NaN.</exception>
    public static WordSplit Split(string word, double ratio) => Split(word, ratio, SyllableLanguage.None);

    /// <summary>Splits a word into its normal lead, its bold part and its normal rest, with syllable breaks (R31).</summary>
    /// <remarks>
    /// <para>With <see cref="SyllableLanguage.None"/>, the result is the R10 result of <see cref="Split(string, double)"/>.</para>
    /// <para>Otherwise the target is <see cref="BoldLetterCount"/> of all letters of the word. The breaks come from
    /// the first run of letters: from the first letter up to the first text element that is not a letter. The bold
    /// part ends at the break closest to the target; on a tie, at the earlier break. Without a break in that run,
    /// the result is the R10 result.</para>
    /// </remarks>
    /// <param name="word">The word as the OCR engine read it.</param>
    /// <param name="ratio">The bold ratio for words of 5 or more letters, <see cref="MinRatio"/> to <see cref="MaxRatio"/>.</param>
    /// <param name="language">The language of the syllable breaks. The first call for a language loads its patterns.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ratio is outside 0.1 to 0.9 or NaN, or the language is not defined.</exception>
    public static WordSplit Split(string word, double ratio, SyllableLanguage language)
    {
        ArgumentNullException.ThrowIfNull(word);
        RequireRatio(ratio);
        Hyphenator? hyphenator = language == SyllableLanguage.None ? null : Hyphenator.For(language);

        (int letters, int firstLetter) = CountLetters(word);
        if (letters == 0)
        {
            return new WordSplit(word, string.Empty, string.Empty);
        }

        int bold = BoldLetterCount(letters, ratio);
        if (hyphenator is not null)
        {
            bold = ClosestBreak(hyphenator, word, firstLetter, bold);
        }

        int boldEnd = EndOfLetter(word, firstLetter, bold);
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

    /// <summary>The syllable break in the first run of letters that is closest to <paramref name="target"/>, as a
    /// letter count. On a tie, the earlier break. Without a break: <paramref name="target"/> (the R10 count).</summary>
    private static int ClosestBreak(Hyphenator hyphenator, string word, int firstLetter, int target)
    {
        ReadOnlySpan<char> run = word.AsSpan(firstLetter, EndOfLetterRun(word, firstLetter) - firstLetter);
        Span<int> breaks = run.Length <= StackLimit ? stackalloc int[run.Length] : new int[run.Length];
        int count = hyphenator.FindBreaks(run, breaks);

        int best = target;
        int bestDistance = int.MaxValue;
        foreach (int letters in breaks[..count])
        {
            // The breaks are in ascending order, and only a strictly closer break replaces the best one.
            int distance = Math.Abs(letters - target);
            if (distance < bestDistance)
            {
                best = letters;
                bestDistance = distance;
            }
        }

        return best;
    }

    /// <summary>The index of the first text element at or after <paramref name="start"/> that is not a letter, or
    /// the length of the word.</summary>
    private static int EndOfLetterRun(string word, int start)
    {
        int index = start;
        while (index < word.Length && IsLetterAt(word, index))
        {
            index += StringInfo.GetNextTextElementLength(word, index);
        }

        return index;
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

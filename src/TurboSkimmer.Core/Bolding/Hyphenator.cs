using System.Buffers;
using System.Globalization;
using System.Text;

namespace TurboSkimmer.Bolding;

/// <summary>
/// Finds the syllable breaks of a word with Liang's hyphenation algorithm and the TeX patterns of hyph-utf8 (R31).
/// </summary>
/// <remarks>
/// <para>The pattern files are embedded unchanged in this assembly (<c>Bolding/Patterns</c>, see
/// THIRD-PARTY-NOTICES.md). Each language loads one time, at its first use. A loaded instance never changes, so
/// many threads can use it at the same time.</para>
/// <para>The algorithm works on the lower-case NFC form of the letters. It gives each break as the number of
/// letters (text elements) before it, so a break never cuts a text element in two. The exception list of the
/// file replaces the patterns for its words. The left and right minimums of the file apply to every break.</para>
/// </remarks>
public sealed class Hyphenator
{
    /// <summary>Words up to this many UTF-16 units use stack buffers; longer words use arrays.</summary>
    private const int StackLimit = 256;

    private const int Root = 0;

    /// <summary>The mark for the start and the end of the word in the patterns, for example ".ex5".</summary>
    private const char WordEdge = '.';

    private const string ResourcePrefix = "TurboSkimmer.Bolding.Patterns.";

    private static readonly Lazy<Hyphenator> EnglishPatterns = new(() => Load("hyph-en-us.tex"));
    private static readonly Lazy<Hyphenator> DutchPatterns = new(() => Load("hyph-nl.tex"));

    /// <summary>The trie of the pattern letters. Key: (node &lt;&lt; 16) | character; value: the child node.</summary>
    private readonly Dictionary<long, int> edges = [];

    /// <summary>Per trie node: the gap values of the pattern that ends there, or null.</summary>
    private readonly byte[]?[] gapValues;

    /// <summary>Exception word → the break positions, in UTF-16 units of the word.</summary>
    private readonly Dictionary<string, int[]> exceptions = new(StringComparer.Ordinal);

    private readonly Dictionary<string, int[]>.AlternateLookup<ReadOnlySpan<char>> exceptionLookup;

    private Hyphenator(TexPatternFile file)
    {
        LeftMin = file.LeftMin;
        RightMin = file.RightMin;
        var nodes = new List<byte[]?> { null };
        foreach (string pattern in file.Patterns)
        {
            // A non-standard pattern (libhyphen "pattern/replacement,start,cut") changes letters at the break.
            // The overlay never changes the letters of a word, so it skips these patterns.
            if (pattern.Contains('/'))
            {
                SkippedPatternCount++;
                continue;
            }

            AddPattern(pattern, nodes);
            PatternCount++;
        }

        gapValues = [.. nodes];
        foreach (string exception in file.Exceptions)
        {
            AddException(exception);
        }

        ExceptionCount = exceptions.Count;
        exceptionLookup = exceptions.GetAlternateLookup<ReadOnlySpan<char>>();
    }

    /// <summary>The fewest letters before a break (from the pattern file).</summary>
    public int LeftMin { get; }

    /// <summary>The fewest letters after a break (from the pattern file).</summary>
    public int RightMin { get; }

    /// <summary>The number of standard patterns in use.</summary>
    public int PatternCount { get; }

    /// <summary>The number of non-standard patterns (with replacements) that are not used.</summary>
    public int SkippedPatternCount { get; }

    /// <summary>The number of words in the exception list.</summary>
    public int ExceptionCount { get; }

    /// <summary>The hyphenator of a language. It loads the patterns at the first call for that language.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The language is <see cref="SyllableLanguage.None"/> or not defined.</exception>
    public static Hyphenator For(SyllableLanguage language) => language switch
    {
        SyllableLanguage.English => EnglishPatterns.Value,
        SyllableLanguage.Dutch => DutchPatterns.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "Only English and Dutch have syllable patterns."),
    };

    /// <summary>Makes a hyphenator from the text of a TeX pattern file in the hyph-utf8 format.</summary>
    /// <param name="source">The file text: a YAML header in comments with "hyphenmins", a <c>\patterns{...}</c> group
    /// and an optional <c>\hyphenation{...}</c> exception list.</param>
    /// <exception cref="FormatException">The text has no patterns group, no hyphenmins or a pattern without letters.</exception>
    public static Hyphenator FromTex(string source) => new(TexPatternFile.Parse(source));

    /// <summary>The syllable breaks of one run of letters.</summary>
    /// <param name="letters">A run of letters, for example "Remarkable". Each text element counts as one letter.</param>
    /// <returns>The break positions in ascending order, as the number of letters before each break. For example
    /// "remarkable" (re-mark-able) gives 2 and 6. Empty when the word has no break.</returns>
    public int[] Breaks(string letters)
    {
        ArgumentNullException.ThrowIfNull(letters);
        Span<int> breaks = letters.Length <= StackLimit ? stackalloc int[letters.Length] : new int[letters.Length];
        int count = FindBreaks(letters, breaks);
        return breaks[..count].ToArray();
    }

    /// <summary>Writes the breaks of <paramref name="letters"/> to <paramref name="breaks"/> and returns their count.</summary>
    /// <param name="letters">A run of letters.</param>
    /// <param name="breaks">At least <paramref name="letters"/>.Length entries.</param>
    internal int FindBreaks(ReadOnlySpan<char> letters, Span<int> breaks)
    {
        // A text element has at least one UTF-16 unit, so a shorter word cannot have a break.
        if (letters.Length < LeftMin + RightMin)
        {
            return 0;
        }

        if (IsOneUnitPerLetter(letters))
        {
            Span<char> lower = letters.Length <= StackLimit ? stackalloc char[letters.Length] : new char[letters.Length];
            for (int index = 0; index < letters.Length; index++)
            {
                lower[index] = char.ToLowerInvariant(letters[index]);
            }

            return FindBreaks(lower, [], letters.Length, breaks);
        }

        (string word, int[] letterEnds) = LowerNfcPerLetter(letters);
        return FindBreaks(word, letterEnds, letterEnds.Length, breaks);
    }

    /// <summary>True when each UTF-16 unit is one text element that is already lower-case NFC after
    /// <see cref="char.ToLowerInvariant"/>. Below U+0300 no character composes, decomposes or extends another,
    /// except CR LF.</summary>
    private static bool IsOneUnitPerLetter(ReadOnlySpan<char> letters)
    {
        foreach (char c in letters)
        {
            if (c >= '\u0300' || c == '\r')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The lower-case NFC form of each text element, and the end of each element in the result.</summary>
    private static (string Word, int[] LetterEnds) LowerNfcPerLetter(ReadOnlySpan<char> letters)
    {
        var word = new StringBuilder(letters.Length + 8);
        var ends = new List<int>(letters.Length);
        for (int index = 0; index < letters.Length;)
        {
            int length = StringInfo.GetNextTextElementLength(letters[index..]);
            word.Append(LowerNfc(letters.Slice(index, length).ToString()));
            ends.Add(word.Length);
            index += length;
        }

        return (word.ToString(), [.. ends]);
    }

    /// <summary>One text element in lower case and NFC. An invalid element (a lone surrogate) cannot be
    /// normalised; it stays as it is and matches no pattern.</summary>
    private static string LowerNfc(string element)
    {
        string lower = element.ToLowerInvariant();
        return IsValidUtf16(lower) && !lower.IsNormalized(NormalizationForm.FormC)
            ? lower.Normalize(NormalizationForm.FormC)
            : lower;
    }

    /// <summary>True when the text has no lone surrogate. Normalize throws on a lone surrogate.</summary>
    private static bool IsValidUtf16(ReadOnlySpan<char> text)
    {
        while (!text.IsEmpty)
        {
            if (Rune.DecodeFromUtf16(text, out _, out int used) != OperationStatus.Done)
            {
                return false;
            }

            text = text[used..];
        }

        return true;
    }

    /// <summary>Liang's algorithm on the lower-case NFC word.</summary>
    /// <param name="word">The lower-case NFC letters.</param>
    /// <param name="letterEnds">The end of each letter in <paramref name="word"/>; empty when each letter is one unit.</param>
    /// <param name="letterCount">The number of letters.</param>
    /// <param name="breaks">Receives the breaks as letter counts.</param>
    private int FindBreaks(ReadOnlySpan<char> word, ReadOnlySpan<int> letterEnds, int letterCount, Span<int> breaks)
    {
        if (letterCount < LeftMin + RightMin)
        {
            return 0;
        }

        // gaps[k] is the value of the gap before unit k of ".word.". So the gap after unit `end` of the word is
        // gaps[end + 1]. An odd value is a break.
        int gapCount = word.Length + 3;
        Span<byte> gaps = gapCount <= StackLimit ? stackalloc byte[gapCount] : new byte[gapCount];
        gaps.Clear();
        if (exceptionLookup.TryGetValue(word, out int[]? positions))
        {
            foreach (int position in positions)
            {
                gaps[position + 1] = 1;
            }
        }
        else
        {
            ApplyPatterns(word, gaps);
        }

        int count = 0;
        for (int letters = LeftMin; letters <= letterCount - RightMin; letters++)
        {
            int end = letterEnds.IsEmpty ? letters : letterEnds[letters - 1];
            if ((gaps[end + 1] & 1) != 0)
            {
                breaks[count++] = letters;
            }
        }

        return count;
    }

    /// <summary>Gives each gap the highest value of all patterns that match ".word." there.</summary>
    private void ApplyPatterns(ReadOnlySpan<char> word, Span<byte> gaps)
    {
        int length = word.Length + 2;
        for (int start = 0; start < length; start++)
        {
            int node = Root;
            for (int position = start; position < length; position++)
            {
                char c = position == 0 || position == length - 1 ? WordEdge : word[position - 1];
                if (!edges.TryGetValue(Key(node, c), out node))
                {
                    break;
                }

                if (gapValues[node] is byte[] values)
                {
                    for (int gap = 0; gap < values.Length; gap++)
                    {
                        gaps[start + gap] = Math.Max(gaps[start + gap], values[gap]);
                    }
                }
            }
        }
    }

    /// <summary>Adds a standard pattern, for example "a1b": the letters "ab" with the gap values 0, 1, 0.</summary>
    private void AddPattern(string pattern, List<byte[]?> nodes)
    {
        Span<byte> values = stackalloc byte[pattern.Length + 1];
        values.Clear();
        int node = Root;
        int letters = 0;
        foreach (char c in pattern)
        {
            if (char.IsAsciiDigit(c))
            {
                values[letters] = (byte)(c - '0');
                continue;
            }

            long key = Key(node, c);
            if (!edges.TryGetValue(key, out int child))
            {
                child = nodes.Count;
                nodes.Add(null);
                edges.Add(key, child);
            }

            node = child;
            letters++;
        }

        if (letters == 0)
        {
            throw new FormatException("A pattern in the pattern file has no letters.");
        }

        byte[] gaps = values[..(letters + 1)].ToArray();
        if (nodes[node] is byte[] earlier)
        {
            // The same letters two times: keep the higher value of each gap, as if both patterns matched.
            for (int gap = 0; gap < gaps.Length; gap++)
            {
                gaps[gap] = Math.Max(gaps[gap], earlier[gap]);
            }
        }

        nodes[node] = gaps;
    }

    /// <summary>Adds an exception word, for example "ta-ble": the word "table" with a break after 2 units.</summary>
    private void AddException(string exception)
    {
        var word = new StringBuilder(exception.Length);
        var positions = new List<int>();
        foreach (char c in exception)
        {
            if (c == '-')
            {
                positions.Add(word.Length);
            }
            else
            {
                word.Append(c);
            }
        }

        if (word.Length > 0)
        {
            exceptions[word.ToString()] = [.. positions];
        }
    }

    private static long Key(int node, char c) => ((long)node << 16) | c;

    private static Hyphenator Load(string fileName)
    {
        using Stream stream = typeof(Hyphenator).Assembly.GetManifestResourceStream(ResourcePrefix + fileName)
            ?? throw new InvalidOperationException($"The embedded pattern file {fileName} is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return FromTex(reader.ReadToEnd());
    }
}

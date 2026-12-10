using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TurboSkimmer.Bolding;
using TurboSkimmer.Core.Tests.TestSupport;

namespace TurboSkimmer.Core.Tests.Bolding;

public sealed class HyphenatorTests
{
    // ---- Real words ----

    /// <summary>US English. Each expected value is the output of the hyph-en-us patterns (checked with a second,
    /// independent Liang implementation) and agrees with the Merriam-Webster syllables, except where the right
    /// minimum of 3 letters forbids a break (com·put·er, read·er).</summary>
    [Theory]
    [InlineData("remarkable", "re-mark-able")]
    [InlineData("information", "in-for-ma-tion")]
    [InlineData("hyphenation", "hy-phen-ation")]
    [InlineData("algorithm", "al-go-rithm")]
    [InlineData("understanding", "un-der-stand-ing")]
    [InlineData("development", "de-vel-op-ment")]
    [InlineData("beautiful", "beau-ti-ful")]
    [InlineData("dictionary", "dic-tio-nary")]
    [InlineData("important", "im-por-tant")]
    [InlineData("language", "lan-guage")]
    [InlineData("children", "chil-dren")]
    [InlineData("syllable", "syl-la-ble")]
    [InlineData("people", "peo-ple")]
    [InlineData("between", "be-tween")]
    [InlineData("reading", "read-ing")]
    [InlineData("skimming", "skim-ming")]
    [InlineData("presentation", "pre-sen-ta-tion")]
    [InlineData("computer", "com-puter")] // com·put·er: "er" is shorter than the right minimum
    [InlineData("reader", "reader")] // read·er: the same
    [InlineData("through", "through")]
    [InlineData("about", "about")]
    [InlineData("the", "the")]
    [InlineData("a", "a")]
    public void Breaks_EnglishWord_GivesTheExpectedSyllables(string word, string expected)
    {
        Assert.Equal(expected, Hyphenate(SyllableLanguage.English, word));
    }

    /// <summary>Dutch. Each expected value is the output of the hyph-nl patterns (checked with a second,
    /// independent Liang implementation) and agrees with the Woordenlijst Nederlandse Taal. The patterns never
    /// leave one letter alone at the start or the end of a word (u·ni·ver·si·teit, i·dee·ën).</summary>
    [Theory]
    [InlineData("boterham", "bo-ter-ham")]
    [InlineData("opleiding", "op-lei-ding")]
    [InlineData("ziekenhuis", "zie-ken-huis")]
    [InlineData("fietsenstalling", "fiet-sen-stal-ling")]
    [InlineData("aardappel", "aard-ap-pel")]
    [InlineData("appeltaart", "ap-pel-taart")]
    [InlineData("universiteit", "uni-ver-si-teit")]
    [InlineData("woordenboek", "woor-den-boek")]
    [InlineData("ontwikkeling", "ont-wik-ke-ling")]
    [InlineData("kinderen", "kin-de-ren")]
    [InlineData("eigenlijk", "ei-gen-lijk")]
    [InlineData("belangrijk", "be-lang-rijk")]
    [InlineData("coördinatie", "co-ör-di-na-tie")]
    [InlineData("beëindigen", "be-ëin-di-gen")]
    [InlineData("reünie", "re-ü-nie")]
    [InlineData("zeeën", "zee-ën")]
    [InlineData("kopje", "kop-je")]
    [InlineData("lezen", "le-zen")]
    [InlineData("taal", "taal")]
    [InlineData("huis", "huis")]
    public void Breaks_DutchWord_GivesTheExpectedSyllables(string word, string expected)
    {
        Assert.Equal(expected, Hyphenate(SyllableLanguage.Dutch, word));
    }

    [Theory]
    [InlineData(SyllableLanguage.English, "remarkable", new[] { 2, 6 })]
    [InlineData(SyllableLanguage.English, "information", new[] { 2, 5, 7 })]
    [InlineData(SyllableLanguage.Dutch, "boterham", new[] { 2, 5 })]
    [InlineData(SyllableLanguage.Dutch, "opleiding", new[] { 2, 5 })]
    public void Breaks_Word_AreLetterCountsInAscendingOrder(SyllableLanguage language, string word, int[] expected)
    {
        Assert.Equal(expected, Hyphenator.For(language).Breaks(word));
    }

    // ---- The exception list ----

    /// <summary>The exception list replaces the patterns for its words. Pattern output for comparison: "table",
    /// "pre-sent", "pro-ject", "as-so-ci-ates", "mee-st-al", "spie-ge-l-ei", "he-r-e-nen".</summary>
    [Theory]
    [InlineData(SyllableLanguage.English, "table", "ta-ble")]
    [InlineData(SyllableLanguage.English, "present", "present")]
    [InlineData(SyllableLanguage.English, "project", "project")]
    [InlineData(SyllableLanguage.English, "associates", "as-so-ciates")]
    [InlineData(SyllableLanguage.English, "Table", "Ta-ble")]
    [InlineData(SyllableLanguage.Dutch, "meestal", "meest-al")]
    [InlineData(SyllableLanguage.Dutch, "spiegelei", "spie-gel-ei")]
    [InlineData(SyllableLanguage.Dutch, "herenen", "her-e-nen")]
    [InlineData(SyllableLanguage.Dutch, "Handelstaal", "Han-dels-taal")]
    public void Breaks_ExceptionWord_UsesTheExceptionList(SyllableLanguage language, string word, string expected)
    {
        Assert.Equal(expected, Hyphenate(language, word));
    }

    [Theory]
    [InlineData(SyllableLanguage.English, "tables", "ta-bles")] // not in the list: the patterns apply
    [InlineData(SyllableLanguage.English, "presentation", "pre-sen-ta-tion")]
    public void Breaks_WordThatOnlyStartsLikeAnException_UsesThePatterns(SyllableLanguage language, string word, string expected)
    {
        Assert.Equal(expected, Hyphenate(language, word));
    }

    // ---- The pattern files ----

    [Theory]
    [InlineData(SyllableLanguage.English, 2, 3, 4938, 14)]
    [InlineData(SyllableLanguage.Dutch, 2, 2, 12724, 40)]
    public void For_Language_LoadsTheMinimumsPatternsAndExceptionsOfItsFile(
        SyllableLanguage language, int left, int right, int patterns, int exceptions)
    {
        Hyphenator hyphenator = Hyphenator.For(language);

        Assert.Equal(left, hyphenator.LeftMin);
        Assert.Equal(right, hyphenator.RightMin);
        Assert.Equal(patterns, hyphenator.PatternCount);
        Assert.Equal(exceptions, hyphenator.ExceptionCount);
        Assert.Equal(0, hyphenator.SkippedPatternCount); // hyph-utf8 TeX files have no non-standard patterns
    }

    /// <summary>The embedded files are the unchanged hyph-utf8 files (tag CTAN-2024.12.31). A Windows checkout
    /// with core.autocrlf=true has CRLF line ends, so the hash is taken with LF line ends, as upstream.</summary>
    [Theory]
    [InlineData("hyph-en-us.tex", "f4ffcd96c5cbc886bdad23f95dcae8edc3cd3620eae62f7946eceda97c4e68f8")]
    [InlineData("hyph-nl.tex", "d21499bfbee53e4d50e867ef92a41fd28b65725d7c91c980e4f8f02889bf6b2a")]
    public void EmbeddedPatternFile_IsTheUnchangedUpstreamFileOfTheRepository(string file, string upstreamSha256)
    {
        byte[] embedded = ReadEmbedded(file);
        byte[] inRepository = File.ReadAllBytes(
            Path.Combine(RepoRoot.Find(), "src", "TurboSkimmer.Core", "Bolding", "Patterns", file));

        Assert.Equal(inRepository, embedded);
        Assert.Equal(upstreamSha256, Convert.ToHexStringLower(SHA256.HashData(WithLfLineEnds(embedded))));
    }

    [Fact]
    public void For_ManyThreadsAtTheSameTime_GiveOneInstancePerLanguageAndTheSameBreaks()
    {
        var english = new Hyphenator[64];
        var dutch = new Hyphenator[64];
        var breaks = new string[64];

        Parallel.For(0, 64, index =>
        {
            english[index] = Hyphenator.For(SyllableLanguage.English);
            dutch[index] = Hyphenator.For(SyllableLanguage.Dutch);
            breaks[index] = string.Join(',', english[index].Breaks("information")) + "|" +
                string.Join(',', dutch[index].Breaks("fietsenstalling"));
        });

        Assert.All(english, hyphenator => Assert.Same(english[0], hyphenator));
        Assert.All(dutch, hyphenator => Assert.Same(dutch[0], hyphenator));
        Assert.NotSame(english[0], dutch[0]);
        Assert.All(breaks, value => Assert.Equal("2,5,7|4,7,11", value));
    }

    [Theory]
    [InlineData(SyllableLanguage.None)]
    [InlineData((SyllableLanguage)3)]
    [InlineData((SyllableLanguage)(-1))]
    public void For_LanguageWithoutPatterns_Throws(SyllableLanguage language)
    {
        Assert.Throws<ArgumentOutOfRangeException>("language", () => Hyphenator.For(language));
    }

    // ---- Case, normalisation and text elements ----

    [Theory]
    [InlineData(SyllableLanguage.English, "REMARKABLE", "RE-MARK-ABLE")]
    [InlineData(SyllableLanguage.English, "Information", "In-for-ma-tion")]
    [InlineData(SyllableLanguage.English, "rEmArKaBlE", "rE-mArK-aBlE")]
    [InlineData(SyllableLanguage.Dutch, "OPLEIDING", "OP-LEI-DING")]
    [InlineData(SyllableLanguage.Dutch, "COÖRDINATIE", "CO-ÖR-DI-NA-TIE")]
    public void Breaks_UpperOrMixedCase_GivesTheBreaksOfTheLowerCaseWord(SyllableLanguage language, string word, string expected)
    {
        Assert.Equal(expected, Hyphenate(language, word));
    }

    [Theory]
    [InlineData("coördinatie", new[] { 2, 4, 6, 8 })]
    [InlineData("reünie", new[] { 2, 3 })]
    [InlineData("beëindigen", new[] { 2, 5, 7 })]
    [InlineData("zeeën", new[] { 3 })]
    public void Breaks_DecomposedAccents_GiveTheBreaksOfTheComposedWord(string word, int[] expected)
    {
        Hyphenator dutch = Hyphenator.For(SyllableLanguage.Dutch);
        string decomposed = word.Normalize(NormalizationForm.FormD);
        Assert.NotEqual(word.Length, decomposed.Length);

        Assert.Equal(expected, dutch.Breaks(word));
        Assert.Equal(expected, dutch.Breaks(decomposed));
        Assert.Equal(expected, dutch.Breaks(decomposed.ToUpperInvariant()));
    }

    [Fact]
    public void Breaks_LetterWithAnExtraCombiningMark_CountsItAsOneLetter()
    {
        // "q\u0303" has no precomposed form, so NFC keeps two UTF-16 units. It is one letter, and a break never
        // falls between the q and its mark.
        string word = "inq\u0303formation";
        int letters = new StringInfo(word).LengthInTextElements;

        int[] breaks = Hyphenator.For(SyllableLanguage.English).Breaks(word);

        // The reference implementation gives the gaps after code points 2, 4, 7 and 9 of "inq~formation".
        // The gap after code point 4 is the gap after the third letter, "q\u0303".
        Assert.Equal(12, letters);
        Assert.Equal(new[] { 2, 3, 6, 8 }, breaks);
    }

    [Theory]
    [InlineData("\U0001D400\U0001D401\U0001D402\U0001D403\U0001D404\U0001D405")] // mathematical bold letters
    [InlineData("\U00010437\U00010438\U00010439\U0001043A\U0001043B")] // Deseret letters
    [InlineData("日本語の文章です")]
    [InlineData("ab\uD800cdefgh")] // a lone surrogate
    [InlineData("e-mail-address")]
    [InlineData("12345678")]
    public void Breaks_TextWithoutPatternsOrWithNonLetters_DoesNotThrow(string text)
    {
        int letters = new StringInfo(text).LengthInTextElements;

        foreach (SyllableLanguage language in new[] { SyllableLanguage.English, SyllableLanguage.Dutch })
        {
            Hyphenator hyphenator = Hyphenator.For(language);
            int[] breaks = hyphenator.Breaks(text);
            Assert.All(breaks, count => Assert.InRange(count, hyphenator.LeftMin, letters - hyphenator.RightMin));
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("a")]
    [InlineData("ab")]
    [InlineData("abcd")] // English needs 2 + 3 letters for a break
    public void Breaks_WordShorterThanBothMinimums_HasNoBreak(string word)
    {
        Assert.Empty(Hyphenator.For(SyllableLanguage.English).Breaks(word));
    }

    [Fact]
    public void Breaks_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Hyphenator.For(SyllableLanguage.English).Breaks(null!));
    }

    [Theory]
    [InlineData(SyllableLanguage.English, "information")]
    [InlineData(SyllableLanguage.Dutch, "coördinatie")]
    [InlineData(SyllableLanguage.Dutch, "coo\u0308rdinatie")]
    public void Breaks_WordLongerThanTheStackBuffers_WorksAndKeepsTheMinimums(SyllableLanguage language, string part)
    {
        // 30 copies give more than 256 UTF-16 units: the heap path for every buffer.
        string word = string.Concat(Enumerable.Repeat(part, 30));
        int letters = new StringInfo(word).LengthInTextElements;
        Hyphenator hyphenator = Hyphenator.For(language);

        int[] breaks = hyphenator.Breaks(word);

        Assert.True(word.Length > 256);
        Assert.NotEmpty(breaks);
        Assert.Equal(breaks.Order().Distinct(), breaks);
        Assert.All(breaks, count => Assert.InRange(count, hyphenator.LeftMin, letters - hyphenator.RightMin));
        Assert.Equal(hyphenator.Breaks(part).Where(count => count < 6), breaks.Where(count => count < 6));
    }

    [Fact]
    public void Breaks_ManyWords_EveryBreakKeepsTheMinimumsOfItsLanguage()
    {
        string[] words =
        [
            "remarkable", "information", "a", "an", "and", "able", "table", "tables", "reader", "readers",
            "boterham", "opleiding", "eigenlijk", "ijs", "ijsje", "oma", "omaatje", "menu", "menuutje", "aa",
        ];

        foreach (SyllableLanguage language in new[] { SyllableLanguage.English, SyllableLanguage.Dutch })
        {
            Hyphenator hyphenator = Hyphenator.For(language);
            foreach (string word in words)
            {
                Assert.All(hyphenator.Breaks(word),
                    count => Assert.InRange(count, hyphenator.LeftMin, word.Length - hyphenator.RightMin));
            }
        }
    }

    // ---- FromTex: the parser ----

    private const string TestFile = """
        % title: Test patterns
        % hyphenmins:
        %     generation:
        %         left: 1
        %         right: 1
        %     typesetting:
        %         left: 2
        %         right: 2
        % changes:
        %     none
        % ==========================================
        \patterns{ % the comment after the brace is not a pattern
        a1b b1c
        c1k/k=k,1,1
        % 9x9 a commented pattern
        }
        \hyphenation{
        ab-cd-ef
        }
        """;

    [Fact]
    public void FromTex_TestFile_ReadsTheTypesettingMinimumsAndSkipsTheNonStandardPattern()
    {
        Hyphenator hyphenator = Hyphenator.FromTex(TestFile);

        Assert.Equal(2, hyphenator.LeftMin);
        Assert.Equal(2, hyphenator.RightMin);
        Assert.Equal(2, hyphenator.PatternCount);
        Assert.Equal(1, hyphenator.SkippedPatternCount);
        Assert.Equal(1, hyphenator.ExceptionCount);
    }

    [Theory]
    [InlineData("abcabc", new[] { 2, 4 })] // a1b and b1c give 1, 2, 4 and 5; the minimums keep 2 and 4
    [InlineData("abcdef", new[] { 2, 4 })] // the exception "ab-cd-ef"; the patterns alone give only 2
    [InlineData("abcdefg", new[] { 2 })] // not the exception word
    [InlineData("ckck", new int[0])] // the skipped pattern c1k/k=k,1,1 gives no break
    [InlineData("xyz9x9", new int[0])] // the commented pattern is not loaded
    public void FromTex_TestFile_FindsTheBreaksOfItsPatternsAndExceptions(string word, int[] expected)
    {
        Assert.Equal(expected, Hyphenator.FromTex(TestFile).Breaks(word));
    }

    [Fact]
    public void FromTex_CrLfLineEnds_GiveTheSameResult()
    {
        Hyphenator lf = Hyphenator.FromTex(TestFile.ReplaceLineEndings("\n"));
        Hyphenator crlf = Hyphenator.FromTex(TestFile.ReplaceLineEndings("\r\n"));

        Assert.Equal(lf.PatternCount, crlf.PatternCount);
        Assert.Equal(lf.LeftMin, crlf.LeftMin);
        Assert.Equal(lf.RightMin, crlf.RightMin);
        Assert.Equal(lf.Breaks("abcabc"), crlf.Breaks("abcabc"));
        Assert.Equal(lf.Breaks("abcdef"), crlf.Breaks("abcdef"));
    }

    [Fact]
    public void FromTex_TwoPatternsAtOneGap_TheHigherValueWins()
    {
        // b1c allows a break between b and c; 2ca forbids it where an "a" follows the "c".
        string source = TestFile.Replace("a1b b1c", "b1c 2ca", StringComparison.Ordinal);

        int[] breaks = Hyphenator.FromTex(source).Breaks("xbcaxbcx");

        Assert.Equal(new[] { 6 }, breaks);
    }

    [Fact]
    public void FromTex_WordEdgePattern_MatchesOnlyAtTheWordStart()
    {
        string source = TestFile.Replace("a1b b1c", ".ab1", StringComparison.Ordinal);
        Hyphenator hyphenator = Hyphenator.FromTex(source);

        Assert.Equal(new[] { 2 }, hyphenator.Breaks("abxxab"));
        Assert.Empty(hyphenator.Breaks("xxabxx"));
    }

    [Fact]
    public void FromTex_NoExceptionList_HasNoExceptions()
    {
        string source = TestFile[..(TestFile.IndexOf(@"\hyphenation", StringComparison.Ordinal))];

        Hyphenator hyphenator = Hyphenator.FromTex(source);

        Assert.Equal(0, hyphenator.ExceptionCount);
        Assert.Equal(new[] { 2 }, hyphenator.Breaks("abcdef"));
    }

    [Theory]
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 2\n%         right: 2\n\\hyphenation{ab-c}")] // no \patterns
    [InlineData("\\patterns{a1b}")] // no hyphenmins
    [InlineData("% hyphenmins:\n%     generation:\n%         left: 2\n%         right: 2\n\\patterns{a1b}")] // no typesetting
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 2\n\\patterns{a1b}")] // no right
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 0\n%         right: 2\n\\patterns{a1b}")]
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 2\n%         right: 2\n\\patterns{a1b 5}")] // no letters
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 2\n%         right: 2\n\\patterns a1b}")] // no brace
    [InlineData("% hyphenmins:\n%     typesetting:\n%         left: 2\n%         right: 2\n\\patterns{a1b")] // not closed
    public void FromTex_InvalidFile_ThrowsFormatException(string source)
    {
        Assert.Throws<FormatException>(() => Hyphenator.FromTex(source));
    }

    [Fact]
    public void FromTex_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => Hyphenator.FromTex(null!));
    }

    // ---- Helpers ----

    /// <summary>The word with a "-" at each break, for example "re-mark-able".</summary>
    private static string Hyphenate(SyllableLanguage language, string word)
    {
        int[] breaks = Hyphenator.For(language).Breaks(word);
        var result = new StringBuilder();
        int letter = 0;
        TextElementEnumerator elements = StringInfo.GetTextElementEnumerator(word);
        while (elements.MoveNext())
        {
            if (Array.IndexOf(breaks, letter) >= 0)
            {
                result.Append('-');
            }

            result.Append(elements.GetTextElement());
            letter++;
        }

        return result.ToString();
    }

    private static byte[] ReadEmbedded(string file)
    {
        using Stream stream = typeof(Hyphenator).Assembly.GetManifestResourceStream("TurboSkimmer.Bolding.Patterns." + file)
            ?? throw new InvalidOperationException($"{file} is not embedded.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] WithLfLineEnds(byte[] bytes)
    {
        var result = new List<byte>(bytes.Length);
        for (int index = 0; index < bytes.Length; index++)
        {
            if (bytes[index] == (byte)'\r' && index + 1 < bytes.Length && bytes[index + 1] == (byte)'\n')
            {
                continue;
            }

            result.Add(bytes[index]);
        }

        return [.. result];
    }
}

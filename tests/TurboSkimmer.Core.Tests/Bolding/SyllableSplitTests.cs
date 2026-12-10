using System.Globalization;
using System.Reflection;
using TurboSkimmer.Bolding;

namespace TurboSkimmer.Core.Tests.Bolding;

/// <summary>The R31 split rule: the bold part ends at the syllable break closest to the R10 count. The expected
/// values come from a second, independent implementation of the rule and of Liang's algorithm.</summary>
public sealed class SyllableSplitTests
{
    [Theory]
    // word, ratio, lead, bold, rest. The comment gives the breaks, the R10 count and the R10 result.
    [InlineData("remarkable", 0.5, "", "remark", "able")] // re-mark-able, 5: "remar"
    [InlineData("information", 0.3, "", "infor", "mation")] // in-for-ma-tion, 4: "info"
    [InlineData("information", 0.7, "", "informa", "tion")] // 8: "informat"
    [InlineData("understanding", 0.5, "", "under", "standing")] // un-der-stand-ing, 7: "underst"
    [InlineData("development", 0.5, "", "devel", "opment")] // de-vel-op-ment, 6: "develo"
    [InlineData("dictionary", 0.5, "", "dictio", "nary")] // dic-tio-nary, 5: "dicti"
    [InlineData("language", 0.5, "", "lan", "guage")] // lan-guage, 4: "lang"
    [InlineData("syllable", 0.5, "", "syl", "lable")] // syl-la-ble, 4: "syll"
    [InlineData("between", 0.5, "", "be", "tween")] // be-tween, 4: "betw"
    [InlineData("computer", 0.5, "", "com", "puter")] // com-puter, 4: "comp"
    [InlineData("algorithm", 0.5, "", "algo", "rithm")] // al-go-rithm, 5: "algor"
    [InlineData("associate", 0.5, "", "asso", "ciate")] // the exception as-so-ciate, 5: "assoc"
    [InlineData("table", 0.5, "", "ta", "ble")] // the exception ta-ble, 3: "tab"
    [InlineData("hyphenation", 0.5, "", "hyphen", "ation")] // hy-phen-ation, 6: the same as R10
    [InlineData("reading", 0.5, "", "read", "ing")] // read-ing, 4: the same as R10
    [InlineData("REMARKABLE", 0.5, "", "REMARK", "ABLE")]
    [InlineData("understand", 0.3, "", "un", "derstand")] // un-der-stand, 3: "und"
    public void Split_EnglishWord_EndsTheBoldPartAtTheClosestBreak(string word, double ratio, string lead, string bold, string rest)
    {
        AssertSplit(word, ratio, SyllableLanguage.English, lead, bold, rest);
    }

    [Theory]
    [InlineData("boterham", 0.5, "", "boter", "ham")] // bo-ter-ham, 4: "bote"
    [InlineData("ziekenhuis", 0.5, "", "zieken", "huis")] // zie-ken-huis, 5: "zieke"
    [InlineData("fietsenstalling", 0.5, "", "fietsen", "stalling")] // fiet-sen-stal-ling, 8: "fietsens"
    [InlineData("aardappel", 0.5, "", "aard", "appel")] // aard-ap-pel, 5: "aarda"
    [InlineData("woordenboek", 0.5, "", "woorden", "boek")] // woor-den-boek, 6: "woorde"
    [InlineData("kinderen", 0.5, "", "kin", "deren")] // kin-de-ren, 4: "kind"
    [InlineData("belangrijk", 0.5, "", "belang", "rijk")] // be-lang-rijk, 5: "belan"
    [InlineData("lezen", 0.5, "", "le", "zen")] // le-zen, 3: "lez"
    [InlineData("meestal", 0.5, "", "meest", "al")] // the exception meest-al, 4: "mees"
    [InlineData("spiegelei", 0.5, "", "spie", "gelei")] // the exception spie-gel-ei, 5: "spieg"
    [InlineData("opleiding", 0.5, "", "oplei", "ding")] // op-lei-ding, 5: the same as R10
    [InlineData("ontwikkeling", 0.5, "", "ontwik", "keling")] // ont-wik-ke-ling, 6: the same as R10
    [InlineData("coördinatie", 0.5, "", "coördi", "natie")] // co-ör-di-na-tie, 6: the same as R10
    [InlineData("OPLEIDING", 0.5, "", "OPLEI", "DING")]
    [InlineData("auto's", 0.5, "", "au", "to's")] // the run is "auto" (au-to); 5 letters, 3: "aut"
    public void Split_DutchWord_EndsTheBoldPartAtTheClosestBreak(string word, double ratio, string lead, string bold, string rest)
    {
        AssertSplit(word, ratio, SyllableLanguage.Dutch, lead, bold, rest);
    }

    [Theory]
    // Two breaks at the same distance from the R10 count: the earlier break wins.
    [InlineData("information", 0.5, SyllableLanguage.English, "infor", "mation")] // breaks 2, 5, 7; count 6
    [InlineData("beautiful", 0.5, SyllableLanguage.English, "beau", "tiful")] // breaks 4, 6; count 5
    [InlineData("fietsenstalling", 0.6, SyllableLanguage.Dutch, "fietsen", "stalling")] // breaks 4, 7, 11; count 9
    public void Split_TwoBreaksEquallyClose_UsesTheEarlierBreak(string word, double ratio, SyllableLanguage language, string bold, string rest)
    {
        AssertSplit(word, ratio, language, string.Empty, bold, rest);
    }

    [Theory]
    // No break in the first run of letters: the R10 result.
    [InlineData("through", SyllableLanguage.English)]
    [InlineData("present", SyllableLanguage.English)] // the exception list has "present" without a break
    [InlineData("reader", SyllableLanguage.English)] // read-er breaks the right minimum
    [InlineData("the", SyllableLanguage.English)]
    [InlineData("word", SyllableLanguage.English)]
    [InlineData("well-known", SyllableLanguage.English)] // the run "well" has no break
    [InlineData("e-mail", SyllableLanguage.English)] // the run "e" has no break
    [InlineData("taal", SyllableLanguage.Dutch)]
    [InlineData("huis", SyllableLanguage.Dutch)]
    [InlineData("e-mail", SyllableLanguage.Dutch)]
    [InlineData("日本語の文章です", SyllableLanguage.English)]
    [InlineData("\U0001D400\U0001D401\U0001D402\U0001D403\U0001D404", SyllableLanguage.Dutch)]
    public void Split_NoBreakInTheFirstRun_GivesTheR10Result(string word, SyllableLanguage language)
    {
        foreach (double ratio in new[] { 0.1, 0.3, 0.5, 0.7, 0.9 })
        {
            Assert.Equal(BoldSplitter.Split(word, ratio), BoldSplitter.Split(word, ratio, language));
        }
    }

    [Theory]
    [InlineData("(remarkable),", SyllableLanguage.English, "(", "remark", "able),")]
    [InlineData("#information", SyllableLanguage.English, "#", "infor", "mation")]
    [InlineData("“boterham”", SyllableLanguage.Dutch, "“", "boter", "ham”")]
    [InlineData("3opleiding", SyllableLanguage.Dutch, "3", "oplei", "ding")]
    [InlineData("...ziekenhuis!", SyllableLanguage.Dutch, "...", "zieken", "huis!")]
    public void Split_LeadingPunctuationAndDigits_StayNormal(string word, SyllableLanguage language, string lead, string bold, string rest)
    {
        AssertSplit(word, 0.5, language, lead, bold, rest);
    }

    [Theory]
    // Only the breaks of the first run count, but the R10 count uses every letter of the word.
    [InlineData("information-rich", SyllableLanguage.English, "informa", "tion-rich")] // 15 letters: 8
    [InlineData("boterham-feest", SyllableLanguage.Dutch, "boter", "ham-feest")] // 13 letters: 7, breaks 2, 5
    public void Split_HyphenatedWord_UsesTheBreaksOfTheFirstRun(string word, SyllableLanguage language, string bold, string rest)
    {
        AssertSplit(word, 0.5, language, string.Empty, bold, rest);
    }

    [Theory]
    [InlineData("remarkable", 0.1, SyllableLanguage.English, "re", "markable")] // count 1: break 2 (R10: "r")
    [InlineData("remarkable", 0.9, SyllableLanguage.English, "remark", "able")] // count 9: break 6 (R10: "remarkabl")
    [InlineData("ontwikkeling", 0.1, SyllableLanguage.Dutch, "ont", "wikkeling")] // count 2: break 3
    [InlineData("ontwikkeling", 0.9, SyllableLanguage.Dutch, "ontwikke", "ling")] // count 11: break 8
    public void Split_RatioAtTheLimits_UsesTheClosestBreak(string word, double ratio, SyllableLanguage language, string bold, string rest)
    {
        AssertSplit(word, ratio, language, string.Empty, bold, rest);
    }

    [Theory]
    [InlineData("reu\u0308nie", "reu\u0308", "nie")] // re-ü-nie with a combining diaeresis; count 3: break 3
    [InlineData("coo\u0308rdinatie", "coo\u0308rdi", "natie")] // co-ör-di-na-tie; count 6: break 6
    [InlineData("zeee\u0308n", "zee", "e\u0308n")] // zee-ën; count 3: break 3, before the "ë"
    public void Split_DecomposedAccents_NeverCutsATextElement(string word, string bold, string rest)
    {
        AssertSplit(word, 0.5, SyllableLanguage.Dutch, string.Empty, bold, rest);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(0.5)]
    [InlineData(0.8)]
    public void Split_EveryExistingR10Case_WithNoneEqualsR10(double ratio)
    {
        foreach ((string word, double caseRatio) in ExistingR10Cases())
        {
            Assert.Equal(BoldSplitter.Split(word, caseRatio), BoldSplitter.Split(word, caseRatio, SyllableLanguage.None));
            Assert.Equal(BoldSplitter.Split(word, ratio), BoldSplitter.Split(word, ratio, SyllableLanguage.None));
        }
    }

    [Theory]
    [InlineData(SyllableLanguage.English)]
    [InlineData(SyllableLanguage.Dutch)]
    public void Split_EveryExistingR10Case_WithALanguageKeepsTheLeadAndWholeTextElements(SyllableLanguage language)
    {
        foreach ((string word, double ratio) in ExistingR10Cases())
        {
            WordSplit r10 = BoldSplitter.Split(word, ratio);
            WordSplit split = BoldSplitter.Split(word, ratio, language);

            Assert.Equal(word, split.Lead + split.Bold + split.Rest);
            Assert.Equal(r10.Lead, split.Lead);
            Assert.Equal(r10.HasLetters, split.HasLetters);
            Assert.True(IsTextElementBoundary(word, split.Lead.Length + split.Bold.Length), word);
        }
    }

    [Fact]
    public void ExistingR10Cases_AreFoundInTheR10Tests()
    {
        // The reflection must find the InlineData rows of BoldSplitterTests, or the None test proves nothing.
        Assert.True(ExistingR10Cases().Count >= 30);
    }

    [Fact]
    public void Split_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => BoldSplitter.Split(null!, 0.5, SyllableLanguage.English));
        Assert.Throws<ArgumentNullException>(() => BoldSplitter.Split(null!, 0.5, SyllableLanguage.None));
        Assert.Throws<ArgumentOutOfRangeException>("ratio", () => BoldSplitter.Split("hello", 0.95, SyllableLanguage.Dutch));
        Assert.Throws<ArgumentOutOfRangeException>("ratio", () => BoldSplitter.Split("hello", double.NaN, SyllableLanguage.None));
        Assert.Throws<ArgumentOutOfRangeException>("language", () => BoldSplitter.Split("hello", 0.5, (SyllableLanguage)7));
    }

    [Fact]
    public void Split_LongWord_UsesTheHeapBufferAndStillEndsAtABreak()
    {
        // More than 256 UTF-16 units in the first run: the break buffer is an array, not the stack.
        string word = string.Concat(Enumerable.Repeat("information", 30));

        WordSplit split = BoldSplitter.Split(word, 0.5, SyllableLanguage.English);

        int[] breaks = Hyphenator.For(SyllableLanguage.English).Breaks(word);
        Assert.Contains(split.Bold.Length, breaks);
        Assert.InRange(split.Bold.Length, 160, 170); // 330 letters × 0.5 = 165
    }

    private static void AssertSplit(string word, double ratio, SyllableLanguage language, string lead, string bold, string rest)
    {
        WordSplit split = BoldSplitter.Split(word, ratio, language);

        Assert.Equal(lead, split.Lead);
        Assert.Equal(bold, split.Bold);
        Assert.Equal(rest, split.Rest);
    }

    private static bool IsTextElementBoundary(string word, int index)
    {
        int position = 0;
        while (position < index)
        {
            position += StringInfo.GetNextTextElementLength(word, position);
        }

        return position == index;
    }

    /// <summary>The word and ratio of every InlineData row of the R10 theory in <see cref="BoldSplitterTests"/>.
    /// Reading them by reflection keeps this test complete when someone adds an R10 case.</summary>
    private static List<(string Word, double Ratio)> ExistingR10Cases()
    {
        MethodInfo theory = typeof(BoldSplitterTests).GetMethod(nameof(BoldSplitterTests.Split_Word_FollowsTheBoldingRule))
            ?? throw new InvalidOperationException("The R10 theory was renamed.");
        return
        [
            .. theory.GetCustomAttributes<InlineDataAttribute>()
                .SelectMany(attribute => attribute.GetData(theory))
                .Select(row => ((string)row[0], (double)row[1])),
        ];
    }
}

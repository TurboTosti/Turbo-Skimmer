using TurboSkimmer.Bolding;

namespace TurboSkimmer.Core.Tests.Bolding;

public sealed class BoldSplitterTests
{
    [Theory]
    // The examples from the task.
    [InlineData("a", 0.5, "", "a", "")]
    [InlineData("the", 0.5, "", "t", "he")]
    [InlineData("word", 0.5, "", "wo", "rd")]
    [InlineData("reading", 0.5, "", "read", "ing")]
    [InlineData("(hello),", 0.5, "(", "hel", "lo),")]
    [InlineData("2024", 0.5, "2024", "", "")]
    [InlineData("3D", 0.5, "3", "D", "")]
    [InlineData("don't", 0.5, "", "do", "n't")]
    [InlineData("e-mail", 0.4, "", "e-m", "ail")] // 5 letters × 0.4 = 2: the hyphen is inside the bold part
    [InlineData("e-mail", 0.5, "", "e-ma", "il")] // 5 letters × 0.5 = 2.5 → 3
    [InlineData("Ärger", 0.5, "", "Ärg", "er")] // Ärger with a precomposed Ä
    [InlineData("Ärger", 0.5, "", "Ärg", "er")] // Ärger with a combining diaeresis
    [InlineData("naïve", 0.5, "", "naï", "ve")] // naïve: the diaeresis stays with its i
    [InlineData("understand", 0.3, "", "und", "erstand")] // 10 × 0.3 = 3.0000000000000004 → 3
    // More rules and edges.
    [InlineData("", 0.5, "", "", "")]
    [InlineData("...", 0.5, "...", "", "")]
    [InlineData("“Hello”", 0.5, "“", "Hel", "lo”")]
    [InlineData("12th", 0.5, "12", "t", "h")]
    [InlineData("#hashtag", 0.5, "#", "hash", "tag")]
    [InlineData("abc123def", 0.5, "", "abc", "123def")]
    [InlineData("a1b2c3d4e5", 0.5, "", "a1b2c", "3d4e5")]
    [InlineData("hello", 0.1, "", "h", "ello")]
    [InlineData("hello!", 0.9, "", "hello", "!")]
    [InlineData("I", 0.9, "", "I", "")]
    [InlineData("ab", 0.9, "", "a", "b")]
    [InlineData("Straße", 0.5, "", "Str", "aße")]
    [InlineData("日本語", 0.5, "", "日", "本語")] // 日本語: 3 letters → 1
    [InlineData("\U0001F44Dok", 0.5, "\U0001F44D", "o", "k")] // an emoji is not a letter
    [InlineData("\U0001D400\U0001D401\U0001D402\U0001D403", 0.5, "", "\U0001D400\U0001D401", "\U0001D402\U0001D403")] // 4 surrogate-pair letters
    [InlineData("\U00010437\U00010438\U00010439\U0001043A\U0001043B", 0.5, "", "\U00010437\U00010438\U00010439", "\U0001043A\U0001043B")] // Deseret
    public void Split_Word_FollowsTheBoldingRule(string word, double ratio, string lead, string bold, string rest)
    {
        WordSplit split = BoldSplitter.Split(word, ratio);

        Assert.Equal(lead, split.Lead);
        Assert.Equal(bold, split.Bold);
        Assert.Equal(rest, split.Rest);
        Assert.Equal(word, split.Lead + split.Bold + split.Rest);
        Assert.Equal(bold.Length > 0, split.HasLetters);
    }

    [Fact]
    public void Split_LoneSurrogateBeforeLetters_IsPartOfTheLead()
    {
        string word = "\uD800abc";

        WordSplit split = BoldSplitter.Split(word, 0.5);

        Assert.Equal("\uD800", split.Lead);
        Assert.Equal("a", split.Bold);
        Assert.Equal("bc", split.Rest);
    }

    [Theory]
    [InlineData(0, 0.5, 0)]
    [InlineData(1, 0.5, 1)]
    [InlineData(2, 0.9, 1)]
    [InlineData(3, 0.1, 1)]
    [InlineData(3, 0.9, 1)]
    [InlineData(4, 0.1, 2)]
    [InlineData(4, 0.9, 2)]
    [InlineData(5, 0.5, 3)]
    [InlineData(5, 0.1, 1)]
    [InlineData(6, 0.5, 3)]
    [InlineData(7, 0.5, 4)]
    [InlineData(10, 0.3, 3)]
    [InlineData(10, 0.7, 7)]
    [InlineData(10, 0.1, 1)]
    [InlineData(10, 0.9, 9)]
    [InlineData(20, 0.35, 7)]
    [InlineData(100, 0.33, 33)]
    public void BoldLetterCount_LettersAndRatio_FollowsRule(int letters, double ratio, int expected)
    {
        Assert.Equal(expected, BoldSplitter.BoldLetterCount(letters, ratio));
    }

    [Fact]
    public void BoldLetterCount_AllTwoDecimalRatios_MatchesExactDecimalCeiling()
    {
        // Floating point gives 3.0000000000000004 for 10 × 0.3. Decimal arithmetic is exact for these ratios.
        for (int hundredths = 10; hundredths <= 90; hundredths++)
        {
            decimal exact = hundredths / 100m;
            for (int letters = 5; letters <= 60; letters++)
            {
                int expected = (int)decimal.Ceiling(letters * exact);
                Assert.True(expected == BoldSplitter.BoldLetterCount(letters, (double)exact),
                    $"{letters} letters × {exact}: expected {expected}.");
            }
        }
    }

    [Theory]
    [InlineData(0.09)]
    [InlineData(0.91)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void Split_RatioOutsideRange_Throws(double ratio)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BoldSplitter.Split("hello", ratio));
        Assert.Throws<ArgumentOutOfRangeException>(() => BoldSplitter.BoldLetterCount(5, ratio));
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.9)]
    public void Split_RatioAtLimit_IsAccepted(double ratio)
    {
        Assert.True(BoldSplitter.Split("reading", ratio).HasLetters);
    }

    [Fact]
    public void Split_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => BoldSplitter.Split(null!, 0.5));
        Assert.Throws<ArgumentOutOfRangeException>(() => BoldSplitter.BoldLetterCount(-1, 0.5));
    }

    [Fact]
    public void WordSplitToString_Always_HidesTheWord()
    {
        WordSplit split = BoldSplitter.Split("Password", 0.5);

        Assert.DoesNotContain("Pass", split.ToString(), StringComparison.Ordinal);
        Assert.Contains("Bold = 4 chars", split.ToString(), StringComparison.Ordinal);
    }
}

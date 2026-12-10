using System.Diagnostics;
using System.Globalization;
using System.Text;
using TurboSkimmer.Bolding;
using TurboSkimmer.Core.Tests.Imaging;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Bolding;

[Collection(TimingCollection.Name)]
public sealed class SyllableSplitPerformanceTests(ITestOutputHelper output)
{
    private const int WordCount = 5000;

    /// <summary>The limit of the task (T27): 5000 words in under 200 ms.</summary>
    private const double LimitMs = 200;

    /// <summary>Real English and Dutch words of 1 to 21 letters, some with punctuation, accents or a hyphen.</summary>
    private static readonly string[] Vocabulary =
    [
        "a", "I", "an", "the", "of", "and", "word", "text", "read", "(fast)", "e-mail", "2026", "don't", "naïve",
        "reading", "remarkable", "information,", "understanding", "development", "dictionary", "hyphenation.",
        "beautiful", "language", "between", "computer", "algorithm", "table", "present", "through", "well-known",
        "de", "het", "een", "taal", "huis", "kopje", "lezen", "boterham", "opleiding", "ziekenhuis", "“woordenboek”",
        "fietsenstalling", "aardappel", "universiteit", "ontwikkeling", "eigenlijk", "belangrijk", "coördinatie",
        "beëindigen", "zeeën", "auto's", "meestal", "spiegelei", "Rijksoverheid", "INFORMATION", "Ontwikkeling",
        "internationalization", "arbeidsongeschiktheidsverzekering", "verantwoordelijkheid",
    ];

    [Theory]
    [InlineData(SyllableLanguage.English)]
    [InlineData(SyllableLanguage.Dutch)]
    public void Split_5000MixedWords_TakesUnder200Ms(SyllableLanguage language)
    {
        string[] words = MixedWords(WordCount);
        string source = ReadEmbedded(language == SyllableLanguage.English ? "hyph-en-us.tex" : "hyph-nl.tex");

        long start = Stopwatch.GetTimestamp();
        Hyphenator parsed = Hyphenator.FromTex(source);
        double parseMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        start = Stopwatch.GetTimestamp();
        Hyphenator.For(language);
        double loadMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;

        double firstMs = Measure(words, language, out int bold);
        double[] runs = [.. Enumerable.Range(0, 5).Select(_ => Measure(words, language, out _))];
        Array.Sort(runs);
        double medianMs = runs[runs.Length / 2];
        double[] r10Runs = [.. Enumerable.Range(0, 5).Select(_ => Measure(words, SyllableLanguage.None, out _))];
        Array.Sort(r10Runs);

        string report = string.Create(CultureInfo.InvariantCulture,
            $"TIMING Syllable split {language}: {WordCount} words ({words.Sum(word => word.Length)} chars): " +
            $"first run {firstMs:F1} ms, best {runs[0]:F1} ms, median {medianMs:F1} ms (limit {LimitMs} ms); " +
            $"R10 only: median {r10Runs[r10Runs.Length / 2]:F1} ms; pattern parse {parseMs:F1} ms " +
            $"({parsed.PatternCount} patterns, {parsed.ExceptionCount} exceptions, {parsed.SkippedPatternCount} skipped); " +
            $"For() {loadMs:F1} ms (the patterns may be loaded already by another test)");
        output.WriteLine(report);
        Console.WriteLine(report);

        Assert.True(bold > WordCount, report); // the words were really split
        Assert.True(firstMs < LimitMs, report);
        Assert.True(parseMs + firstMs < LimitMs, report);
    }

    private static double Measure(string[] words, SyllableLanguage language, out int boldChars)
    {
        boldChars = 0;
        long start = Stopwatch.GetTimestamp();
        foreach (string word in words)
        {
            boldChars += BoldSplitter.Split(word, BoldSplitter.DefaultRatio, language).Bold.Length;
        }

        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>Words of mixed length: a word from the list, or two or three of them joined (up to about 90
    /// letters). The seed is fixed, so each run has the same words.</summary>
    private static string[] MixedWords(int count)
    {
        var random = new Random(27);
        var words = new string[count];
        for (int index = 0; index < count; index++)
        {
            int parts = random.Next(10) switch { < 7 => 1, < 9 => 2, _ => 3 };
            var word = new StringBuilder();
            for (int part = 0; part < parts; part++)
            {
                word.Append(Vocabulary[random.Next(Vocabulary.Length)]);
            }

            words[index] = word.ToString();
        }

        return words;
    }

    private static string ReadEmbedded(string file)
    {
        using Stream stream = typeof(Hyphenator).Assembly.GetManifestResourceStream("TurboSkimmer.Bolding.Patterns." + file)
            ?? throw new InvalidOperationException($"{file} is not embedded.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}

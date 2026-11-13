using System.Diagnostics;
using System.Globalization;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Imaging;

/// <summary>Tests that measure time run alone, so other tests do not slow them down.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingCollection
{
    /// <summary>The collection name.</summary>
    public const string Name = "Timing";
}

[Collection(TimingCollection.Name)]
public sealed class ColorSamplerPerformanceTests(ITestOutputHelper output)
{
    private const int Width = 2560;
    private const int Height = 1440;
    private const int WordCount = 1500;
    private const double TargetMs = 50;

    /// <summary>The limit for the test. Generous, so a busy machine does not fail; the target is 50 ms.</summary>
    private const double LimitMs = 500;

    [Fact]
    public void Sample_1500WordsOn1440p_IsFastAndCorrect()
    {
        (PixelBuffer buffer, List<(PixelRect Box, Rgb Bg, Rgb Fg)> words) = BuildPage();
        var results = new WordColors[words.Count];

        double firstMs = Measure(buffer, words, results);
        double[] runs = [.. Enumerable.Range(0, 5).Select(_ => Measure(buffer, words, results))];
        Array.Sort(runs);
        double medianMs = runs[runs.Length / 2];

        string report = string.Create(CultureInfo.InvariantCulture,
            $"TIMING ColorSampler: {words.Count} word boxes on {Width}x{Height}: first run {firstMs:F1} ms, " +
            $"best {runs[0]:F1} ms, median {medianMs:F1} ms (target < {TargetMs} ms, test limit {LimitMs} ms)");
        output.WriteLine(report);
        Console.WriteLine(report);

        for (int i = 0; i < words.Count; i++)
        {
            Assert.Equal(words[i].Bg, results[i].Background);
            ColorAssert.Near(words[i].Fg, results[i].Foreground, 10);
        }

        Assert.True(medianMs < LimitMs, report);
    }

    private static double Measure(PixelBuffer buffer, List<(PixelRect Box, Rgb Bg, Rgb Fg)> words, WordColors[] results)
    {
        long start = Stopwatch.GetTimestamp();
        for (int i = 0; i < words.Count; i++)
        {
            results[i] = ColorSampler.Sample(buffer, words[i].Box);
        }

        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>A light top half with dark text and a dark bottom half with light text: 48 rows of 32 words.</summary>
    private static (PixelBuffer, List<(PixelRect, Rgb, Rgb)>) BuildPage()
    {
        var light = new Rgb(250, 250, 250);
        var dark = new Rgb(30, 30, 30);
        PixelBuffer buffer = TestImages.WithRects(Width, Height, light, (new PixelRect(0, Height / 2, Width, Height / 2), dark));
        var words = new List<(PixelRect, Rgb, Rgb)>(WordCount);
        for (int row = 0; row < 48 && words.Count < WordCount; row++)
        {
            double y = 4.25 + (row * 30);
            bool isDark = y >= Height / 2;
            Rgb bg = isDark ? dark : light;
            Rgb fg = isDark ? new Rgb(220, 220, 210) : new Rgb(20, 20, 30);
            for (int column = 0; column < 32 && words.Count < WordCount; column++)
            {
                string text = (row + column) % 2 == 0 ? "TEXT" : "WORD";
                PixelRect box = TestImages.DrawText(buffer, 6.5 + (column * 80), y, 2.5, text, fg);
                words.Add((box, bg, fg));
            }
        }

        return (buffer, words);
    }
}

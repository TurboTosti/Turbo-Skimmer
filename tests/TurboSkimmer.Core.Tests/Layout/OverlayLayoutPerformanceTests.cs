using System.Diagnostics;
using System.Globalization;
using TurboSkimmer.Core.Tests.Imaging;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using Xunit.Abstractions;

namespace TurboSkimmer.Core.Tests.Layout;

[Collection(TimingCollection.Name)]
public sealed class OverlayLayoutPerformanceTests(ITestOutputHelper output)
{
    private const int Width = 2560;
    private const int Height = 1440;
    private const int WordCount = 1500;
    private const int LineCount = 48;
    private const double FontPx = 18;
    private const double TargetMs = 30;

    /// <summary>The limit for the test. Generous, so a busy machine does not fail; the target is 30 ms.</summary>
    private const double LimitMs = 300;

    private static readonly string[] Words =
        ["The", "quick", "brown", "fox", "jumps", "over", "the", "lazy", "dog", "while", "reading", "words", "(fast)", "e-mail", "2026"];

    private static readonly Rgb Light = new(250, 250, 250);
    private static readonly Rgb Dark = new(30, 30, 30);

    [Fact]
    public void Build_1500WordsOn1440p_IsFastAndCorrect()
    {
        (OcrPage page, PixelBuffer pixels) = BuildPage();
        Assert.Equal(WordCount, page.WordCount);
        var measurer = new FakeTextMeasurer();

        long start = Stopwatch.GetTimestamp();
        OverlayScene scene = OverlayLayout.Build(page, pixels, LayoutOptions.Default, measurer);
        double firstMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        double[] runs = [.. Enumerable.Range(0, 5).Select(_ => Measure(page, pixels))];
        Array.Sort(runs);
        double medianMs = runs[runs.Length / 2];

        string report = string.Create(CultureInfo.InvariantCulture,
            $"TIMING OverlayLayout: {WordCount} words ({scene.Words.Count} redrawn) in {LineCount} lines on " +
            $"{Width}x{Height}: first run {firstMs:F1} ms, best {runs[0]:F1} ms, median {medianMs:F1} ms " +
            $"(target < {TargetMs} ms, test limit {LimitMs} ms); {measurer.Calls} measurer calls");
        output.WriteLine(report);
        Console.WriteLine(report);

        // "2026" has no letters: 100 of the 1500 words are not redrawn, and it is not measured.
        Assert.Equal(WordCount - (WordCount / Words.Length), scene.Words.Count);
        Assert.Equal(LineCount, scene.TextLines.Count);
        Assert.Equal(Words.Length - 1, measurer.Calls);
        Assert.All(scene.Words, word =>
        {
            Assert.True(Math.Abs(word.FontSizePx - FontPx) <= 1.5, $"{word.FontSizePx}");
            bool dark = word.Box.Y >= Height / 2;
            Assert.Equal(dark ? Dark : Light, word.Background);
        });
        Assert.True(medianMs < LimitMs, report);
    }

    private static double Measure(OcrPage page, PixelBuffer pixels)
    {
        var measurer = new FakeTextMeasurer();
        long start = Stopwatch.GetTimestamp();
        OverlayLayout.Build(page, pixels, LayoutOptions.Default, measurer);
        return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
    }

    /// <summary>A light top half with dark text and a dark bottom half with light text: 48 lines of about 31 words.</summary>
    private static (OcrPage, PixelBuffer) BuildPage()
    {
        var page = new LayoutPage(Light).Fill(new PixelRect(0, Height / 2, Width, Height / 2), Dark);
        int placed = 0;
        for (int line = 0; line < LineCount; line++)
        {
            double baseline = 20.5 + (line * 30);
            Rgb ink = baseline >= Height / 2 ? new Rgb(220, 220, 210) : new Rgb(20, 20, 30);
            int count = (WordCount - placed) / (LineCount - line);
            string[] texts = [.. Enumerable.Range(placed, count).Select(i => Words[i % Words.Length])];
            page.Line(texts, 6.3 + (line % 7), baseline, FontPx, ink);
            placed += count;
        }

        return page.Build(Width, Height);
    }
}

using System.Diagnostics;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Ocr;

/// <summary>Windows OCR on synthetic pages: no window and no screen capture. Needs an installed OCR language.</summary>
[Collection(OcrCollection.Name)]
public sealed class OcrServiceTests(ITestOutputHelper output)
{
    private const int MaxEdgeDistance = 3;

    [Theory]
    [InlineData(SyntheticTheme.Light, 16)]
    [InlineData(SyntheticTheme.Light, 24)]
    [InlineData(SyntheticTheme.Dark, 16)]
    [InlineData(SyntheticTheme.Dark, 24)]
    public async Task RecognizeAsync_SyntheticPage_Finds95PercentExactWithBoxesWithin3Px(SyntheticTheme theme, double size)
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(1600, 900) { Theme = theme, FontSizePx = size, Seed = 7 });
        var service = new OcrService();

        OcrPage result = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);

        List<WordMatch> matches = WordMatcher.Match(page.Words, result);
        int exact = matches.Count(match => match.ExactText);
        int good = matches.Count(match => match.ExactText && match.EdgeDistance <= MaxEdgeDistance);
        output.WriteLine($"{theme} {size} px: {page.Words.Count} words, {exact} exact text, {good} exact and within {MaxEdgeDistance} px " +
            $"({100.0 * good / page.Words.Count:F1}%). Found minus ink: {WordMatcher.EdgeStatistics(matches)}");
        Assert.True(page.Words.Count > 300, "The page has too few words for a useful test.");
        Assert.True(good >= 0.95 * page.Words.Count, $"Only {good} of {page.Words.Count} words are exact and within {MaxEdgeDistance} px.");
    }

    [Fact]
    public async Task RecognizeAsync_PageForcedIntoTwoTiles_FindsEachSeamWordExactlyOnce()
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(3000, 1400) { FontSizePx = 24, Seed = 11 });
        var service = new OcrService(maxTileDimension: 2000, tileOverlap: OcrService.DefaultTileOverlap);
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(3000, 1400, 2000, OcrService.DefaultTileOverlap);
        Assert.Equal(2, tiles.Count);
        int seam = tiles[0].Core.Right;
        // Every word in the overlap of the two tiles: both tiles read it.
        SyntheticWord[] seamWords = [.. page.Words.Where(word => word.InkBox.Right > tiles[1].Rect.X && word.InkBox.X < tiles[0].Rect.Right)];
        SyntheticWord[] acrossSeam = [.. seamWords.Where(word => word.InkBox.X <= seam && word.InkBox.Right > seam)];

        OcrPage result = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);

        int[] copies = [.. seamWords.Select(word => WordMatcher.CountCopies(word, result, MaxEdgeDistance))];
        output.WriteLine($"Tiles {tiles[0].Rect} and {tiles[1].Rect}, Core edge x = {seam}. {seamWords.Length} words in the overlap, " +
            $"{acrossSeam.Length} across the Core edge. Found once: {copies.Count(c => c == 1)}, twice or more: " +
            $"{copies.Count(c => c > 1)}, not found: {copies.Count(c => c == 0)}.");
        Assert.True(acrossSeam.Length >= 20, "Too few words cross the Core edge for a useful test.");
        Assert.All(copies, count => Assert.Equal(1, count));
    }

    [Fact]
    public async Task RecognizeAsync_Dense1440pPageAfterWarmUp_TakesUnder1500Ms()
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 });
        var service = new OcrService();
        await service.WarmUpAsync(OcrService.AutoLanguage);

        var times = new List<double>();
        OcrPage? result = null;
        for (int run = 0; run < 3; run++)
        {
            var stopwatch = Stopwatch.StartNew();
            result = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);
            times.Add(stopwatch.Elapsed.TotalMilliseconds);
        }

        output.WriteLine($"OCR of a dense 2560x1440 page ({page.Words.Count} words, {result!.WordCount} found) after warm-up: " +
            $"{string.Join(", ", times.Select(ms => $"{ms:F0} ms"))}.");
        Assert.True(result.WordCount >= 0.95 * page.Words.Count);
        Assert.True(times[0] < 1500, $"The first OCR after warm-up took {times[0]:F0} ms.");
        Assert.True(times.Max() < 1500, $"An OCR run took {times.Max():F0} ms.");
    }

    [Fact]
    public async Task RecognizeAsync_ConcurrentCalls_AllSucceedWithTheSameResult()
    {
        // One engine fails a second call while one runs; the service must queue them.
        SyntheticPageResult page = Render(new SyntheticPageOptions(800, 300) { Seed = 5 });
        var service = new OcrService();
        OcrPage alone = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);

        OcrPage[] together = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => Task.Run(() => service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage))));

        Assert.True(alone.WordCount > 20);
        Assert.All(together, result => Assert.Equal(alone, result));
    }

    [Fact]
    public async Task RecognizeAsync_CancelledWhileRunning_ThrowsAndTheNextCallWorks()
    {
        SyntheticPageResult big = Render(new SyntheticPageOptions(2560, 1440) { Seed = 9 });
        SyntheticPageResult small = Render(new SyntheticPageOptions(600, 200) { Seed = 9 });
        var service = new OcrService();
        await service.WarmUpAsync(OcrService.AutoLanguage);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RecognizeAsync(big.Pixels, OcrService.AutoLanguage, cancellation.Token));
        OcrPage next = await service.RecognizeAsync(small.Pixels, OcrService.AutoLanguage);

        Assert.True(next.WordCount > 10);
    }

    [Fact]
    public async Task RecognizeAsync_AlreadyCancelled_ThrowsWithoutReading()
    {
        var service = new OcrService();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RecognizeAsync(new PixelBuffer(10, 10), null, cancellation.Token));
    }

    [Fact]
    public async Task RecognizeAsync_BufferWithRowPadding_GivesTheSameWords()
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(700, 250) { Seed = 21 });
        PixelBuffer padded = WithRowPadding(page.Pixels, extraBytes: 36);
        var service = new OcrService();

        OcrPage packedResult = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);
        OcrPage paddedResult = await service.RecognizeAsync(padded, OcrService.AutoLanguage);

        Assert.True(packedResult.WordCount > 20);
        Assert.Equal(packedResult, paddedResult);
    }

    [Fact]
    public void GetLanguages_ListsInstalledLanguagesWithTagAndName()
    {
        IReadOnlyList<OcrLanguageOption> languages = new OcrService().GetLanguages();

        output.WriteLine(string.Join(", ", languages.Select(language => $"{language.Tag} ({language.DisplayName})")));
        Assert.NotEmpty(languages);
        Assert.All(languages, language =>
        {
            Assert.False(string.IsNullOrWhiteSpace(language.Tag));
            Assert.False(string.IsNullOrWhiteSpace(language.DisplayName));
        });
    }

    [Fact]
    public async Task RecognizeAsync_InstalledLanguageTag_Works()
    {
        string tag = new OcrService().GetLanguages()[0].Tag;
        SyntheticPageResult page = Render(new SyntheticPageOptions(500, 120) { Seed = 2 });

        OcrPage result = await new OcrService().RecognizeAsync(page.Pixels, tag);

        Assert.True(result.WordCount > 5);
    }

    /// <summary>T28 (R31): for "auto", the page has the tag of the language that Windows chose, not "auto". The
    /// settings window gets the same language from <see cref="OcrService.GetAutoLanguage"/> of the same service.</summary>
    [Fact]
    public async Task RecognizeAsync_AutoLanguage_PageHasTheTagOfTheLanguageThatWindowsChose()
    {
        var service = new OcrService();
        SyntheticPageResult page = Render(new SyntheticPageOptions(500, 120) { Seed = 2 });

        OcrPage result = await service.RecognizeAsync(page.Pixels, OcrService.AutoLanguage);

        OcrLanguageOption? auto = service.GetAutoLanguage();
        output.WriteLine($"auto reads {auto?.Tag} ({auto?.DisplayName}); the page has {result.LanguageTag}.");
        Assert.NotNull(auto);
        Assert.Equal(auto.Tag, result.LanguageTag);
        Assert.NotEqual(OcrService.AutoLanguage, result.LanguageTag, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(service.GetLanguages(), language => language.Tag == auto.Tag && language.DisplayName == auto.DisplayName);
        Assert.True(result.WordCount > 5);
    }

    /// <summary>T28 (R31): a fixed OCR language gives the page its own tag, for every installed language.</summary>
    [Fact]
    public async Task RecognizeAsync_EachInstalledLanguage_PageHasThatTag()
    {
        var service = new OcrService();
        SyntheticPageResult page = Render(new SyntheticPageOptions(500, 120) { Seed = 2 });

        foreach (OcrLanguageOption language in service.GetLanguages())
        {
            OcrPage result = await service.RecognizeAsync(page.Pixels, language.Tag);

            output.WriteLine($"{language.Tag} ({language.DisplayName}): {result.WordCount} words.");
            Assert.Equal(language.Tag, result.LanguageTag);
        }
    }

    /// <summary>T28: the merge of the tiles keeps the language tag, also for a page without words.</summary>
    [Fact]
    public async Task RecognizeAsync_BlankPageInTiles_KeepsTheLanguageTag()
    {
        var service = new OcrService(maxTileDimension: 100, tileOverlap: 20);
        var blank = new PixelBuffer(250, 120);
        blank.Data.AsSpan().Fill(255);
        Assert.True(OcrTiling.Plan(250, 120, 100, 20).Count > 1);

        OcrPage result = await service.RecognizeAsync(blank, OcrService.AutoLanguage);

        Assert.Equal(0, result.WordCount);
        Assert.Equal(service.GetAutoLanguage()?.Tag, result.LanguageTag);
        Assert.NotNull(result.LanguageTag);
    }

    [Fact]
    public async Task RecognizeAsync_MissingLanguage_ThrowsOcrUnavailableWithPlainEnglishFix()
    {
        var service = new OcrService();
        string missing = MissingLanguageTag(service);

        OcrUnavailableException error = await Assert.ThrowsAsync<OcrUnavailableException>(
            () => service.RecognizeAsync(new PixelBuffer(10, 10), missing));

        output.WriteLine(error.Message);
        Assert.Equal(missing, error.LanguageTag);
        Assert.Contains(missing, error.Message, StringComparison.Ordinal);
        Assert.Contains("Windows Settings > Time & language > Language & region > Add a language", error.Message, StringComparison.Ordinal);
        Assert.Contains($"Add-WindowsCapability -Online -Name Language.OCR~~~{missing}~0.0.1.0", error.Message, StringComparison.Ordinal);
        Assert.Contains("administrator", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WarmUpAsync_MissingLanguage_ThrowsOcrUnavailable()
    {
        var service = new OcrService();

        await Assert.ThrowsAsync<OcrUnavailableException>(() => service.WarmUpAsync(MissingLanguageTag(service)));
    }

    [Theory]
    [InlineData("not a language!")]
    [InlineData("--")]
    public async Task RecognizeAsync_MalformedLanguage_ThrowsOcrUnavailable(string tag)
    {
        OcrUnavailableException error = await Assert.ThrowsAsync<OcrUnavailableException>(
            () => new OcrService().RecognizeAsync(new PixelBuffer(10, 10), tag));

        Assert.Contains(tag, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NoLanguage_Message_SaysHowToAddALanguage()
    {
        OcrUnavailableException error = OcrUnavailableException.NoLanguage("nl-NL");

        Assert.Equal("nl-NL", error.LanguageTag);
        Assert.Contains("no text recognition (OCR) language", error.Message, StringComparison.Ordinal);
        Assert.Contains("Windows Settings > Time & language > Language & region > Add a language", error.Message, StringComparison.Ordinal);
        Assert.Contains("Add-WindowsCapability -Online -Name Language.OCR~~~nl-NL~0.0.1.0", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(100, 200)]
    [InlineData(100, -1)]
    public void Constructor_InvalidTileSettings_ThrowArgumentOutOfRange(int maxTileDimension, int overlap)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OcrService(maxTileDimension, overlap));
    }

    [Fact]
    public void Constructor_TileLargerThanTheEngineLimit_ThrowsArgumentOutOfRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new OcrService(OcrService.MaxImageDimension + 1, 10));
    }

    [Fact]
    public void MaxImageDimension_IsAtLeast2600()
    {
        output.WriteLine($"OcrEngine.MaxImageDimension = {OcrService.MaxImageDimension}");
        Assert.True(OcrService.MaxImageDimension >= 2600);
    }

    private static SyntheticPageResult Render(SyntheticPageOptions options) => StaRunner.Run(() => SyntheticPage.Render(options));

    /// <summary>A well-formed language tag that has no OCR on this PC.</summary>
    private static string MissingLanguageTag(OcrService service)
    {
        HashSet<string> installed = [.. service.GetLanguages().Select(language => language.Tag)];
        return new[] { "zu-ZA", "xh-ZA", "mi-NZ", "kl-GL", "yo-NG" }.First(tag => !installed.Contains(tag));
    }

    /// <summary>A copy of the buffer with extra bytes at the end of each row.</summary>
    private static PixelBuffer WithRowPadding(PixelBuffer source, int extraBytes)
    {
        int stride = source.Stride + extraBytes;
        var padded = new PixelBuffer(source.Width, source.Height, stride, new byte[stride * source.Height]);
        for (int y = 0; y < source.Height; y++)
        {
            source.GetRow(y).CopyTo(padded.GetRow(y));
        }

        return padded;
    }
}

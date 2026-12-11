using System.Diagnostics;
using System.Globalization;
using System.Windows.Media.Imaging;
using TurboSkimmer.Bolding;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// T28 (R31) with the real pipeline of the app: <see cref="OverlayController"/>, Windows OCR (<see cref="OcrService"/>)
/// and <see cref="OverlayRenderThread"/>, on a synthetic English page. Each shown overlay is compared pixel by pixel
/// with a reference render of the same OCR page: with "Bold whole syllables" on, the reference uses the syllable rules of
/// the language that the engine used; with the option off, the reference is the layout of before T28
/// (<see cref="LayoutOptions.FromSettings(AppSettings)"/>).
/// </summary>
/// <remarks>Safety (AGENTS.md): no screen capture and no window. The fake screen gives the page pixels, and the fake
/// surface keeps the bitmaps in memory. Nothing is written to a file.</remarks>
[Collection(OcrCollection.Name)]
public sealed class SyllableOverlayTests(ITestOutputHelper output)
{
    private const double Ratio = 0.5;

    /// <summary>A region far outside every monitor (the fake surface never shows it).</summary>
    private static readonly PixelRect Offscreen = new(-30000, -20000, 1000, 220);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Toggle_OptionOnAndOff_TheOverlayFollowsTheLanguageOfTheEngine(bool fixedLanguage)
    {
        SyntheticPageResult page = RenderPage(seed: null);
        (string setting, string expectedTag) = Language(fixedLanguage);

        List<Frame> frames = DispatcherThread.Run(async () =>
        {
            using Pipeline pipeline = await Pipeline.StartAsync(_ => page.Pixels, new AppSettings
            {
                OcrLanguage = setting, BoldRatio = Ratio, BoldSyllables = true,
            });
            pipeline.Controller.Toggle();
            await pipeline.Controller.LastRun;
            Assert.Equal(OverlayState.Showing, pipeline.Controller.State);
            pipeline.Controller.Toggle();

            // A change applies to the next overlay.
            pipeline.Settings = pipeline.Settings with { BoldSyllables = false };
            pipeline.Controller.Toggle();
            await pipeline.Controller.LastRun;
            Assert.Equal(OverlayState.Showing, pipeline.Controller.State);
            pipeline.Controller.Toggle();
            return pipeline.ShownFrames();
        });

        Assert.Equal(2, frames.Count);
        AssertFrame(frames[0], expectedTag, syllablesOn: true);
        AssertFrame(frames[1], expectedTag, syllablesOn: false);
    }

    [Fact]
    public void LiveMode_OptionTurnedOffWhileLive_TheNextLiveRedrawFollowsIt()
    {
        SyntheticPageResult first = RenderPage(seed: null);
        SyntheticPageResult second = RenderPage(seed: 5);
        (string setting, string expectedTag) = Language(fixedLanguage: false);
        PixelBuffer screen = first.Pixels;

        List<Frame> frames = DispatcherThread.Run(async () =>
        {
            using Pipeline pipeline = await Pipeline.StartAsync(_ => screen, new AppSettings
            {
                OcrLanguage = setting, BoldRatio = Ratio, BoldSyllables = true, LiveMode = true,
            });
            int shown = 0;
            pipeline.Controller.OverlayShown += (_, _) => shown++;
            pipeline.Controller.StartLive();
            await WaitUntilAsync(() => shown >= 1);

            // The switch goes off while live mode runs. The next redraw (here after a scroll) uses it.
            pipeline.Settings = pipeline.Settings with { BoldSyllables = false };
            screen = second.Pixels;
            await WaitUntilAsync(() => shown >= 2);
            pipeline.Controller.Toggle();
            await pipeline.Controller.Live.LoopTask;
            Assert.DoesNotContain(pipeline.Log.Entries, entry => entry.Error is not null);
            return pipeline.ShownFrames();
        });

        Assert.True(frames.Count >= 2, $"Only {frames.Count} live frames showed.");
        AssertFrame(frames[0], expectedTag, syllablesOn: true);
        AssertFrame(frames[^1], expectedTag, syllablesOn: false);
        Assert.Same(second.Pixels, frames[^1].Pixels);
    }

    /// <summary>The shown bitmap is the reference render of its OCR page. With the option on and an English or Dutch
    /// engine, at least one word has another bold part than the R10 rule gives, and the bitmap differs from the
    /// render without syllables.</summary>
    private void AssertFrame(Frame frame, string expectedTag, bool syllablesOn)
    {
        Assert.Equal(expectedTag, frame.Page.LanguageTag, ignoreCase: true);
        Assert.Equal(syllablesOn, frame.Settings.BoldSyllables);
        SyllableLanguage language = syllablesOn ? SyllableLanguages.FromOcrTag(expectedTag) : SyllableLanguage.None;
        AppSettings plain = frame.Settings with { BoldSyllables = false };
        (byte[] expected, byte[] withoutSyllables, int changedWords) = StaRunner.Run(() =>
        {
            var measurer = new WpfTextMeasurer();
            byte[] reference = Render(frame, LayoutOptions.FromSettings(plain) with { SyllableLanguage = language }, measurer);
            byte[] before = Render(frame, LayoutOptions.FromSettings(plain), measurer);
            int changed = frame.Page.Lines.SelectMany(line => line.Words)
                .Count(word => BoldSplitter.Split(word.Text, Ratio, language) != BoldSplitter.Split(word.Text, Ratio));
            return (reference, before, changed);
        });

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Engine language {frame.Page.LanguageTag}, option {(syllablesOn ? "on" : "off")}: {frame.Page.WordCount} words, " +
            $"{changedWords} with other bold parts than R10 ({language}); layout {frame.Timings.LayoutMs:F1} ms, render {frame.Timings.RenderMs:F1} ms"));
        Assert.True(frame.Page.WordCount > 20, $"OCR found only {frame.Page.WordCount} words.");
        Assert.True(expected.AsSpan().SequenceEqual(Pixels(frame.Bitmap)), "The overlay is not the reference render.");
        if (language == SyllableLanguage.None)
        {
            Assert.Equal(0, changedWords);
            Assert.True(withoutSyllables.AsSpan().SequenceEqual(Pixels(frame.Bitmap)), "The overlay is not the render of before T28.");
        }
        else
        {
            Assert.True(changedWords > 0, "No word on the page has another bold part with syllables.");
            Assert.False(withoutSyllables.AsSpan().SequenceEqual(Pixels(frame.Bitmap)), "The syllable rules did not change the overlay.");
        }
    }

    private static byte[] Render(Frame frame, LayoutOptions options, WpfTextMeasurer measurer)
    {
        OverlayScene scene = OverlayLayout.Build(frame.Page, frame.Pixels, options, measurer);
        return Pixels(OverlayRenderer.Render(scene, OverlayStyle.From(frame.Settings)));
    }

    /// <summary>The BGRA bytes of a bitmap, in memory only.</summary>
    private static byte[] Pixels(BitmapSource bitmap)
    {
        int stride = bitmap.PixelWidth * 4;
        var data = new byte[stride * bitmap.PixelHeight];
        bitmap.CopyPixels(data, stride, 0);
        return data;
    }

    /// <summary>The OCR setting and the tag that the engine must report. "auto": the language that Windows chooses.
    /// Fixed: an installed English or Dutch OCR language, if possible another one than "auto" reads; else the first
    /// installed one.</summary>
    private (string Setting, string ExpectedTag) Language(bool fixedLanguage)
    {
        var ocr = new OcrService();
        if (!fixedLanguage)
        {
            OcrLanguageOption auto = ocr.GetAutoLanguage() ?? throw new InvalidOperationException("No OCR language is installed.");
            output.WriteLine($"OCR setting auto reads {auto.Tag} ({auto.DisplayName}).");
            return (AppSettings.AutoOcrLanguage, auto.Tag);
        }

        IReadOnlyList<OcrLanguageOption> installed = ocr.GetLanguages();
        string? autoTag = ocr.GetAutoLanguage()?.Tag;
        OcrLanguageOption[] withRules = [.. installed.Where(language => SyllableLanguages.FromOcrTag(language.Tag) != SyllableLanguage.None)];
        OcrLanguageOption chosen = withRules.FirstOrDefault(language => language.Tag != autoTag) ?? withRules.FirstOrDefault()
            ?? installed.FirstOrDefault() ?? throw new InvalidOperationException("No OCR language is installed.");
        output.WriteLine($"OCR setting {chosen.Tag} ({chosen.DisplayName}); installed: {string.Join(", ", installed.Select(l => l.Tag))}.");
        return (chosen.Tag, chosen.Tag);
    }

    /// <summary>A page of English words at 24 px: from the word list in a fixed order, or a random choice.</summary>
    private static SyntheticPageResult RenderPage(int? seed) => StaRunner.Run(() =>
        SyntheticPage.Render(new SyntheticPageOptions(Offscreen.Width, Offscreen.Height) { FontSizePx = 24, Seed = seed }));

    /// <summary>Waits on the UI thread (its messages keep running) until <paramref name="done"/> is true.</summary>
    private static async Task WaitUntilAsync(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(20))
            {
                throw new TimeoutException("Live mode did not show the frame in 20 s.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>One shown overlay: the bitmap and what the renderer got for it.</summary>
    private sealed record Frame(BitmapSource Bitmap, OcrPage Page, PixelBuffer Pixels, AppSettings Settings, RenderedOverlay Timings);

    /// <summary>The real controller, OCR and render thread, with a fake screen and a fake surface.</summary>
    private sealed class Pipeline : IDisposable
    {
        private readonly OverlayRenderThread _renderThread = new();
        private readonly RecordingRenderer _renderer;
        private readonly FakeSurface _surface = new();

        private Pipeline(Func<PixelRect, PixelBuffer> pixels, AppSettings settings, OcrService ocr)
        {
            Settings = settings;
            _renderer = new RecordingRenderer(_renderThread);
            Controller = new OverlayController(() => Settings, new FakeScreen { Monitor = Offscreen, Pixels = pixels },
                new OcrRecognizer(ocr), _renderer, _surface, new FakeWatcher(), new FakeNotifier(), Log);
        }

        public AppSettings Settings { get; set; }

        public FakeLog Log { get; } = new();

        public OverlayController Controller { get; }

        /// <summary>Makes the pipeline and warms it up like the app does at start.</summary>
        public static async Task<Pipeline> StartAsync(Func<PixelRect, PixelBuffer> pixels, AppSettings settings)
        {
            var ocr = new OcrService();
            var pipeline = new Pipeline(pixels, settings, ocr);
            await Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
            await pipeline._renderThread.WarmUpAsync(settings.FontFamily);
            return pipeline;
        }

        /// <summary>Each bitmap that the surface showed, with the render call that made it.</summary>
        public List<Frame> ShownFrames() =>
            [.. _surface.Bitmaps.Select(bitmap => _renderer.Calls.Single(call => ReferenceEquals(call.Result.Bitmap, bitmap)))
                .Select(call => new Frame(call.Result.Bitmap, call.Page, call.Pixels, call.Settings, call.Result))];

        public void Dispose()
        {
            Controller.Dispose();
            _renderThread.Dispose();
        }
    }

    /// <summary>The real renderer, and a record of each call and its result.</summary>
    private sealed class RecordingRenderer(IOverlayRenderer inner) : IOverlayRenderer
    {
        public List<(OcrPage Page, PixelBuffer Pixels, AppSettings Settings, RenderedOverlay Result)> Calls { get; } = [];

        public async Task<RenderedOverlay> RenderAsync(OcrPage page, PixelBuffer pixels, AppSettings settings, CancellationToken cancellationToken)
        {
            RenderedOverlay result = await inner.RenderAsync(page, pixels, settings, cancellationToken);
            Calls.Add((page, pixels, settings, result));
            return result;
        }
    }
}

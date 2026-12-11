using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// T28 (R31) with fakes: the normal overlay and live mode give the renderer the OCR page with the language tag of the
/// engine that read it (also for the setting "auto"), and the settings of the moment. A settings change applies to the
/// next overlay. In live mode it applies to the next render, also of an OCR call that already runs, and on an
/// unchanged screen the next cycle renders the shown words again. <see cref="SyllableOverlayTests"/> runs the real
/// pipeline.
/// </summary>
public sealed class SyllableLanguageFlowTests
{
    /// <summary>The 640x384 region of the other loop tests: 10 x 6 tiles of 64 px.</summary>
    private static readonly PixelRect Region = new(0, 0, 640, 384);

    /// <summary>A word on tile 0.</summary>
    private static readonly OcrWordBox QuietWord = new("information", new PixelRect(20, 20, 80, 12));

    /// <summary>A word on tile (7, 4): x 448..511, y 256..319.</summary>
    private static readonly OcrWordBox BlockWord = new("remarkable", new PixelRect(450, 290, 50, 12));

    /// <summary>A small block on the tile of <see cref="BlockWord"/>.</summary>
    private static readonly PixelRect Block = new(500, 300, 8, 8);

    [Theory]
    [InlineData("auto", "en-US")]
    [InlineData("auto", "nl-NL")]
    [InlineData("nl-NL", "nl-NL")]
    [InlineData("de-DE", "de-DE")]
    public void Toggle_OcrPageWithTheEngineLanguage_RendersThatPageWithTheCurrentSettings(string setting, string engineTag)
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig(new AppSettings { OcrLanguage = setting, BoldSyllables = true });
            OcrPage read = WordsPage(QuietWord, BlockWord) with { LanguageTag = engineTag };
            rig.Ocr.Page = _ => read;

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Showing, rig.Controller.State);
            Assert.Equal([setting], rig.Ocr.Languages);
            Assert.Same(read, Assert.Single(rig.Renderer.Pages));
            Assert.Same(rig.Settings, Assert.Single(rig.Renderer.Settings));

            // A change applies to the next overlay.
            rig.Controller.Toggle();
            rig.Settings = rig.Settings with { BoldSyllables = false };
            rig.Controller.Toggle();

            Assert.Equal(2, rig.Renderer.Calls);
            Assert.False(rig.Renderer.Settings[^1].BoldSyllables);
            Assert.Equal(engineTag, rig.Renderer.Pages[^1].LanguageTag);
        });
    }

    /// <summary>The user saves the switch while live mode shows an overlay on a screen that does not change. The next
    /// cycle renders the shown words again with the new settings, without OCR. The words keep the language tag of the
    /// engine that read them.</summary>
    [Fact]
    public void LiveMode_SwitchSavedOnAnUnchangedScreen_TheNextCycleRedrawsWithoutOcr()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { OcrLanguage = AppSettings.AutoOcrLanguage });
            rig.Screen.Monitor = Region;
            rig.Renderer.CountsPageWords = true;
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, 1);
            rig.Ocr.Page = _ => WordsPage(QuietWord, BlockWord) with { LanguageTag = "en-GB" };
            rig.Loop.Start();
            Assert.Equal(1, rig.Renderer.Calls);
            Assert.False(rig.Renderer.Settings[^1].BoldSyllables);
            int ocrCalls = rig.Ocr.Calls;
            int shown = rig.Surface.Bitmaps.Count;

            rig.Settings = rig.Settings with { BoldSyllables = true };
            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Renderer.Calls);
            Assert.Same(rig.Settings, rig.Renderer.Settings[^1]);
            Assert.Equal([QuietWord, BlockWord], Words(rig.Renderer.Pages[^1]));
            Assert.Equal("en-GB", rig.Renderer.Pages[^1].LanguageTag);
            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.Equal(shown + 1, rig.Surface.Bitmaps.Count);
            Assert.True(rig.Surface.ShowsPixels);

            // The screen and the settings stay the same: no more OCR and no more renders.
            rig.Clock.AdvanceMs(1000);
            Assert.Equal(2, rig.Renderer.Calls);
            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            rig.Loop.Stop();
        });
    }

    /// <summary>The user saves the switch while OCR runs: for the first result of a session, and for a result after a
    /// scroll. The render of that result uses the switch of now, without another screen change, and the page keeps the
    /// language tag of the engine that read it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LiveMode_SwitchSavedWhileOcrRuns_TheRenderOfThatResultUsesIt(bool firstResult)
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { OcrLanguage = "nl-NL" });
            rig.Screen.Monitor = Region;
            rig.Renderer.CountsPageWords = true;
            int seed = 1;
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, seed);
            OcrPage read = WordsPage(QuietWord, BlockWord) with { LanguageTag = "nl-NL" };
            var pending = new TaskCompletionSource<OcrPage>();
            if (firstResult)
            {
                rig.Ocr.Pending = pending;
                rig.Loop.Start();
            }
            else
            {
                rig.Ocr.Page = _ => read;
                rig.Loop.Start();
                Assert.Equal(1, rig.Renderer.Calls);
                rig.Ocr.Pending = pending;
                seed = 2;
                rig.Clock.AdvanceMs(500);
            }

            int renders = rig.Renderer.Calls;
            Assert.Equal(1, rig.Ocr.InFlight);
            Assert.False(rig.Surface.ShowsPixels);

            rig.Settings = rig.Settings with { BoldSyllables = true };
            rig.Ocr.Pending = null;
            pending.SetResult(read);

            Assert.Equal(renders + 1, rig.Renderer.Calls);
            Assert.Same(rig.Settings, rig.Renderer.Settings[^1]);
            Assert.Equal("nl-NL", rig.Renderer.Pages[^1].LanguageTag);
            Assert.True(rig.Surface.ShowsPixels);

            // The screen and the settings stay the same: no more OCR and no more renders.
            int ocrCalls = rig.Ocr.Calls;
            rig.Clock.AdvanceMs(1000);
            Assert.Equal(renders + 1, rig.Renderer.Calls);
            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.All(rig.Ocr.Languages, language => Assert.Equal("nl-NL", language));
            rig.Loop.Stop();
        });
    }

    /// <summary>After a small change, live mode shows the last result again at once without the words on the changed
    /// tile (T20). That redraw keeps the language tag of the page, so the bold parts of the other words do not move.</summary>
    [Fact]
    public void LiveMode_SmallChange_TheRedrawWithoutTheOldWordsKeepsTheLanguageTag()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { BoldSyllables = true });
            rig.Screen.Monitor = Region;
            rig.Renderer.CountsPageWords = true;
            int state = 0;
            rig.Frame = _ =>
            {
                var page = TestFrames.Page(Region.Width, Region.Height, 1);
                return state == 0 ? page : TestFrames.WithBlock(page, Block, state);
            };
            OcrPage read = WordsPage(QuietWord, BlockWord) with { LanguageTag = "nl-NL" };
            rig.Ocr.Page = _ => read;
            rig.Loop.Start();
            Assert.Equal([QuietWord, BlockWord], Words(rig.Renderer.Pages[^1]));
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            state = 1;
            rig.Clock.AdvanceMs(500);

            OcrPage redrawn = rig.Renderer.Pages[^1];
            Assert.Equal([QuietWord], Words(redrawn));
            Assert.Equal("nl-NL", redrawn.LanguageTag);
            Assert.True(rig.Renderer.Settings[^1].BoldSyllables);
            Assert.True(rig.Surface.ShowsPixels);
            rig.Loop.Stop();
        });
    }

    /// <summary>One line per word.</summary>
    private static OcrPage WordsPage(params OcrWordBox[] words) =>
        new(Region.Width, Region.Height, [.. words.Select(word => new OcrLineBox([word]))]);

    private static OcrWordBox[] Words(OcrPage page) => [.. page.Lines.SelectMany(line => line.Words)];
}

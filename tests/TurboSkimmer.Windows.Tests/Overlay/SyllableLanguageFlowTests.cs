using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// T28 (R31) with fakes: the normal overlay and live mode give the renderer the OCR page with the language tag of the
/// engine that read it (also for the setting "auto"), and the settings of the moment. A settings change applies to the
/// next overlay, and in live mode to the next live redraw. <see cref="SyllableOverlayTests"/> runs the real pipeline.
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

    [Fact]
    public void LiveMode_SettingsChangedWhileLive_TheNextLiveRedrawUsesThem()
    {
        StaRunner.Run(() =>
        {
            var rig = new LoopRig(new AppSettings { OcrLanguage = AppSettings.AutoOcrLanguage });
            rig.Screen.Monitor = Region;
            rig.Renderer.CountsPageWords = true;
            int seed = 1;
            rig.Frame = _ => TestFrames.Page(Region.Width, Region.Height, seed);
            rig.Ocr.Page = _ => WordsPage(QuietWord, BlockWord) with { LanguageTag = "en-GB" };

            rig.Loop.Start();
            int renders = rig.Renderer.Calls;
            Assert.Equal(1, renders);
            Assert.False(rig.Renderer.Settings[^1].BoldSyllables);

            // The same screen: no OCR and no redraw, so the overlay on the screen does not change yet.
            rig.Settings = rig.Settings with { BoldSyllables = true };
            rig.Clock.AdvanceMs(500);
            Assert.Equal(renders, rig.Renderer.Calls);

            // A scroll: the next cycle reads the screen again and redraws it with the new settings.
            seed = 2;
            rig.Clock.AdvanceMs(500);

            Assert.Equal(renders + 1, rig.Renderer.Calls);
            Assert.True(rig.Renderer.Settings[^1].BoldSyllables);
            Assert.Equal("en-GB", rig.Renderer.Pages[^1].LanguageTag);
            Assert.All(rig.Ocr.Languages, language => Assert.Equal(AppSettings.AutoOcrLanguage, language));
            Assert.True(rig.Surface.ShowsPixels);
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

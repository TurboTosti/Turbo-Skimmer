using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Core.Tests.Imaging;

/// <summary>
/// The tracker with 512x256 frames: 8x4 = 32 tiles, so more than 8 changed tiles is a big change. A frame gets a
/// small block in each listed tile, with a colour per state; state 0 is no block.
/// </summary>
public sealed class LiveChangeTrackerTests
{
    private const int Columns = 8;
    private static readonly Rgb Paper = new(250, 249, 245);
    private static readonly int[] Animated = [0, 1, 2, 3, 4, 5];
    private static readonly int[] Blinking = [8, 9, 10];

    [Fact]
    public void Observe_FirstFrame_IsChanged()
    {
        var tracker = new LiveChangeTracker();

        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame()));
        Assert.Empty(tracker.MovingTiles);
    }

    [Fact]
    public void Observe_SameFrame_IsUnchanged()
    {
        var tracker = new LiveChangeTracker();

        LiveChange[] results = Run(tracker, Frame(([3], 1)), Frame(([3], 1)), Frame(([3], 1)));

        Assert.Equal([LiveChange.Changed, LiveChange.Unchanged, LiveChange.Unchanged], results);
    }

    [Fact]
    public void Observe_ABlinkingTile_IsUnchangedAfterTheFirstCycles()
    {
        var tracker = new LiveChangeTracker();

        // A text caret: off, on, off, on...
        LiveChange[] results = Run(tracker, Enumerable.Range(0, 10).Select(cycle => Frame(([5], cycle % 2))).ToArray());

        // The first frame; "on" is new; the first return to "off" counts too (it can be a closed tooltip). From
        // then on, both states are known.
        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Changed], results[..3]);
        Assert.All(results[3..], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Empty(tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ATileWithANewHashInEachCycle_IsIgnoredAfterThreeCycles()
    {
        var tracker = new LiveChangeTracker();

        // A video: a new picture in each cycle.
        LiveChange[] results = Run(tracker, Enumerable.Range(0, 10).Select(cycle => Frame(([5], cycle))).ToArray());

        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Changed], results[..3]);
        Assert.All(results[3..], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Equal([new PixelRect(320, 0, 64, 64)], tracker.MovingTiles);
    }

    [Fact]
    public void Observe_AChangeInAQuietTile_IsChangedWhileAnotherTileIsAnimated()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)), Frame(([5], 4)));

        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame(([5], 5), ([20], 1))));
        Assert.Equal(LiveChange.Unchanged, tracker.Observe(Frame(([5], 6), ([20], 1))));
    }

    [Fact]
    public void Observe_MoreThanAQuarterOfTheTilesChange_IsChangedAtOnceAlsoForAnimatedAndBlinkingTiles()
    {
        // 6 animated and 3 blinking tiles. Their changes alone do not count, but 9 of 32 tiles is a big change.
        LiveChangeTracker tracker = AnimatedAndBlinking();

        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame((Animated, 5), (Blinking, 1))));

        // The content moved: the tracker forgot all histories.
        Assert.Empty(tracker.MovingTiles);
        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame((Animated, 6), (Blinking, 1))));
    }

    [Fact]
    public void Observe_ExactlyAQuarterOfTheTilesChange_UsesTheRulesPerTile()
    {
        // 6 animated and 2 blinking tiles change: 8 of 32 is not more than 25 %.
        LiveChangeTracker tracker = AnimatedAndBlinking();

        Assert.Equal(LiveChange.Unchanged, tracker.Observe(Frame((Animated, 5), ([8, 9], 1))));
        Assert.Equal(Animated.Length, tracker.MovingTiles.Count);
    }

    [Fact]
    public void Observe_MoreThanAQuarterOfQuietTilesChange_IsChanged()
    {
        var tracker = new LiveChangeTracker();
        tracker.Observe(Frame());

        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame((Enumerable.Range(10, 9).ToArray(), 1))));
    }

    [Fact]
    public void Observe_AnAnimatedTileThatIsStillForThreeCycles_GivesSettledOneTime()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));
        Assert.Single(tracker.MovingTiles);

        LiveChange[] results = Run(tracker, Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)));

        Assert.Equal([LiveChange.Unchanged, LiveChange.Unchanged, LiveChange.Settled, LiveChange.Unchanged], results);
        Assert.Empty(tracker.MovingTiles);
    }

    [Fact]
    public void Observe_AnAnimatedTileThatPausesForTwoCycles_StaysAnimated()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));

        LiveChange[] results = Run(tracker, Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 4)), Frame(([5], 5)));

        Assert.All(results, result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Single(tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ATooltipThatCloses_IsChanged()
    {
        var tracker = new LiveChangeTracker();

        LiveChange[] results = Run(tracker, Frame(), Frame(([12], 1)), Frame(([12], 1)), Frame());

        // The return to the old state is a change: the overlay must not keep the words of the tooltip.
        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged, LiveChange.Changed], results);
    }

    [Fact]
    public void Observe_ATileThatStoppedBlinking_CountsItsNextChangeAgain()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(), Frame(([5], 1)));

        // A known state, then still: after 4 frames the history holds one state, so the tile does not blink any more.
        LiveChange[] results = Run(tracker, Frame(), Frame(), Frame(), Frame(), Frame(([5], 1)));

        Assert.All(results[..4], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Equal(LiveChange.Changed, results[4]);
    }

    [Fact]
    public void Observe_ASlowSlideShow_ChangesForEachSlide()
    {
        var tracker = new LiveChangeTracker();
        tracker.Observe(Frame());

        // Two slides, each for 5 cycles: older than the history, so each slide change counts.
        for (int slide = 1; slide <= 4; slide++)
        {
            Assert.Equal(LiveChange.Changed, tracker.Observe(Frame(([5], slide % 2))));
            for (int cycle = 1; cycle < 5; cycle++)
            {
                Assert.Equal(LiveChange.Unchanged, tracker.Observe(Frame(([5], slide % 2))));
            }
        }
    }

    [Fact]
    public void Observe_OtherSize_IsChanged()
    {
        var tracker = new LiveChangeTracker();
        tracker.Observe(Frame());

        Assert.Equal(LiveChange.Changed, tracker.Observe(TileSignature.Of(TestImages.Solid(512, 260, Paper))));
        Assert.Equal(LiveChange.Unchanged, tracker.Observe(TileSignature.Of(TestImages.Solid(512, 260, Paper))));
    }

    [Fact]
    public void Reset_TheNextFrameIsChanged()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));

        tracker.Reset();

        Assert.Empty(tracker.MovingTiles);
        Assert.Equal(LiveChange.Changed, tracker.Observe(Frame(([5], 3))));
        Assert.Equal(LiveChange.Unchanged, tracker.Observe(Frame(([5], 3))));
    }

    [Fact]
    public void WithoutMovingWords_LeavesOutTheWordsThatTouchAnAnimatedTile()
    {
        var tracker = new LiveChangeTracker();
        Run(tracker, Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));
        var quiet = new OcrLineBox([Word(10, 100), Word(60, 100)]);
        var page = new OcrPage(512, 256, [
            new OcrLineBox([Word(10, 10), Word(330, 10)]),
            new OcrLineBox([Word(300, 30)]),
            quiet,
            new OcrLineBox([Word(340, 50)]),
        ]);

        OcrPage result = tracker.WithoutMovingWords(page);

        // Tile 5 is x 320..383, y 0..63. The word at x 300..339 crosses into it.
        Assert.Equal(2, result.Lines.Count);
        Assert.Equal([Word(10, 10)], result.Lines[0].Words);
        Assert.Same(quiet, result.Lines[1]);
        Assert.Equal((512, 256), (result.Width, result.Height));
    }

    [Fact]
    public void WithoutMovingWords_NoAnimatedTile_ReturnsThePage()
    {
        var tracker = new LiveChangeTracker();
        var page = new OcrPage(512, 256, [new OcrLineBox([Word(330, 10)])]);

        Assert.Same(page, tracker.WithoutMovingWords(page));
        tracker.Observe(Frame(([5], 1)));
        Assert.Same(page, tracker.WithoutMovingWords(page));
    }

    [Fact]
    public void Observe_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LiveChangeTracker().Observe(null!));
    }

    /// <summary>A tracker after 7 frames: tiles 0..5 are animated (still for no more than 2 frames), and tiles 8..10
    /// blink between state 0 and 1 (now 0). At most 8 tiles changed in each frame.</summary>
    private static LiveChangeTracker AnimatedAndBlinking()
    {
        var tracker = new LiveChangeTracker();
        LiveChange[] results = Run(tracker,
            Frame(),
            Frame((Animated, 1)),
            Frame((Animated, 2)),
            Frame((Animated, 3)),
            Frame((Animated, 3), (Blinking, 1)),
            Frame((Animated, 3), (Blinking, 0)),
            Frame((Animated, 4)));
        Assert.Equal(
            [LiveChange.Changed, LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged, LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged],
            results);
        Assert.Equal(Animated.Length, tracker.MovingTiles.Count);
        return tracker;
    }

    private static LiveChange[] Run(LiveChangeTracker tracker, params TileSignature[] frames) =>
        frames.Select(tracker.Observe).ToArray();

    /// <summary>A 512x256 paper frame. Each group draws a 4x4 block at (8, 8) in each of its tiles, with a colour for
    /// its state. State 0 draws nothing.</summary>
    private static TileSignature Frame(params (int[] Tiles, int State)[] groups)
    {
        PixelBuffer page = TestImages.Solid(512, 256, Paper);
        foreach ((int[] tiles, int state) in groups)
        {
            if (state == 0)
            {
                continue;
            }

            foreach (int tile in tiles)
            {
                var block = new PixelRect(((tile % Columns) * TileSignature.TileSize) + 8, ((tile / Columns) * TileSignature.TileSize) + 8, 4, 4);
                TestImages.FillRect(page, block, new Rgb((byte)state, (byte)(state >> 8), 0));
            }
        }

        return TileSignature.Of(page);
    }

    private static OcrWordBox Word(int x, int y) => new("word", new PixelRect(x, y, 40, 12));
}

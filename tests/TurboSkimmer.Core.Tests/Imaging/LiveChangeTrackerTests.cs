using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Core.Tests.Imaging;

/// <summary>
/// The tracker with 512x256 frames: 8x4 = 32 tiles, so more than 8 changed tiles is a big change. A frame gets a
/// small block in each listed tile, with a colour per state; state 0 is no block. <see cref="Looks"/> gives the
/// frames with a time: one look every 500 ms (the default live interval), unless a test gives another gap.
/// </summary>
public sealed class LiveChangeTrackerTests
{
    private const int Columns = 8;
    private static readonly Rgb Paper = new(250, 249, 245);
    private static readonly int[] Animated = [0, 1, 2, 3, 4, 5];
    private static readonly int[] Blinking = [8, 9, 10];

    /// <summary>A big area: 12 of 32 tiles (rows 0 and 1, columns 0 to 5 and 0 to 5), more than a quarter.</summary>
    private static readonly int[] BigArea = [0, 1, 2, 3, 4, 5, 8, 9, 10, 11, 12, 13];

    [Fact]
    public void Observe_FirstFrame_IsChanged()
    {
        var looks = new Looks();

        Assert.Equal(LiveChange.Changed, looks.Next(Frame()));
        Assert.Empty(looks.Tracker.MovingTiles);
        Assert.Equal(32, looks.Tracker.TileCount);
    }

    [Fact]
    public void Observe_SameFrame_IsUnchanged()
    {
        var looks = new Looks();

        LiveChange[] results = looks.Run(Frame(([3], 1)), Frame(([3], 1)), Frame(([3], 1)));

        Assert.Equal([LiveChange.Changed, LiveChange.Unchanged, LiveChange.Unchanged], results);
    }

    [Fact]
    public void Observe_ABlinkingTile_IsUnchangedAfterTheFirstCycles()
    {
        var looks = new Looks();

        // A text caret: off, on, off, on...
        LiveChange[] results = looks.Run(Enumerable.Range(0, 10).Select(cycle => Frame(([5], cycle % 2))).ToArray());

        // The first frame; "on" is new; the first return to "off" counts too (it can be a closed tooltip). From
        // then on, both states are known.
        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Changed], results[..3]);
        Assert.All(results[3..], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Empty(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ATileWithANewHashInEachLook_StartsMovingAtTheThirdChangeAndIsIgnoredThen()
    {
        var looks = new Looks();

        // A video: a new picture in each look.
        LiveChange[] results = looks.Run(Enumerable.Range(0, 10).Select(cycle => Frame(([5], cycle))).ToArray());

        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Changed, LiveChange.Moving], results[..4]);
        Assert.All(results[4..], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Equal([new PixelRect(320, 0, 64, 64)], looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_AChangeInAQuietTile_IsChangedWhileAnotherTileIsAnimated()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)), Frame(([5], 4)));

        Assert.Equal(LiveChange.Changed, looks.Next(Frame(([5], 5), ([20], 1))));
        Assert.Equal(LiveChange.Unchanged, looks.Next(Frame(([5], 6), ([20], 1))));
    }

    [Fact]
    public void Observe_ABigAreaThatChangesInEachLook_StartsMovingAtTheThirdChangeAndTheRestStaysReadable()
    {
        var looks = new Looks();

        // A log that covers 12 of 32 tiles and scrolls in each look (T14). Before T14, each look was a big change
        // that reset all histories, so the area never became animated and every look was Changed.
        var results = new List<LiveChange>();
        var big = new List<bool>();
        for (int look = 0; look < 10; look++)
        {
            results.Add(looks.Next(Frame((BigArea, look))));
            big.Add(looks.Tracker.LastWasBigChange);
        }

        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Changed, LiveChange.Moving], results[..4]);
        Assert.All(results[4..], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Equal([false, true, true, false], big[..4]);
        Assert.Equal(BigArea.Length, looks.Tracker.MovingTiles.Count);

        // A change of the text beside the log still counts.
        Assert.Equal(LiveChange.Changed, looks.Next(Frame((BigArea, 11), ([20], 1))));
        Assert.False(looks.Tracker.LastWasBigChange);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(250, false)]
    public void Observe_AStillLookBetweenBigChanges_EndsTheRowOnlyWhenItIsNotAQuickLook(int stillGapMs, bool moves)
    {
        var looks = new Looks();
        looks.Next(Frame());

        // Big changes, each with a still look after it. Live mode captures again right after OCR: a quick look.
        looks.Next(Frame((BigArea, 1)));
        looks.Next(Frame((BigArea, 1)), stillGapMs);
        looks.Next(Frame((BigArea, 2)), 500 - stillGapMs);
        looks.Next(Frame((BigArea, 2)), stillGapMs);
        LiveChange third = looks.Next(Frame((BigArea, 3)), 500 - stillGapMs);

        Assert.Equal(moves ? LiveChange.Moving : LiveChange.Changed, third);
        Assert.Equal(moves ? BigArea.Length : 0, looks.Tracker.MovingTiles.Count);
    }

    [Fact]
    public void Observe_BigChangesThatAreNotInARow_DoNotMakeTilesAnimated()
    {
        var looks = new Looks();
        looks.Next(Frame());
        int[] all = Enumerable.Range(0, 32).ToArray();

        // A scroll step every 1.5 s, six times: a user who reads and scrolls.
        for (int step = 1; step <= 6; step++)
        {
            Assert.Equal(LiveChange.Changed, looks.Next(Frame((all, step))));
            Assert.True(looks.Tracker.LastWasBigChange);
            Assert.Equal(LiveChange.Unchanged, looks.Next(Frame((all, step))));
            Assert.Equal(LiveChange.Unchanged, looks.Next(Frame((all, step))));
        }

        Assert.Empty(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ASmallTileThatChangesEverySecond_StartsMovingAtTheThirdChange()
    {
        var looks = new Looks();

        // A countdown, seen two times per second: never three changes in a row (T14).
        LiveChange[] results = looks.Run(
            Frame(), Frame(([5], 1)), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 2)), Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 4)));

        Assert.Equal(
            [LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged, LiveChange.Changed, LiveChange.Unchanged,
                LiveChange.Moving, LiveChange.Unchanged, LiveChange.Unchanged],
            results);
        Assert.Equal([new PixelRect(320, 0, 64, 64)], looks.Tracker.MovingTiles);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void Observe_ThreeSmallChanges_AreAnimatedOnlyWithinTheRepeatWindow(int stillLooks, bool moves)
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 1)), Frame(([5], 1)), Frame(([5], 2)));
        for (int look = 0; look < stillLooks; look++)
        {
            looks.Next(Frame(([5], 2)));
        }

        // The changes came at 0.5 s, 2 s and 3.5 s (3 s apart: animated) or 4 s (3.5 s apart: a change).
        Assert.Equal(moves ? LiveChange.Moving : LiveChange.Changed, looks.Next(Frame(([5], 3))));
    }

    [Theory]
    [InlineData(8, false)]
    [InlineData(9, true)]
    public void Observe_MoreThanAQuarterOfTheTilesChange_IsChangedAtOnceAlsoForBlinkingTiles(int tiles, bool big)
    {
        var looks = new Looks();
        int[] blinking = Enumerable.Range(16, tiles).ToArray();
        looks.Run(Frame(), Frame((blinking, 1)), Frame());

        // Each tile goes back to a known state: alone, that is not a change. Exactly a quarter is not a big change.
        LiveChange result = looks.Next(Frame((blinking, 1)));

        Assert.Equal(big ? LiveChange.Changed : LiveChange.Unchanged, result);
        Assert.Equal(big, looks.Tracker.LastWasBigChange);
    }

    [Fact]
    public void Observe_AnimatedTiles_DoNotCountForTheQuarter()
    {
        // 6 animated and 3 blinking tiles change: 9 of 32, but the animated tiles do not count (T14).
        Looks looks = AnimatedAndBlinking();

        Assert.Equal(LiveChange.Unchanged, looks.Next(Frame((Animated, 5), (Blinking, 1))));
        Assert.False(looks.Tracker.LastWasBigChange);
        Assert.Equal(Animated.Length, looks.Tracker.MovingTiles.Count);
    }

    [Fact]
    public void Observe_ABigChange_KeepsTheTileHistories()
    {
        Looks looks = AnimatedAndBlinking();
        int[] quiet = Enumerable.Range(16, 16).ToArray();

        // A scroll beside the video: 16 still tiles change.
        Assert.Equal(LiveChange.Changed, looks.Next(Frame((Animated, 5), (quiet, 1))));
        Assert.True(looks.Tracker.LastWasBigChange);

        // The video tiles are still animated, so the next picture does not count.
        Assert.Equal(Animated.Length, looks.Tracker.MovingTiles.Count);
        Assert.Equal(LiveChange.Unchanged, looks.Next(Frame((Animated, 6), (quiet, 1))));
    }

    [Fact]
    public void Observe_MoreThanAQuarterOfQuietTilesChange_IsChanged()
    {
        var looks = new Looks();
        looks.Next(Frame());

        Assert.Equal(LiveChange.Changed, looks.Next(Frame((Enumerable.Range(10, 9).ToArray(), 1))));
        Assert.True(looks.Tracker.LastWasBigChange);
    }

    [Fact]
    public void Observe_AnAnimatedTileThatIsStillForOneAndAHalfSeconds_GivesSettledOneTime()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));
        Assert.Single(looks.Tracker.MovingTiles);

        LiveChange[] results = looks.Run(Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)));

        Assert.Equal([LiveChange.Unchanged, LiveChange.Unchanged, LiveChange.Settled, LiveChange.Unchanged], results);
        Assert.Empty(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_AnAnimatedTileThatPausesForOneSecond_StaysAnimated()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));

        LiveChange[] results = looks.Run(Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 4)), Frame(([5], 5)));

        Assert.All(results, result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Single(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_TilesThatBecameAnimatedInBigChanges_SettleAfterOneSecond()
    {
        var looks = new Looks();

        // A long scroll: big changes in a row. Then the page is still.
        LiveChange[] scroll = looks.Run(Frame(), Frame((BigArea, 1)), Frame((BigArea, 2)), Frame((BigArea, 3)));
        LiveChange[] still = looks.Run(Frame((BigArea, 3)), Frame((BigArea, 3)), Frame((BigArea, 3)));

        Assert.Equal(LiveChange.Moving, scroll[3]);
        Assert.Equal([LiveChange.Unchanged, LiveChange.Settled, LiveChange.Unchanged], still);
        Assert.Empty(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ASettledTile_NeedsThreeNewChangesToMoveAgain()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)), Frame(([5], 3)));
        Assert.Empty(looks.Tracker.MovingTiles);

        LiveChange[] results = looks.Run(Frame(([5], 4)), Frame(([5], 5)), Frame(([5], 6)));

        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Moving], results);
    }

    [Fact]
    public void Observe_ATimeBeforeTheLastLook_CountsAsTheSameTime()
    {
        var tracker = new LiveChangeTracker();
        tracker.Observe(Frame(), Seconds(0));
        tracker.Observe(Frame(([5], 1)), Seconds(0.5));
        tracker.Observe(Frame(([5], 2)), Seconds(1));

        // The clock went back: the look counts at 1 s. The tile is animated, and its last change is at 1 s.
        Assert.Equal(LiveChange.Moving, tracker.Observe(Frame(([5], 3)), Seconds(0.2)));
        Assert.Equal(LiveChange.Unchanged, tracker.Observe(Frame(([5], 3)), Seconds(2)));
        Assert.Equal(LiveChange.Settled, tracker.Observe(Frame(([5], 3)), Seconds(2.5)));
    }

    [Fact]
    public void Observe_ATooltipThatCloses_IsChanged()
    {
        var looks = new Looks();

        LiveChange[] results = looks.Run(Frame(), Frame(([12], 1)), Frame(([12], 1)), Frame());

        // The return to the old state is a change: the overlay must not keep the words of the tooltip.
        Assert.Equal([LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged, LiveChange.Changed], results);
    }

    [Fact]
    public void Observe_ATileThatStoppedBlinking_CountsItsNextChangeAgain()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(), Frame(([5], 1)));

        // A known state, then still: after 4 frames the history holds one state, so the tile does not blink any more.
        LiveChange[] results = looks.Run(Frame(), Frame(), Frame(), Frame(), Frame(([5], 1)));

        Assert.All(results[..4], result => Assert.Equal(LiveChange.Unchanged, result));
        Assert.Equal(LiveChange.Changed, results[4]);
    }

    [Fact]
    public void Observe_ASlowSlideShow_ChangesForEachSlide()
    {
        var looks = new Looks();
        looks.Next(Frame());

        // Two slides, each for 5 looks (2.5 s): older than the history and slower than the repeat window, so each
        // slide change counts.
        for (int slide = 1; slide <= 4; slide++)
        {
            Assert.Equal(LiveChange.Changed, looks.Next(Frame(([5], slide % 2))));
            for (int cycle = 1; cycle < 5; cycle++)
            {
                Assert.Equal(LiveChange.Unchanged, looks.Next(Frame(([5], slide % 2))));
            }
        }

        Assert.Empty(looks.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_OtherSize_IsChanged()
    {
        var looks = new Looks();
        looks.Next(Frame());

        Assert.Equal(LiveChange.Changed, looks.Next(TileSignature.Of(TestImages.Solid(512, 260, Paper))));
        Assert.Equal(LiveChange.Unchanged, looks.Next(TileSignature.Of(TestImages.Solid(512, 260, Paper))));
        Assert.Equal(40, looks.Tracker.TileCount);
    }

    [Fact]
    public void Reset_TheNextFrameIsChanged()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));

        looks.Tracker.Reset();

        Assert.Empty(looks.Tracker.MovingTiles);
        Assert.Equal(0, looks.Tracker.TileCount);
        Assert.Equal(LiveChange.Changed, looks.Next(Frame(([5], 3))));
        Assert.Equal(LiveChange.Unchanged, looks.Next(Frame(([5], 3))));
    }

    [Fact]
    public void WithoutMovingWords_LeavesOutTheWordsThatTouchAnAnimatedTile()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));
        var quiet = new OcrLineBox([Word(10, 100), Word(60, 100)]);
        var page = new OcrPage(512, 256, [
            new OcrLineBox([Word(10, 10), Word(330, 10)]),
            new OcrLineBox([Word(300, 30)]),
            quiet,
            new OcrLineBox([Word(340, 50)]),
        ]);

        OcrPage result = looks.Tracker.WithoutMovingWords(page);

        // Tile 5 is x 320..383, y 0..63. The word at x 300..339 crosses into it.
        Assert.Equal(2, result.Lines.Count);
        Assert.Equal([Word(10, 10)], result.Lines[0].Words);
        Assert.Same(quiet, result.Lines[1]);
        Assert.Equal((512, 256), (result.Width, result.Height));
    }

    [Fact]
    public void WithoutMovingWords_NoAnimatedTile_ReturnsThePage()
    {
        var looks = new Looks();
        var page = new OcrPage(512, 256, [new OcrLineBox([Word(330, 10)])]);

        Assert.Same(page, looks.Tracker.WithoutMovingWords(page));
        looks.Next(Frame(([5], 1)));
        Assert.Same(page, looks.Tracker.WithoutMovingWords(page));
    }

    [Fact]
    public void Observe_FirstFrame_EveryTileIsChangedAndItIsNotASmallChange()
    {
        var looks = new Looks();

        looks.Next(Frame());

        Assert.Equal(32, looks.Tracker.ChangedTiles.Count);
        Assert.False(looks.Tracker.LastWasSmallChange);
        Assert.False(looks.Tracker.LastWasBigChange);
    }

    [Fact]
    public void Observe_AChangeInOneTile_IsASmallChangeWithThatTile()
    {
        var looks = new Looks();
        looks.Next(Frame());

        Assert.Equal(LiveChange.Changed, looks.Next(Frame(([20], 1))));

        Assert.True(looks.Tracker.LastWasSmallChange);
        Assert.False(looks.Tracker.LastWasBigChange);
        Assert.Equal([new PixelRect(256, 128, 64, 64)], looks.Tracker.ChangedTiles);
    }

    [Fact]
    public void Observe_BigChange_IsNotASmallChange()
    {
        var looks = new Looks();
        looks.Next(Frame());

        Assert.Equal(LiveChange.Changed, looks.Next(Frame((BigArea, 1))));

        Assert.True(looks.Tracker.LastWasBigChange);
        Assert.False(looks.Tracker.LastWasSmallChange);
        Assert.Equal(BigArea.Length, looks.Tracker.ChangedTiles.Count);
    }

    [Fact]
    public void Observe_UnchangedMovingOrBlinking_HasNoChangedTiles()
    {
        // The last look of AnimatedAndBlinking: animated tiles change, blinking tiles show a known state.
        Looks looks = AnimatedAndBlinking();
        Assert.Empty(looks.Tracker.ChangedTiles);
        Assert.False(looks.Tracker.LastWasSmallChange);

        looks.Next(Frame((Animated, 5), (Blinking, 1)));
        Assert.Empty(looks.Tracker.ChangedTiles);
        Assert.False(looks.Tracker.LastWasSmallChange);

        // A tile that starts to move is in MovingTiles, not in ChangedTiles.
        var video = new Looks();
        LiveChange[] results = video.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));
        Assert.Equal(LiveChange.Moving, results[^1]);
        Assert.Empty(video.Tracker.ChangedTiles);
        Assert.False(video.Tracker.LastWasSmallChange);
        Assert.Equal([new PixelRect(320, 0, 64, 64)], video.Tracker.MovingTiles);
    }

    [Fact]
    public void Observe_ChangeInAQuietTileWhileAnotherTileMoves_IsASmallChangeWithOnlyTheQuietTile()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)));

        Assert.Equal(LiveChange.Changed, looks.Next(Frame(([5], 4), ([20], 1))));

        Assert.True(looks.Tracker.LastWasSmallChange);
        Assert.Equal([new PixelRect(256, 128, 64, 64)], looks.Tracker.ChangedTiles);
    }

    [Fact]
    public void Reset_ForgetsTheChangedTiles()
    {
        var looks = new Looks();
        looks.Run(Frame(), Frame(([20], 1)));

        looks.Tracker.Reset();

        Assert.Empty(looks.Tracker.ChangedTiles);
        Assert.False(looks.Tracker.LastWasSmallChange);
    }

    [Fact]
    public void WithoutOldWords_LeavesOutTheWordsOnChangedAndAnimatedTilesAndKeepsTheRest()
    {
        var looks = new Looks();
        // Tile 5 (x 320..383, y 0..63) is animated. Then tile 20 (x 256..319, y 128..191) changes.
        looks.Run(Frame(), Frame(([5], 1)), Frame(([5], 2)), Frame(([5], 3)), Frame(([5], 4), ([20], 1)));
        Assert.True(looks.Tracker.LastWasSmallChange);
        var quiet = new OcrLineBox([Word(10, 100), Word(60, 100)]);
        var page = new OcrPage(512, 256, [
            new OcrLineBox([Word(10, 10), Word(330, 10)]),
            quiet,
            new OcrLineBox([Word(230, 140), Word(400, 140)]),
            new OcrLineBox([Word(270, 150)]),
        ]);

        OcrPage result = looks.Tracker.WithoutOldWords(page);

        // The word at x 230..269 crosses into tile 20; the word at x 270 is inside it; x 330 is on the moving tile.
        Assert.Equal(3, result.Lines.Count);
        Assert.Equal([Word(10, 10)], result.Lines[0].Words);
        Assert.Same(quiet, result.Lines[1]);
        Assert.Equal([Word(400, 140)], result.Lines[2].Words);
        Assert.Equal((512, 256), (result.Width, result.Height));

        // WithoutMovingWords keeps the words on the changed tile: only the word on the moving tile goes.
        Assert.Equal(page.WordCount - 1, looks.Tracker.WithoutMovingWords(page).WordCount);
    }

    [Fact]
    public void WithoutOldWords_NoWordOnAnOldTile_ReturnsThePage()
    {
        var looks = new Looks();
        var page = new OcrPage(512, 256, [new OcrLineBox([Word(10, 10)]), new OcrLineBox([Word(10, 200)])]);
        Assert.Same(page, looks.Tracker.WithoutOldWords(page));

        looks.Next(Frame());
        looks.Next(Frame(([20], 1)));
        Assert.Same(page, looks.Tracker.WithoutOldWords(page));

        looks.Next(Frame(([20], 1)));
        Assert.Same(page, looks.Tracker.WithoutOldWords(page));
    }

    [Fact]
    public void WithoutOldWords_AfterTheFirstFrame_LeavesNoWord()
    {
        var looks = new Looks();
        looks.Next(Frame());
        var page = new OcrPage(512, 256, [new OcrLineBox([Word(10, 10)]), new OcrLineBox([Word(400, 200)])]);

        Assert.Empty(looks.Tracker.WithoutOldWords(page).Lines);
    }

    [Fact]
    public void WithoutOldWords_WordOutsideTheFrame_Stays()
    {
        var looks = new Looks();
        looks.Next(Frame());
        var page = new OcrPage(512, 256, [new OcrLineBox([new OcrWordBox("word", new PixelRect(600, 300, 40, 12))])]);

        Assert.Same(page, looks.Tracker.WithoutOldWords(page));
    }

    [Fact]
    public void Observe_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new LiveChangeTracker().Observe(null!, TimeSpan.Zero));
    }

    /// <summary>Looks after 7 frames: tiles 0..5 are animated (still for no more than 1 s), and tiles 8..10 blink
    /// between state 0 and 1 (now 0). No frame was a big change.</summary>
    private static Looks AnimatedAndBlinking()
    {
        var looks = new Looks();
        LiveChange[] results = looks.Run(
            Frame(),
            Frame((Animated, 1)),
            Frame((Animated, 2)),
            Frame((Animated, 3)),
            Frame((Animated, 3), (Blinking, 1)),
            Frame((Animated, 3), (Blinking, 0)),
            Frame((Animated, 4)));
        Assert.Equal(
            [LiveChange.Changed, LiveChange.Changed, LiveChange.Changed, LiveChange.Moving, LiveChange.Changed, LiveChange.Changed, LiveChange.Unchanged],
            results);
        Assert.Equal(Animated.Length, looks.Tracker.MovingTiles.Count);
        return looks;
    }

    private static TimeSpan Seconds(double seconds) => TimeSpan.FromSeconds(seconds);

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

    /// <summary>Gives frames to a tracker with the time of each look: the first at 0, then one every 500 ms, or
    /// after the gap that the test gives.</summary>
    private sealed class Looks
    {
        private bool _started;

        public LiveChangeTracker Tracker { get; } = new();

        public TimeSpan Now { get; private set; }

        public LiveChange Next(TileSignature frame, double afterMs = 500)
        {
            if (_started)
            {
                Now += TimeSpan.FromMilliseconds(afterMs);
            }

            _started = true;
            return Tracker.Observe(frame, Now);
        }

        public LiveChange[] Run(params TileSignature[] frames) => frames.Select(frame => Next(frame)).ToArray();
    }
}

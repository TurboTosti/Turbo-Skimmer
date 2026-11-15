using System.Globalization;
using System.Runtime.CompilerServices;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// T20: a small change hides only the words on the changed tiles. The overlay shows again at once without them, and
/// the new OCR result shows them again. A big change (more than 25 % of the tiles, a scroll) still conceals the full
/// overlay at once. Most tests use the 640x384 region of the other loop tests: 10 x 6 = 60 tiles of 64 px.
/// </summary>
public sealed class LiveModeLoopSmallChangeTests(ITestOutputHelper output)
{
    private const double OcrMs = 550;

    private static readonly PixelRect Region = new(0, 0, 640, 384);

    /// <summary>A small text block on tile (7, 4): x 448..511, y 256..319.</summary>
    private static readonly PixelRect TextBlock = new(500, 300, 8, 8);

    /// <summary>A second small block on tile (2, 1): x 128..191, y 64..127.</summary>
    private static readonly PixelRect OtherBlock = new(150, 90, 8, 8);

    /// <summary>A quiet word on tile 0.</summary>
    private static readonly OcrWordBox QuietWord = new("Quiet", new PixelRect(20, 20, 40, 12));

    /// <summary>A word on the tile of <see cref="TextBlock"/>.</summary>
    private static readonly OcrWordBox BlockWord = new("Block", new PixelRect(470, 290, 40, 12));

    /// <summary>A word that crosses from tile (6, 4) into the tile of <see cref="TextBlock"/>.</summary>
    private static readonly OcrWordBox CrossWord = new("Cross", new PixelRect(430, 270, 40, 12));

    /// <summary>A word on tiles (5, 4) and (6, 4), beside the tile of <see cref="TextBlock"/>.</summary>
    private static readonly OcrWordBox NeighbourWord = new("Next", new PixelRect(380, 270, 40, 12));

    /// <summary>A word on the tile of <see cref="OtherBlock"/>.</summary>
    private static readonly OcrWordBox OtherWord = new("Other", new PixelRect(140, 100, 40, 12));

    private static readonly OcrWordBox[] AllWords = [QuietWord, NeighbourWord, CrossWord, BlockWord, OtherWord];

    [Fact]
    public void SmallChange_ShowsTheLastResultAgainAtOnceWithoutTheWordsOnTheChangedTileThenTheNewResult()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Loop.Start();
            Assert.Equal(AllWords, RenderedWords(rig));
            rig.Journal.Clear();
            var ocr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = ocr;

            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);

            // The last result shows again before OCR starts, without the words that touch the changed tile.
            Assert.Equal(["capture", "render", "show", "ocr"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal([QuietWord, NeighbourWord, OtherWord], RenderedWords(rig));

            rig.Ocr.Pending = null;
            ocr.SetResult(WordsPage(AllWords));

            Assert.Equal(["capture", "render", "show", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.Equal(AllWords, RenderedWords(rig));
            Assert.Equal(0, rig.Surface.ConcealCount);
            Assert.Equal(0, rig.Loop.DroppedCount);
        });
    }

    [Theory]
    [InlineData(500, 300, 8, 8)]
    [InlineData(100, 140, 90, 20)]
    [InlineData(600, 340, 40, 44)]
    [InlineData(60, 60, 8, 8)]
    public void SmallChange_TheOverlayKeepsEveryWordOfTheUnchangedTilesAndNoWordOfTheChangedTiles(int x, int y, int width, int height)
    {
        StaRunner.Run(() =>
        {
            var block = new PixelRect(x, y, width, height);
            OcrWordBox[] grid = GridWords();
            (LoopRig rig, BlockPage page) = NewRig(grid);
            rig.Loop.Start();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            page.States[block] = 1;
            rig.Clock.AdvanceMs(500);

            PixelRect[] changedTiles = TilesOf(block, Region).ToArray();
            OcrWordBox[] expected = grid.Where(word => !Touches(word, changedTiles)).ToArray();
            Assert.InRange(expected.Length, 1, grid.Length - 1);
            Assert.Equal(expected, RenderedWords(rig));
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void SmallChangeDuringOcr_TheResultShowsWithoutTheWordsOnTheChangedTileAndTheNextCycleReadsThem()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Loop.Start();
            var ocr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = ocr;
            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);
            rig.Journal.Clear();

            // The other block changes while OCR reads the frame. The result is still right on every other tile.
            page.States[OtherBlock] = 1;
            rig.Ocr.Pending = null;
            ocr.SetResult(WordsPage(AllWords));

            Assert.Equal(["capture", "render", "show"], rig.Journal);
            Assert.Equal([QuietWord, NeighbourWord, CrossWord, BlockWord], RenderedWords(rig));
            Assert.Equal(0, rig.Loop.DroppedCount);
            int ocrCalls = rig.Ocr.Calls;

            // The frame does not change, but the words of the changed tile are missing: OCR reads them.
            rig.Journal.Clear();
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.Equal(ocrCalls + 1, rig.Ocr.Calls);
            Assert.Equal(AllWords, RenderedWords(rig));
            Assert.Equal(0, rig.Surface.ConcealCount);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(ocrCalls + 1, rig.Ocr.Calls);
        });
    }

    [Fact]
    public void SmallChangeAtTheLookAfterTheFirstShow_ShowsTheFirstFrameAgainWithoutTheWordsOnTheChangedTile()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            var ocr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = ocr;
            rig.Loop.Start();

            page.States[TextBlock] = 1;
            rig.Ocr.Pending = null;
            ocr.SetResult(WordsPage(AllWords));

            // Before T20, the look after the show concealed the first frame here.
            Assert.Equal(["capture", "ocr", "render", "show", "capture", "render", "show"], rig.Journal);
            Assert.Equal([QuietWord, NeighbourWord, OtherWord], RenderedWords(rig));
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(0, rig.Loop.DroppedCount);

            rig.Clock.AdvanceMs(500);

            Assert.Equal(2, rig.Ocr.Calls);
            Assert.Equal(AllWords, RenderedWords(rig));
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BigChange_ConcealsTheFullOverlayAtOnce(bool scroll)
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Loop.Start();
            rig.Journal.Clear();
            var ocr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = ocr;

            // A scroll changes every tile. The area changes 18 of 60 tiles (30 %), more than a quarter.
            if (scroll)
            {
                page.Seed = 2;
            }
            else
            {
                page.States[new PixelRect(0, 0, 384, 192)] = 1;
            }

            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "conceal", "ocr"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);

            rig.Ocr.Pending = null;
            ocr.SetResult(WordsPage(AllWords));

            Assert.Equal(["capture", "conceal", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
            Assert.Equal(AllWords, RenderedWords(rig));
        });
    }

    [Fact]
    public void BigChangeDuringOcr_DropsTheResultAndConcealsTheFullOverlay()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Loop.Start();
            var ocr = new TaskCompletionSource<OcrPage>();
            rig.Ocr.Pending = ocr;
            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);
            Assert.True(rig.Surface.ShowsPixels);
            rig.Journal.Clear();

            page.States[new PixelRect(0, 0, 384, 192)] = 1;
            rig.Ocr.Pending = null;
            ocr.SetResult(WordsPage(AllWords));

            Assert.Equal(["capture", "conceal"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);
            Assert.Equal(1, rig.Loop.DroppedCount);
        });
    }

    [Fact]
    public void SmallChange_NoShownWordOnTheChangedTile_TheOverlayStaysWithoutARender()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig([QuietWord, NeighbourWord]);
            rig.Loop.Start();
            rig.Journal.Clear();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "ocr"], rig.Journal);
            Assert.True(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void SmallChange_EveryShownWordOnTheChangedTile_ConcealsTheOverlayUntilTheNewResult()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig([BlockWord]);
            rig.Loop.Start();
            rig.Journal.Clear();
            rig.Ocr.Pending = new TaskCompletionSource<OcrPage>();

            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);

            // No word is left to show: nothing of the overlay is right any more.
            Assert.Equal(["capture", "conceal", "ocr"], rig.Journal);
            Assert.False(rig.Surface.ShowsPixels);
        });
    }

    [Fact]
    public void TileThatStartsMoving_ShowsTheOverlayAgainWithoutItsWordsAndNeverConcealsIt()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            // A clock: a new state in each cycle, the same state at the cycle capture and the check capture.
            page.TextState = () => rig.Loop.CycleCount;
            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);
            Assert.Equal(AllWords, RenderedWords(rig));
            rig.Journal.Clear();

            // The third change within 3 s: the tile is animated now (Moving).
            rig.Clock.AdvanceMs(500);

            Assert.Equal(["capture", "render", "show", "ocr", "capture", "render", "show"], rig.Journal);
            Assert.Equal([QuietWord, NeighbourWord, OtherWord], RenderedWords(rig));
            int ocrCalls = rig.Ocr.Calls;

            for (int cycle = 0; cycle < 6; cycle++)
            {
                rig.Clock.AdvanceMs(500);
                Assert.True(rig.Surface.ShowsPixels);
            }

            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.Equal(0, rig.Surface.ConcealCount);
        });
    }

    [Fact]
    public void NoCaptureExclusion_SmallChange_ShowsTheOverlayWithoutTheOldWordsRightAfterTheCapture()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Surface.IsExcludedFromCapture = false;
            rig.Loop.Start();
            rig.Journal.Clear();

            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);

            // The overlay is concealed only during each capture; the old words never come back.
            Assert.Equal(["conceal", "capture", "render", "show", "ocr", "conceal", "capture", "render", "show"], rig.Journal);
            Assert.Equal(AllWords, RenderedWords(rig));
            Assert.Equal([QuietWord, NeighbourWord, OtherWord], rig.Renderer.Pages[^2].Lines.SelectMany(line => line.Words));
        });
    }

    [Fact]
    public void Summary_CountsSmallAndBigChangesAndTheFirstStableFrame()
    {
        StaRunner.Run(() =>
        {
            (LoopRig rig, BlockPage page) = NewRig();
            rig.Loop.Start();
            page.States[TextBlock] = 1;
            rig.Clock.AdvanceMs(500);
            page.States[OtherBlock] = 1;
            rig.Clock.AdvanceMs(500);
            page.Seed = 2;
            rig.Clock.AdvanceMs(500);

            rig.Loop.Stop();

            string line = rig.Log.Entries[^1].Message;
            output.WriteLine(line);
            Assert.Contains("first frame after 0 ms (the start waited 0 ms), first stable frame after 0 ms, 0 results dropped", line, StringComparison.Ordinal);
            // The first frame of a session counts as changed, but it is neither a big nor a small change.
            Assert.Contains("; cycles: 4 changed, 0 unchanged, 0 settled, 0 moving; 1 big changes, 2 small changes; ", line, StringComparison.Ordinal);
        });
    }

    /// <summary>The acceptance test of T20: the dense 2560x1440 synthetic page of the self-test, with a countdown (6 of
    /// 920 tiles) that changes once per second. OCR takes 550 ms of the fake clock, as on the user's PC. The fake OCR
    /// gives the words of the page; a word on a countdown tile carries the countdown state of the frame it read.</summary>
    [Fact]
    public void Dense1440pPageWithACountdown_TheFirstOverlayShowsWithinOneSecondAndIsNeverConcealed()
    {
        StaRunner.Run(() =>
        {
            var region = new PixelRect(0, 0, 2560, 1440);
            var countdownBlock = new PixelRect(1200, 690, 100, 24);
            SyntheticPageResult synthetic = SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 });
            PixelRect[] countdownTiles = TilesOf(countdownBlock, region).ToArray();
            var countdown = new Countdown(synthetic.Pixels, countdownBlock);
            var rig = new LoopRig();
            rig.Screen.Monitor = region;
            rig.Renderer.CountsPageWords = true;
            rig.Frame = _ => countdown.FrameAt(rig.Clock.Now);
            rig.Ocr.Page = pixels =>
            {
                int state = countdown.StateOf(pixels);
                rig.Clock.AdvanceMs(OcrMs);
                return Read(synthetic, countdownTiles, state);
            };
            int quietWords = Read(synthetic, countdownTiles, 0).Lines.SelectMany(line => line.Words).Count(word => !Touches(word, countdownTiles));
            int shows = 0;
            rig.Surface.OnShow = () =>
            {
                shows++;
                OcrWordBox[] shown = rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).ToArray();
                // Each word of an unchanged tile stays. A word on a countdown tile shows only when its OCR read the
                // countdown state that the screen showed at the last capture.
                Assert.Equal(quietWords, shown.Count(word => !Touches(word, countdownTiles)));
                Assert.All(shown.Where(word => Touches(word, countdownTiles)),
                    word => Assert.EndsWith(Tag(countdown.LastCapturedState), word.Text, StringComparison.Ordinal));
            };
            TimeSpan? firstFrame = null;
            rig.Loop.FrameShown += (_, _) => firstFrame ??= rig.Clock.Now;

            rig.Loop.Start();
            RunFor(rig, 6000, () => Assert.True(firstFrame is null || rig.Surface.ShowsPixels, $"The overlay was concealed at {rig.Clock.Now.TotalMilliseconds:F0} ms."));
            int ocrCalls = rig.Ocr.Calls;
            RunFor(rig, 4000, () => Assert.True(rig.Surface.ShowsPixels));
            rig.Loop.Stop();

            string summary = rig.Log.Entries[^1].Message;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Dense 2560x1440 page ({synthetic.Words.Count} words) with a countdown on {countdownTiles.Length} of 920 tiles, OCR {OcrMs:F0} ms: first live overlay after {firstFrame?.TotalMilliseconds:F0} ms; {shows} shows; {rig.Ocr.Calls} OCR calls."));
            output.WriteLine(summary);
            Assert.NotNull(firstFrame);
            Assert.True(firstFrame <= TimeSpan.FromSeconds(1), $"The first live overlay came after {firstFrame?.TotalMilliseconds:F0} ms.");
            Assert.Equal(0, rig.Surface.ConcealCount);
            // The countdown tiles are animated now: OCR stopped, and their words are left out.
            Assert.Equal(ocrCalls, rig.Ocr.Calls);
            Assert.DoesNotContain(rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words), word => Touches(word, countdownTiles));
            Assert.Contains($"first frame after {OcrMs:F0} ms (the start waited 0 ms), first stable frame after {OcrMs:F0} ms, 0 results dropped", summary, StringComparison.Ordinal);
        });
    }

    /// <summary>A rig on <see cref="Region"/> with a <see cref="BlockPage"/>. OCR finds <paramref name="words"/> (default:
    /// <see cref="AllWords"/>), and the renderer counts the words of the page.</summary>
    private static (LoopRig Rig, BlockPage Page) NewRig(OcrWordBox[]? words = null)
    {
        var page = new BlockPage();
        var rig = new LoopRig();
        rig.Screen.Monitor = Region;
        rig.Renderer.CountsPageWords = true;
        rig.Frame = _ => page.Next();
        OcrPage result = WordsPage(words ?? AllWords);
        rig.Ocr.Page = _ => result;
        return (rig, page);
    }

    /// <summary>One line per word.</summary>
    private static OcrPage WordsPage(IEnumerable<OcrWordBox> words) =>
        new(Region.Width, Region.Height, words.Select(word => new OcrLineBox([word])).ToArray());

    /// <summary>A word in each tile, and a word across each vertical tile edge.</summary>
    private static OcrWordBox[] GridWords()
    {
        var words = new List<OcrWordBox>();
        for (int row = 0; row < Region.Height / TileSignature.TileSize; row++)
        {
            for (int column = 0; column < Region.Width / TileSignature.TileSize; column++)
            {
                int x = column * TileSignature.TileSize;
                int y = row * TileSignature.TileSize;
                words.Add(new OcrWordBox("in", new PixelRect(x + 10, y + 20, 40, 12)));
                if (x + TileSignature.TileSize < Region.Width)
                {
                    words.Add(new OcrWordBox("across", new PixelRect(x + 44, y + 40, 40, 12)));
                }
            }
        }

        return words.ToArray();
    }

    /// <summary>The tiles of <paramref name="region"/> that <paramref name="block"/> touches.</summary>
    private static IEnumerable<PixelRect> TilesOf(PixelRect block, PixelRect region)
    {
        int size = TileSignature.TileSize;
        for (int row = block.Y / size; row <= (block.Bottom - 1) / size; row++)
        {
            for (int column = block.X / size; column <= (block.Right - 1) / size; column++)
            {
                yield return new PixelRect(column * size, row * size, size, size).Intersect(region);
            }
        }
    }

    private static bool Touches(OcrWordBox word, IEnumerable<PixelRect> tiles) =>
        tiles.Any(tile => !tile.Intersect(word.Bounds).IsEmpty);

    /// <summary>The words of the last render.</summary>
    private static OcrWordBox[] RenderedWords(LoopRig rig) =>
        rig.Renderer.Pages[^1].Lines.SelectMany(line => line.Words).ToArray();

    /// <summary>The fake OCR result of the synthetic page: its words, line by line. A word on a countdown tile
    /// carries the countdown state of the frame (<see cref="Tag"/>).</summary>
    private static OcrPage Read(SyntheticPageResult page, PixelRect[] countdownTiles, int state) =>
        new(page.Pixels.Width, page.Pixels.Height, page.Words
            .GroupBy(word => word.Line)
            .Select(line => new OcrLineBox(line.Select(word =>
            {
                var box = new OcrWordBox(word.Text, word.InkBox);
                return Touches(box, countdownTiles) ? box with { Text = word.Text + Tag(state) } : box;
            }).ToArray()))
            .ToArray());

    private static string Tag(int state) => string.Create(CultureInfo.InvariantCulture, $"@{state}");

    /// <summary>Moves the fake clock in steps of 100 ms for <paramref name="milliseconds"/>, and runs
    /// <paramref name="check"/> after each step.</summary>
    private static void RunFor(LoopRig rig, double milliseconds, Action check)
    {
        TimeSpan end = rig.Clock.Now + TimeSpan.FromMilliseconds(milliseconds);
        while (rig.Clock.Now < end)
        {
            rig.Clock.AdvanceMs(100);
            check();
        }
    }

    /// <summary>A noise page with blocks. Each block has a state (0: the page itself); the test sets the states.</summary>
    private sealed class BlockPage
    {
        /// <summary>The page under the blocks: another seed is a scroll.</summary>
        public int Seed { get; set; } = 1;

        /// <summary>The state of each block.</summary>
        public Dictionary<PixelRect, int> States { get; } = [];

        /// <summary>Null, or the state of <see cref="TextBlock"/> in each capture (it wins over <see cref="States"/>).</summary>
        public Func<int>? TextState { get; set; }

        public PixelBuffer Next()
        {
            PixelBuffer frame = TestFrames.Page(Region.Width, Region.Height, Seed);
            foreach ((PixelRect block, int state) in States)
            {
                frame = TestFrames.WithBlock(frame, block, state);
            }

            return TextState is null ? frame : TestFrames.WithBlock(frame, TextBlock, TextState());
        }
    }

    /// <summary>The synthetic page with a countdown block that shows a new state each second. It makes one frame per
    /// state, and knows the state of each frame it gave (weakly, so old 1440p frames can go).</summary>
    private sealed class Countdown(PixelBuffer page, PixelRect block)
    {
        private readonly ConditionalWeakTable<PixelBuffer, object> _states = new();
        private PixelBuffer? _frame;
        private int _state;

        /// <summary>The countdown state of the last frame that <see cref="FrameAt"/> gave.</summary>
        public int LastCapturedState { get; private set; }

        public PixelBuffer FrameAt(TimeSpan now)
        {
            int state = 1 + (int)(now.TotalMilliseconds / 1000);
            if (_frame is null || state != _state)
            {
                _frame = TestFrames.WithBlock(page, block, state);
                _state = state;
                _states.AddOrUpdate(_frame, state);
            }

            LastCapturedState = state;
            return _frame;
        }

        public int StateOf(PixelBuffer frame) =>
            _states.TryGetValue(frame, out object? state) ? (int)state : throw new InvalidOperationException("OCR read a frame that the countdown did not give.");
    }
}

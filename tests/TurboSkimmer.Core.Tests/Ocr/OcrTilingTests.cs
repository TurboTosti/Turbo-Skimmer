using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Core.Tests.Ocr;

public sealed class OcrTilingTests
{
    private const int Max = 2600;

    [Theory]
    [InlineData(2560, 1440)]
    [InlineData(1920, 1080)]
    [InlineData(2600, 2600)]
    [InlineData(1, 1)]
    [InlineData(2600, 1)]
    public void Plan_ImageFits_GivesOneTileForTheWholeImage(int width, int height)
    {
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(width, height, Max);

        OcrTile tile = Assert.Single(tiles);
        Assert.Equal(new PixelRect(0, 0, width, height), tile.Rect);
        Assert.Equal(tile.Rect, tile.Core);
    }

    [Fact]
    public void Plan_4kAtMax2600_GivesTwoTilesSideBySide()
    {
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(3840, 2160, Max);

        Assert.Equal(2, tiles.Count);
        // n = ceil((3840 − 128) / (2600 − 128)) = 2; size = ceil((3840 + 128) / 2) = 1984.
        Assert.Equal(new PixelRect(0, 0, 1984, 2160), tiles[0].Rect);
        Assert.Equal(new PixelRect(1856, 0, 1984, 2160), tiles[1].Rect);
        Assert.Equal(PixelRect.FromLTRB(0, 0, 1920, 2160), tiles[0].Core);
        Assert.Equal(PixelRect.FromLTRB(1920, 0, 3840, 2160), tiles[1].Core);
    }

    [Theory]
    [InlineData(3840, 2160, 2600, 128, 2, 1)]
    [InlineData(7680, 4320, 2600, 128, 4, 2)]
    [InlineData(2601, 2601, 2600, 128, 2, 2)]
    [InlineData(5120, 1440, 2600, 128, 3, 1)]
    [InlineData(5000, 300, 1000, 128, 6, 1)]
    [InlineData(3840, 2160, 1000, 128, 5, 3)]
    [InlineData(1000, 10000, 600, 50, 2, 19)]
    [InlineData(2561, 7, 2560, 0, 2, 1)]
    [InlineData(10, 10, 3, 2, 8, 8)]
    [InlineData(4000, 100, 2600, 2000, 4, 1)]
    public void Plan_ImageTooLarge_GivesFewestFittingTilesThatPartitionTheImage(
        int width, int height, int max, int overlap, int columns, int rows)
    {
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(width, height, max, overlap);

        Assert.Equal(columns * rows, tiles.Count);
        AssertFewest(width, max, overlap, columns);
        AssertFewest(height, max, overlap, rows);
        var image = new PixelRect(0, 0, width, height);
        foreach (OcrTile tile in tiles)
        {
            Assert.True(tile.Rect.Width <= max && tile.Rect.Height <= max, $"Tile {tile.Rect} is larger than {max}.");
            Assert.True(image.Contains(tile.Rect), $"Tile {tile.Rect} is outside the image.");
            Assert.True(tile.Rect.Contains(tile.Core), $"Core {tile.Core} is outside its tile {tile.Rect}.");
        }

        AssertPartition(image, tiles);
        AssertOverlapsAndCoreEdges(tiles, columns, rows, overlap);
    }

    [Fact]
    public void Plan_Grid_IsRowByRowFromTopLeft()
    {
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(3840, 2160, 1000);

        for (int i = 1; i < tiles.Count; i++)
        {
            OcrTile previous = tiles[i - 1];
            OcrTile current = tiles[i];
            bool sameRow = current.Rect.Y == previous.Rect.Y;
            Assert.True(sameRow ? current.Rect.X > previous.Rect.X : current.Rect.Y > previous.Rect.Y && current.Rect.X == 0);
        }
    }

    [Theory]
    [InlineData(0, 10, 100, 10)]
    [InlineData(10, 0, 100, 10)]
    [InlineData(10, 10, 0, 0)]
    [InlineData(10, 10, 100, -1)]
    [InlineData(10, 10, 100, 100)]
    [InlineData(10, 10, 100, 150)]
    public void Plan_InvalidArguments_Throw(int width, int height, int max, int overlap)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OcrTiling.Plan(width, height, max, overlap));
    }

    [Fact]
    public void Merge_OneTile_KeepsEveryWordInImageCoordinates()
    {
        OcrTile tile = Assert.Single(OcrTiling.Plan(2560, 1440, Max));
        var page = new OcrPage(2560, 1440,
        [
            Line(Word("left", 0, 0, 40, 20), Word("edge", 2520, 0, 40, 20)),
            Line(Word("bottom", 100, 1420, 60, 20)),
        ]);

        OcrPage merged = OcrTiling.Merge(2560, 1440, [(tile, page)]);

        Assert.Equal(page, merged);
    }

    [Fact]
    public void Merge_WordInOverlap_AppearsExactlyOnce()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        // The word lies in the overlap 1856..1984, left of the Core edge 1920: both tiles see all of it.
        PixelRect word = new(1880, 500, 30, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("overlap", word))),
            (right, PageInTile(right, Word("overlap", word))),
        ]);

        OcrWordBox kept = Assert.Single(merged.Lines.SelectMany(line => line.Words));
        Assert.Equal(word, kept.Bounds);
        Assert.Equal(3840, merged.Width);
        Assert.Equal(2160, merged.Height);
    }

    [Fact]
    public void Merge_WordOnCoreEdge_GoesToTheTileHoldingItsCentre()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        PixelRect leftOwned = new(1890, 100, 59, 20); // centre x 1919: left Core
        PixelRect rightOwned = new(1890, 200, 60, 20); // centre x 1920: right Core

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("a", leftOwned), Word("b", rightOwned))),
            (right, PageInTile(right, Word("a", leftOwned), Word("b", rightOwned))),
        ]);

        Assert.Equal(2, merged.Lines.Count);
        Assert.Equal(leftOwned, Assert.Single(merged.Lines[0].Words).Bounds);
        Assert.Equal(rightOwned, Assert.Single(merged.Lines[1].Words).Bounds);
    }

    [Fact]
    public void Merge_WordCutAtInnerTileEdge_IsDroppedAndTheCompleteCopyKept()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        // The real word is 1960..2010. The left tile ends at 1984 and sees only 1960..1984.
        var cut = new PixelRect(1960, 300, 1984 - 1960, 20);
        var complete = new PixelRect(1960, 300, 50, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("cu", cut))),
            (right, PageInTile(right, Word("cut", complete))),
        ]);

        OcrWordBox kept = Assert.Single(merged.Lines.SelectMany(line => line.Words));
        Assert.Equal("cut", kept.Text);
        Assert.Equal(complete, kept.Bounds);
    }

    [Theory]
    [InlineData(1780, 100, 204, 20)] // ends at the right edge (1984) of the left tile, centre 1882 in its Core
    [InlineData(1700, 100, 300, 20)] // reaches past the right edge, centre 1850 in its Core
    public void Merge_WordTouchingInnerEdgeWithCentreInCore_IsDropped(int x, int y, int w, int h)
    {
        (OcrTile left, _) = TwoTiles();
        var word = new PixelRect(x, y, w, h);
        Assert.True(left.Core.Contains(word.Center));

        OcrPage merged = OcrTiling.Merge(3840, 2160, [(left, PageInTile(left, Word("long", word)))]);

        Assert.Empty(merged.Lines);
    }

    [Theory]
    [InlineData(0, 0, 50, 20)]
    [InlineData(0, 2140, 50, 20)]
    [InlineData(1000, 0, 50, 20)]
    public void Merge_WordTouchingImageEdge_IsKept(int x, int y, int w, int h)
    {
        (OcrTile left, _) = TwoTiles();
        var word = new PixelRect(x, y, w, h);

        OcrPage merged = OcrTiling.Merge(3840, 2160, [(left, PageInTile(left, Word("edge", word)))]);

        Assert.Equal(word, Assert.Single(Assert.Single(merged.Lines).Words).Bounds);
    }

    [Fact]
    public void Merge_RightImageEdgeInRightTile_IsKept()
    {
        (_, OcrTile right) = TwoTiles();
        var word = new PixelRect(3790, 1000, 50, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160, [(right, PageInTile(right, Word("end", word)))]);

        Assert.Equal(word, Assert.Single(Assert.Single(merged.Lines).Words).Bounds);
    }

    [Fact]
    public void Merge_LinesWithoutKeptWords_AreDropped()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        OcrPage leftPage = PageInTile(left, Word("keep", 100, 100, 40, 20));
        leftPage = leftPage with
        {
            Lines = [.. leftPage.Lines, new OcrLineBox([]), Line(Word("theirs", Local(left, new PixelRect(1930, 400, 30, 20))))],
        };

        OcrPage merged = OcrTiling.Merge(3840, 2160, [(left, leftPage), (right, new OcrPage(1984, 2160, []))]);

        OcrLineBox line = Assert.Single(merged.Lines);
        Assert.Equal("keep", line.Text);
    }

    [Fact]
    public void Merge_LineAcrossCoreEdge_KeepsEachWordOnceInTwoLines()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        OcrWordBox[] words =
        [
            Word("one", 1860, 700, 25, 20),
            Word("two", 1895, 700, 20, 20),
            Word("three", 1925, 700, 40, 20),
        ];

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, words)),
            (right, PageInTile(right, words)),
        ]);

        Assert.Equal(new[] { "one two", "three" }, merged.Lines.Select(line => line.Text));
    }

    [Theory]
    [InlineData(3840, 2160, 2600, 128, 1)]
    [InlineData(3840, 2160, 1000, 128, 2)]
    [InlineData(7680, 4320, 2600, 128, 3)]
    [InlineData(5000, 3000, 800, 200, 4)]
    public void Merge_SimulatedOcrOfEveryTile_GivesEveryWordExactlyOnce(int width, int height, int max, int overlap, int seed)
    {
        // Words narrower and lower than the overlap. Each tile "sees" the part of each word inside it.
        List<OcrWordBox> words = RandomWords(width, height, maxWordWidth: Math.Min(100, overlap - 1), seed);
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(width, height, max, overlap);
        var results = tiles.Select(tile => (tile, SimulateOcr(tile, words))).ToList();

        OcrPage merged = OcrTiling.Merge(width, height, results);

        Assert.True(tiles.Count > 1);
        Assert.Equal(Sorted(words), Sorted(merged.Lines.SelectMany(line => line.Words)));
    }

    // The left Core ends at 1920 (exclusive). A 40 px word has its centre at x + 20. Each tile gives the word a
    // slightly different box, as Windows OCR does. "left"/"right" says which copy the merge keeps.
    [Theory]
    [InlineData(1919, 1920, "left")] // each centre 1 px inside its own Core: both tiles own it
    [InlineData(1920, 1919, "left")] // each centre on the other side of the Core edge: no tile owns it strictly
    [InlineData(1921, 1918, "left")] // each centre 2 px outside its own Core
    [InlineData(1919, 1919, "left")] // left owns it; right sees it 1 px outside its Core
    [InlineData(1920, 1920, "right")] // centre on the Core edge: right owns it; left sees it 1 px outside
    [InlineData(1921, 1921, "right")] // 1 px inside the right Core
    [InlineData(1922, 1920, "right")] // left sees it 3 px outside its Core: only the right copy counts
    [InlineData(1917, 1917, "left")] // right sees it 3 px outside its Core: only the left copy counts
    public void Merge_WordNearCoreEdgeWithDifferentBoxesPerTile_AppearsExactlyOnce(int leftCentre, int rightCentre, string kept)
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        var leftBox = new PixelRect(leftCentre - 20, 500, 40, 20);
        var rightBox = new PixelRect(rightCentre - 20, 501, 40, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("seam", leftBox))),
            (right, PageInTile(right, Word("seam", rightBox))),
        ]);

        OcrWordBox word = Assert.Single(merged.Lines.SelectMany(line => line.Words));
        Assert.Equal("seam", word.Text);
        Assert.Equal(kept == "left" ? leftBox : rightBox, word.Bounds);
    }

    [Theory]
    [InlineData(1910, 2)] // IoU 20 / 40 = 0.5: not above the limit, so two words
    [InlineData(1908, 1)] // IoU 22 / 38 = 0.58: one word
    [InlineData(1905, 1)] // IoU 25 / 35 = 0.71: one word
    public void Merge_SameTextFromTwoTiles_IsOneWordOnlyAboveTheIouLimit(int rightX, int expectedWords)
    {
        (OcrTile left, OcrTile right) = TwoTiles();

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("on", 1900, 500, 30, 20))),
            (right, PageInTile(right, Word("on", rightX, 500, 30, 20))),
        ]);

        Assert.Equal(expectedWords, merged.WordCount);
    }

    [Fact]
    public void Merge_DifferentTextWithTheSameBox_KeepsBoth()
    {
        // The rule needs the same text. OCR that reads a word differently in two tiles gives two words.
        (OcrTile left, OcrTile right) = TwoTiles();
        var box = new PixelRect(1900, 500, 40, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, Word("cart", box))),
            (right, PageInTile(right, Word("cat", box))),
        ]);

        Assert.Equal(["cart", "cat"], merged.Lines.SelectMany(line => line.Words).Select(word => word.Text));
    }

    [Fact]
    public void Merge_SameTextTwiceInOneTile_KeepsBoth()
    {
        (OcrTile left, _) = TwoTiles();
        var box = new PixelRect(100, 100, 40, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160, [(left, PageInTile(left, Word("the", box), Word("the", box)))]);

        Assert.Equal(2, merged.WordCount);
    }

    [Fact]
    public void Merge_DuplicateRemoved_LeavesTheOtherWordsOfItsLine()
    {
        (OcrTile left, OcrTile right) = TwoTiles();
        OcrWordBox before = Word("before", 1850, 500, 60, 20);
        OcrWordBox seam = Word("seam", 1899, 500, 40, 20); // centre 1919: left owns it
        OcrWordBox after = Word("after", 1945, 500, 50, 20);

        OcrPage merged = OcrTiling.Merge(3840, 2160,
        [
            (left, PageInTile(left, before, seam, after)),
            (right, PageInTile(right, before, seam, after)),
        ]);

        Assert.Equal(new[] { "before seam", "after" }, merged.Lines.Select(line => line.Text));
    }

    [Theory]
    [InlineData(3840, 2160, 2600, 128, 11)]
    [InlineData(3840, 2160, 1000, 128, 12)]
    [InlineData(5000, 3000, 800, 200, 13)]
    [InlineData(3000, 1400, 2000, 512, 14)]
    public void Merge_SimulatedOcrWithBoxesOff1PxPerTile_GivesEveryWordExactlyOnce(int width, int height, int max, int overlap, int seed)
    {
        // Each tile moves each box by -1, 0 or +1 px in x and y, like small OCR differences between tiles.
        List<OcrWordBox> words = RandomWords(width, height, maxWordWidth: Math.Min(100, overlap - 1), seed);
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(width, height, max, overlap);
        var random = new Random(seed);
        var results = tiles.Select(tile => (tile, SimulateOcr(tile, [.. words.Select(word => Jitter(word, random))]))).ToList();

        OcrPage merged = OcrTiling.Merge(width, height, results);

        Assert.True(tiles.Count > 1);
        Assert.Equal(words.Select(word => word.Text).Order(StringComparer.Ordinal),
            merged.Lines.SelectMany(line => line.Words).Select(word => word.Text).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData(0, 0, 10, 10, 0, 0, 10, 10, 1.0)]
    [InlineData(0, 0, 10, 10, 10, 0, 10, 10, 0.0)]
    [InlineData(0, 0, 10, 10, 5, 0, 10, 10, 50.0 / 150.0)]
    [InlineData(0, 0, 10, 10, 0, 0, 5, 10, 0.5)]
    [InlineData(0, 0, 0, 0, 0, 0, 0, 0, 0.0)]
    public void IntersectionOverUnion_Boxes_GivesSharedAreaOverCoveredArea(
        int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh, double expected)
    {
        double iou = OcrTiling.IntersectionOverUnion(new PixelRect(ax, ay, aw, ah), new PixelRect(bx, by, bw, bh));

        Assert.Equal(expected, iou, 9);
    }

    [Fact]
    public void Merge_NullArguments_Throw()
    {
        (OcrTile left, _) = TwoTiles();

        Assert.Throws<ArgumentNullException>(() => OcrTiling.Merge(10, 10, null!));
        Assert.Throws<ArgumentNullException>(() => OcrTiling.Merge(10, 10, [(left, null!)]));
    }

    private static (OcrTile Left, OcrTile Right) TwoTiles()
    {
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(3840, 2160, Max);
        return (tiles[0], tiles[1]);
    }

    private static OcrWordBox Word(string text, int x, int y, int w, int h) => new(text, new PixelRect(x, y, w, h));

    private static OcrWordBox Word(string text, PixelRect bounds) => new(text, bounds);

    private static OcrLineBox Line(params OcrWordBox[] words) => new(words);

    private static PixelRect Local(OcrTile tile, PixelRect imageRect) => imageRect.Offset(-tile.Rect.X, -tile.Rect.Y);

    private static OcrWordBox Jitter(OcrWordBox word, Random random) =>
        word with { Bounds = word.Bounds.Offset(random.Next(-1, 2), random.Next(-1, 2)) };

    /// <summary>A tile page with one line: the given image-coordinate words moved into tile coordinates.</summary>
    private static OcrPage PageInTile(OcrTile tile, params OcrWordBox[] imageWords) =>
        new(tile.Rect.Width, tile.Rect.Height, [Line([.. imageWords.Select(w => w with { Bounds = Local(tile, w.Bounds) })])]);

    /// <summary>What an OCR engine returns for a tile: every word that is at least partly inside, cut to the tile.</summary>
    private static OcrPage SimulateOcr(OcrTile tile, List<OcrWordBox> words)
    {
        var lines = new List<OcrLineBox>();
        foreach (IGrouping<int, OcrWordBox> row in words.GroupBy(w => w.Bounds.Y / 50))
        {
            OcrWordBox[] visible =
            [
                .. row.Where(w => w.Bounds.IntersectsWith(tile.Rect))
                      .Select(w => w with { Bounds = Local(tile, w.Bounds.Intersect(tile.Rect)) }),
            ];
            if (visible.Length > 0)
            {
                lines.Add(new OcrLineBox(visible));
            }
        }

        return new OcrPage(tile.Rect.Width, tile.Rect.Height, lines);
    }

    /// <summary>Non-overlapping words in rows of 50 px, 20..maxWordWidth wide and 10..40 high.</summary>
    private static List<OcrWordBox> RandomWords(int width, int height, int maxWordWidth, int seed)
    {
        var random = new Random(seed);
        var words = new List<OcrWordBox>();
        for (int rowTop = 2; rowTop + 45 <= height; rowTop += 50)
        {
            int x = random.Next(0, 10);
            while (true)
            {
                int w = random.Next(20, maxWordWidth + 1);
                int h = random.Next(10, 41);
                if (x + w > width)
                {
                    break;
                }

                words.Add(new OcrWordBox($"w{words.Count}", new PixelRect(x, rowTop + random.Next(0, 45 - h + 1), w, h)));
                x += w + random.Next(3, 30);
            }
        }

        return words;
    }

    private static List<string> Sorted(IEnumerable<OcrWordBox> words) =>
        [.. words.Select(w => $"{w.Text} {w.Bounds}").Order(StringComparer.Ordinal)];

    /// <summary>One tile fewer along the axis would not cover it with tiles of at most <paramref name="max"/> px.</summary>
    private static void AssertFewest(int length, int max, int overlap, int count)
    {
        if (count == 1)
        {
            Assert.True(length <= max);
            return;
        }

        long fewerCovers = ((long)(count - 1) * max) - ((long)(count - 2) * overlap);
        Assert.True(fewerCovers < length, $"{count - 1} tiles of {max} px would cover {length} px.");
    }

    /// <summary>The Core rects lie in the image, do not overlap, and their areas add up to the image area.</summary>
    private static void AssertPartition(PixelRect image, IReadOnlyList<OcrTile> tiles)
    {
        long area = 0;
        for (int i = 0; i < tiles.Count; i++)
        {
            Assert.True(image.Contains(tiles[i].Core), $"Core {tiles[i].Core} is outside the image.");
            area += tiles[i].Core.Area;
            for (int j = i + 1; j < tiles.Count; j++)
            {
                Assert.False(tiles[i].Core.IntersectsWith(tiles[j].Core), $"Cores {tiles[i].Core} and {tiles[j].Core} overlap.");
            }
        }

        Assert.Equal(image.Area, area);
    }

    /// <summary>Neighbours overlap by at least <paramref name="overlap"/> px, and the Core edge between them lies
    /// in the middle of the overlap.</summary>
    private static void AssertOverlapsAndCoreEdges(IReadOnlyList<OcrTile> tiles, int columns, int rows, int overlap)
    {
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                OcrTile tile = tiles[(row * columns) + column];
                Assert.True(tile.Rect.Width == tiles[0].Rect.Width && tile.Rect.Height == tiles[0].Rect.Height);
                if (column + 1 < columns)
                {
                    OcrTile next = tiles[(row * columns) + column + 1];
                    AssertEdge(tile.Rect.Right, next.Rect.X, tile.Core.Right, next.Core.X, overlap);
                }

                if (row + 1 < rows)
                {
                    OcrTile below = tiles[((row + 1) * columns) + column];
                    AssertEdge(tile.Rect.Bottom, below.Rect.Y, tile.Core.Bottom, below.Core.Y, overlap);
                }
            }
        }
    }

    private static void AssertEdge(int firstEnd, int secondStart, int firstCoreEnd, int secondCoreStart, int overlap)
    {
        Assert.True(firstEnd - secondStart >= overlap, $"Overlap {firstEnd - secondStart} is smaller than {overlap}.");
        Assert.Equal(firstCoreEnd, secondCoreStart);
        double middle = (firstEnd + secondStart) / 2.0;
        Assert.InRange(firstCoreEnd, middle - 0.5, middle + 0.5);
    }
}

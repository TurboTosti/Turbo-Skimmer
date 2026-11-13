using TurboSkimmer.Geometry;

namespace TurboSkimmer.Ocr;

/// <summary>One OCR tile of a large image.</summary>
/// <param name="Rect">The part of the image that the OCR engine reads, in image pixels.</param>
/// <param name="Core">The part of <paramref name="Rect"/> that owns the words: the Core rects of all tiles
/// partition the image, so each word belongs to exactly one tile.</param>
public readonly record struct OcrTile(PixelRect Rect, PixelRect Core);

/// <summary>
/// Splits images larger than the OCR engine's limit into overlapping tiles, and merges the tile results (D6).
/// </summary>
/// <remarks>
/// <para>A word in an overlap appears in two tile results. The merge keeps it from the tile whose Core rect
/// holds the centre of the word box. A word that touches a tile edge inside the image is cut by that edge, so
/// the merge drops that copy. Each Core edge lies in the middle of an overlap, so a word that is narrower and
/// lower than the overlap never touches an inner edge of the tile that owns it. A longer word at a Core edge
/// can be cut in both tiles and is then lost: choose the overlap larger than the widest expected word.</para>
/// <para>Windows OCR can give the same word a slightly different box in two tiles. With a strict Core rule, a
/// word whose centre is about 1 px from a Core edge then appears two times or not at all. So the merge keeps a
/// word when its centre is in the Core rect grown by <see cref="CoreTolerance"/> pixels, and then removes
/// duplicates: two words from different tiles with the same text and boxes with an IoU above
/// <see cref="DuplicateIou"/> are one word (T3 review, PLAN.md "Notes for later tasks").</para>
/// </remarks>
public static class OcrTiling
{
    /// <summary>The default overlap in pixels between neighbouring tiles.</summary>
    public const int DefaultOverlap = 128;

    /// <summary>A word centre may lie this many pixels outside a tile's Core rect, and the tile still keeps
    /// the word. The duplicate removal then drops the second copy.</summary>
    public const int CoreTolerance = 2;

    /// <summary>Two words from different tiles with the same text are one word when the area their boxes
    /// share, divided by the area they cover together (IoU), is above this value.</summary>
    public const double DuplicateIou = 0.5;

    /// <summary>Plans the tiles for an image.</summary>
    /// <param name="width">The image width in pixels, at least 1.</param>
    /// <param name="height">The image height in pixels, at least 1.</param>
    /// <param name="maxDimension">The largest width and height the OCR engine accepts
    /// (<c>OcrEngine.MaxImageDimension</c>).</param>
    /// <param name="overlap">The minimum overlap of neighbouring tiles, smaller than <paramref name="maxDimension"/>.</param>
    /// <returns>One tile when both sides fit. Otherwise the grid with the fewest tiles that each fit, row by row
    /// from the top left. All tiles have the same size.</returns>
    public static IReadOnlyList<OcrTile> Plan(int width, int height, int maxDimension, int overlap = DefaultOverlap)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDimension, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(overlap);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(overlap, maxDimension);

        AxisSpan[] columns = SplitAxis(width, maxDimension, overlap);
        AxisSpan[] rows = SplitAxis(height, maxDimension, overlap);
        var tiles = new OcrTile[columns.Length * rows.Length];
        int index = 0;
        foreach (AxisSpan row in rows)
        {
            foreach (AxisSpan column in columns)
            {
                var rect = new PixelRect(column.Start, row.Start, column.Length, row.Length);
                PixelRect core = PixelRect.FromLTRB(column.CoreStart, row.CoreStart, column.CoreEnd, row.CoreEnd);
                tiles[index++] = new OcrTile(rect, core);
            }
        }

        return tiles;
    }

    /// <summary>Merges the OCR results of the tiles into one page in image coordinates.</summary>
    /// <param name="width">The image width in pixels.</param>
    /// <param name="height">The image height in pixels.</param>
    /// <param name="results">Each tile with its OCR page. The page uses tile coordinates: (0, 0) is the top
    /// left of <see cref="OcrTile.Rect"/>.</param>
    /// <returns>A page of the image size. It keeps a word when the centre of its box is in the tile's Core rect
    /// grown by <see cref="CoreTolerance"/> pixels and its box does not touch a tile edge inside the image. Of two
    /// duplicates from different tiles it keeps the copy whose centre is in its own tile's Core rect, else the
    /// copy from the earlier tile. The lines keep the tile order. Lines without words are dropped.</returns>
    public static OcrPage Merge(int width, int height, IEnumerable<(OcrTile Tile, OcrPage Page)> results)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentNullException.ThrowIfNull(results);

        var lines = new List<List<Candidate>>();
        int tileCount = 0;
        foreach ((OcrTile tile, OcrPage page) in results)
        {
            ArgumentNullException.ThrowIfNull(page, nameof(results));
            AddCandidates(lines, tile, tileCount++, page, width, height);
        }

        if (tileCount > 1)
        {
            MarkDuplicates(lines);
        }

        var merged = new List<OcrLineBox>(lines.Count);
        foreach (List<Candidate> line in lines)
        {
            OcrWordBox[] kept = [.. line.Where(candidate => !candidate.IsDuplicate).Select(candidate => candidate.Word)];
            if (kept.Length > 0)
            {
                merged.Add(new OcrLineBox(kept));
            }
        }

        return new OcrPage(width, height, merged);
    }

    /// <summary>The IoU of two boxes: the area they share divided by the area they cover together. 0 when both
    /// are empty.</summary>
    public static double IntersectionOverUnion(PixelRect a, PixelRect b)
    {
        long shared = a.Intersect(b).Area;
        long union = a.Area + b.Area - shared;
        return union == 0 ? 0 : (double)shared / union;
    }

    /// <summary>Adds the lines of one tile page, in image coordinates, with the words that the tile may keep.</summary>
    private static void AddCandidates(List<List<Candidate>> lines, OcrTile tile, int tileIndex, OcrPage page, int width, int height)
    {
        PixelRect grownCore = tile.Core.Inflate(CoreTolerance, CoreTolerance);
        foreach (OcrLineBox line in page.Offset(tile.Rect.X, tile.Rect.Y).Lines)
        {
            var kept = new List<Candidate>(line.Words.Count);
            foreach (OcrWordBox word in line.Words)
            {
                PixelPoint centre = word.Bounds.Center;
                if (grownCore.Contains(centre) && !TouchesInnerEdge(tile.Rect, word.Bounds, width, height))
                {
                    kept.Add(new Candidate(word, tileIndex, tile.Core.Contains(centre)));
                }
            }

            if (kept.Count > 0)
            {
                lines.Add(kept);
            }
        }
    }

    /// <summary>Marks the second copy of each word that two tiles both kept: the same text and an IoU above
    /// <see cref="DuplicateIou"/>. Two words of one tile are never duplicates.</summary>
    private static void MarkDuplicates(List<List<Candidate>> lines)
    {
        var byText = new Dictionary<string, List<Candidate>>(StringComparer.Ordinal);
        foreach (Candidate candidate in lines.SelectMany(line => line))
        {
            if (!byText.TryGetValue(candidate.Word.Text, out List<Candidate>? sameText))
            {
                sameText = [];
                byText.Add(candidate.Word.Text, sameText);
            }

            sameText.Add(candidate);
        }

        foreach (List<Candidate> sameText in byText.Values)
        {
            for (int i = 0; i < sameText.Count; i++)
            {
                for (int j = i + 1; j < sameText.Count && !sameText[i].IsDuplicate; j++)
                {
                    MarkIfDuplicate(sameText[i], sameText[j]);
                }
            }
        }
    }

    /// <summary>Marks one of two same-text words as the duplicate when they come from different tiles and their
    /// boxes overlap enough. It keeps the copy that its own tile owns by the strict Core rule, else the first.</summary>
    private static void MarkIfDuplicate(Candidate first, Candidate second)
    {
        if (second.IsDuplicate || first.TileIndex == second.TileIndex ||
            IntersectionOverUnion(first.Word.Bounds, second.Word.Bounds) <= DuplicateIou)
        {
            return;
        }

        if (second.InStrictCore && !first.InStrictCore)
        {
            first.IsDuplicate = true;
        }
        else
        {
            second.IsDuplicate = true;
        }
    }

    /// <summary>True when the word box reaches a tile edge that is not an image edge. The OCR engine saw only
    /// part of such a word.</summary>
    private static bool TouchesInnerEdge(PixelRect tile, PixelRect word, int width, int height) =>
        (tile.X > 0 && word.X <= tile.X) ||
        (tile.Y > 0 && word.Y <= tile.Y) ||
        (tile.Right < width && word.Right >= tile.Right) ||
        (tile.Bottom < height && word.Bottom >= tile.Bottom);

    /// <summary>
    /// Splits one axis of <paramref name="length"/> pixels into the fewest equal tiles of at most
    /// <paramref name="max"/> pixels that overlap by at least <paramref name="overlap"/> pixels.
    /// </summary>
    /// <remarks>
    /// n tiles of size s cover the axis when n × s − (n − 1) × overlap ≥ length. With s ≤ max this gives
    /// n ≥ (length − overlap) / (max − overlap). The tiles are spread evenly, the first at 0 and the last at the
    /// end. A Core edge lies in the middle of each overlap.
    /// </remarks>
    private static AxisSpan[] SplitAxis(int length, int max, int overlap)
    {
        if (length <= max)
        {
            return [new AxisSpan(0, length, 0, length)];
        }

        int count = (int)CeilDiv(length - overlap, max - overlap);
        int size = (int)CeilDiv(length + ((long)(count - 1) * overlap), count);
        var starts = new int[count];
        for (int i = 0; i < count; i++)
        {
            starts[i] = (int)((long)i * (length - size) / (count - 1));
        }

        var spans = new AxisSpan[count];
        int coreStart = 0;
        for (int i = 0; i < count; i++)
        {
            int coreEnd = i == count - 1 ? length : (starts[i + 1] + starts[i] + size) / 2;
            spans[i] = new AxisSpan(starts[i], size, coreStart, coreEnd);
            coreStart = coreEnd;
        }

        return spans;
    }

    private static long CeilDiv(long value, long divisor) => (value + divisor - 1) / divisor;

    /// <summary>One tile along one axis: its start and length, and its Core part [CoreStart, CoreEnd).</summary>
    private readonly record struct AxisSpan(int Start, int Length, int CoreStart, int CoreEnd);

    /// <summary>A word that a tile may keep. The merge sets <see cref="IsDuplicate"/> when another tile keeps
    /// the same word.</summary>
    private sealed class Candidate(OcrWordBox word, int tileIndex, bool inStrictCore)
    {
        public OcrWordBox Word { get; } = word;

        public int TileIndex { get; } = tileIndex;

        /// <summary>True when the word centre is in the tile's Core rect itself, not only in the grown one.</summary>
        public bool InStrictCore { get; } = inStrictCore;

        public bool IsDuplicate { get; set; }
    }
}

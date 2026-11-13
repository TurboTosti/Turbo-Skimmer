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
/// A word in an overlap appears in two tile results. The merge keeps it only from the tile whose Core rect
/// holds the centre of the word box. A word that touches a tile edge inside the image is cut by that edge, so
/// the merge drops that copy. Each Core edge lies in the middle of an overlap, so a word that is narrower and
/// lower than the overlap never touches an inner edge of the tile that owns it. A longer word at a Core edge
/// can be cut in both tiles and is then lost: choose the overlap larger than the widest expected word.
/// </remarks>
public static class OcrTiling
{
    /// <summary>The default overlap in pixels between neighbouring tiles.</summary>
    public const int DefaultOverlap = 128;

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
    /// and its box does not touch a tile edge inside the image. Lines without words are dropped.</returns>
    public static OcrPage Merge(int width, int height, IEnumerable<(OcrTile Tile, OcrPage Page)> results)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        ArgumentNullException.ThrowIfNull(results);

        var lines = new List<OcrLineBox>();
        foreach ((OcrTile tile, OcrPage page) in results)
        {
            ArgumentNullException.ThrowIfNull(page, nameof(results));
            foreach (OcrLineBox line in page.Offset(tile.Rect.X, tile.Rect.Y).Lines)
            {
                OcrWordBox[] kept = [.. line.Words.Where(word => Owns(tile, word.Bounds, width, height))];
                if (kept.Length > 0)
                {
                    lines.Add(new OcrLineBox(kept));
                }
            }
        }

        return new OcrPage(width, height, lines);
    }

    /// <summary>True when the tile owns the word: its centre is in the Core rect and no inner tile edge cuts it.</summary>
    private static bool Owns(OcrTile tile, PixelRect word, int width, int height) =>
        tile.Core.Contains(word.Center) && !TouchesInnerEdge(tile.Rect, word, width, height);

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
}

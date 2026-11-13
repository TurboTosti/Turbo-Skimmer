using System.Runtime.InteropServices;
using TurboSkimmer.Geometry;

namespace TurboSkimmer.Imaging;

/// <summary>
/// The fingerprint of a captured frame, split into tiles of <see cref="TileSize"/> x <see cref="TileSize"/> pixels
/// with one hash per tile (R20). Live mode compares the tiles of two frames, so it can tell a small moving area
/// (a blinking caret, a video) from a change of the text (<see cref="LiveChangeTracker"/>).
/// </summary>
/// <remarks>
/// <para>The tiles are in rows, from the top-left corner. The last column and the last row can be narrower and
/// lower than <see cref="TileSize"/>.</para>
/// <para>The sampling is the same as <see cref="FrameSignature"/>: every <see cref="FrameSignature.Step"/>th pixel of
/// every <see cref="FrameSignature.Step"/>th row. <see cref="TileSize"/> is a multiple of the step, so each sample
/// belongs to exactly one tile, and any changed 4x4 block changes the hash of exactly one tile.</para>
/// <para>The hash of each tile starts from the frame size, so a frame of another size changes all tiles.</para>
/// </remarks>
public sealed class TileSignature
{
    /// <summary>The width and height of a full tile, in pixels. A multiple of <see cref="FrameSignature.Step"/>.</summary>
    public const int TileSize = 64;

    private readonly ulong[] _hashes;

    private TileSignature(int width, int height, int columns, int rows, ulong[] hashes)
    {
        Width = width;
        Height = height;
        Columns = columns;
        Rows = rows;
        _hashes = hashes;
    }

    /// <summary>The frame width in pixels.</summary>
    public int Width { get; }

    /// <summary>The frame height in pixels.</summary>
    public int Height { get; }

    /// <summary>The number of tile columns: the width divided by <see cref="TileSize"/>, rounded up.</summary>
    public int Columns { get; }

    /// <summary>The number of tile rows: the height divided by <see cref="TileSize"/>, rounded up.</summary>
    public int Rows { get; }

    /// <summary>The number of tiles.</summary>
    public int Count => _hashes.Length;

    /// <summary>The hash of each tile, row by row. Index = row × <see cref="Columns"/> + column.</summary>
    public ReadOnlySpan<ulong> Hashes => _hashes;

    /// <summary>Computes the tile signature of <paramref name="pixels"/>.</summary>
    public static TileSignature Of(PixelBuffer pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        int columns = TilesFor(pixels.Width);
        int rows = TilesFor(pixels.Height);
        var hashes = new ulong[columns * rows];
        ulong seed = FrameSignature.Mix(FrameSignature.Mix(FrameSignature.Seed, (uint)pixels.Width), (uint)pixels.Height);
        Array.Fill(hashes, seed);

        const int step = FrameSignature.Step;
        for (int y = 0; y < pixels.Height; y += step)
        {
            // One BGRA pixel is one uint. The row span has no stride padding.
            ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(pixels.GetRow(y));
            Span<ulong> rowTiles = hashes.AsSpan((y / TileSize) * columns, columns);
            for (int column = 0; column < columns; column++)
            {
                ulong hash = rowTiles[column];
                int end = Math.Min((column + 1) * TileSize, row.Length);
                for (int x = column * TileSize; x < end; x += step)
                {
                    hash = FrameSignature.Mix(hash, row[x]);
                }

                rowTiles[column] = hash;
            }
        }

        return new TileSignature(pixels.Width, pixels.Height, columns, rows, hashes);
    }

    /// <summary>The hash of the tile in <paramref name="column"/> and <paramref name="row"/>.</summary>
    public ulong HashAt(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Columns);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Rows);
        return _hashes[(row * Columns) + column];
    }

    /// <summary>The pixels of the tile with <paramref name="index"/>, in frame pixels. Edge tiles can be smaller.</summary>
    public PixelRect TileBounds(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
        int x = (index % Columns) * TileSize;
        int y = (index / Columns) * TileSize;
        return new PixelRect(x, y, Math.Min(TileSize, Width - x), Math.Min(TileSize, Height - y));
    }

    /// <summary>True when <paramref name="other"/> has the same frame size, so the tiles cover the same pixels.</summary>
    public bool SameSize(TileSignature other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Width == other.Width && Height == other.Height;
    }

    private static int TilesFor(int pixels) => (pixels + TileSize - 1) / TileSize;
}

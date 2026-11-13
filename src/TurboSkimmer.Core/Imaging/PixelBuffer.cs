using TurboSkimmer.Geometry;

namespace TurboSkimmer.Imaging;

/// <summary>
/// An image in memory: BGRA, 8 bits per channel, top-down rows, with an explicit stride (bytes per row).
/// Screen captures live only in this class and are never written to disk (R17).
/// </summary>
public sealed class PixelBuffer
{
    /// <summary>B, G, R and A: one byte each.</summary>
    public const int BytesPerPixel = 4;

    /// <summary>Makes a buffer of transparent black pixels with no row padding.</summary>
    public PixelBuffer(int width, int height)
        : this(width, height, RowBytes(width), new byte[TotalBytes(width, height)])
    {
    }

    /// <summary>Wraps existing pixel data. The data is not copied.</summary>
    /// <param name="width">The width in pixels, at least 1.</param>
    /// <param name="height">The height in pixels, at least 1.</param>
    /// <param name="stride">The bytes from one row to the next, at least <paramref name="width"/> × 4.</param>
    /// <param name="data">The BGRA bytes, top row first. The last row needs no padding.</param>
    public PixelBuffer(int width, int height, int stride, byte[] data)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentNullException.ThrowIfNull(data);

        long rowBytes = (long)width * BytesPerPixel;
        if (stride < rowBytes)
        {
            throw new ArgumentOutOfRangeException(nameof(stride), stride,
                $"The stride must be at least the width × {BytesPerPixel} ({rowBytes}) bytes.");
        }

        long needed = ((long)stride * (height - 1)) + rowBytes;
        if (data.Length < needed)
        {
            throw new ArgumentException(
                $"The data has {data.Length} bytes, but the width, height and stride need at least {needed}.",
                nameof(data));
        }

        Width = width;
        Height = height;
        Stride = stride;
        Data = data;
    }

    /// <summary>The width in pixels.</summary>
    public int Width { get; }

    /// <summary>The height in pixels.</summary>
    public int Height { get; }

    /// <summary>The bytes from the start of one row to the start of the next.</summary>
    public int Stride { get; }

    /// <summary>The BGRA bytes. Pixel (x, y) starts at y × Stride + x × 4.</summary>
    /// <remarks>An array, not a copy: capture and OCR code fill and read the bytes directly.</remarks>
    public byte[] Data { get; }

    /// <summary>The rectangle (0, 0, Width, Height).</summary>
    public PixelRect Bounds => new(0, 0, Width, Height);

    /// <summary>The Width × 4 bytes of row <paramref name="y"/>, without the stride padding.</summary>
    public Span<byte> GetRow(int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return Data.AsSpan(y * Stride, Width * BytesPerPixel);
    }

    /// <summary>The colour of pixel (<paramref name="x"/>, <paramref name="y"/>). Alpha is ignored.</summary>
    public Rgb GetPixel(int x, int y)
    {
        int i = IndexOf(x, y);
        return new Rgb(Data[i + 2], Data[i + 1], Data[i]);
    }

    /// <summary>Sets pixel (<paramref name="x"/>, <paramref name="y"/>) to an opaque colour.</summary>
    public void SetPixel(int x, int y, Rgb color)
    {
        int i = IndexOf(x, y);
        Data[i] = color.B;
        Data[i + 1] = color.G;
        Data[i + 2] = color.R;
        Data[i + 3] = 255;
    }

    /// <summary>Copies a region into a new buffer with no row padding.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The region is empty or not fully inside the buffer.</exception>
    public PixelBuffer Crop(PixelRect region)
    {
        if (!Bounds.Contains(region))
        {
            throw new ArgumentOutOfRangeException(nameof(region), region,
                $"The region must not be empty and must lie inside the buffer {Bounds}.");
        }

        var result = new PixelBuffer(region.Width, region.Height);
        int rowBytes = region.Width * BytesPerPixel;
        for (int row = 0; row < region.Height; row++)
        {
            int start = ((region.Y + row) * Stride) + (region.X * BytesPerPixel);
            Data.AsSpan(start, rowBytes).CopyTo(result.GetRow(row));
        }

        return result;
    }

    private int IndexOf(int x, int y)
    {
        if ((uint)x >= (uint)Width || (uint)y >= (uint)Height)
        {
            throw new ArgumentOutOfRangeException(nameof(x),
                $"The pixel ({x}, {y}) is outside the buffer ({Width} × {Height}).");
        }

        return (y * Stride) + (x * BytesPerPixel);
    }

    private static int RowBytes(int width)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        return checked(width * BytesPerPixel);
    }

    private static int TotalBytes(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        return checked(RowBytes(width) * height);
    }
}

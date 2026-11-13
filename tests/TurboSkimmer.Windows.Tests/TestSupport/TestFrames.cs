using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>Captured frames for live-mode tests, in memory only.</summary>
internal static class TestFrames
{
    /// <summary>An opaque frame with noise from <paramref name="seed"/>: the same seed gives the same pixels, another
    /// seed gives another <see cref="FrameSignature"/> and changes every tile of its <see cref="TileSignature"/>.</summary>
    public static PixelBuffer Page(int width, int height, int seed)
    {
        var page = new PixelBuffer(width, height);
        new Random(seed).NextBytes(page.Data);
        for (int alpha = 3; alpha < page.Data.Length; alpha += PixelBuffer.BytesPerPixel)
        {
            page.Data[alpha] = 255;
        }

        return page;
    }

    /// <summary>A copy of <paramref name="page"/> with <paramref name="block"/> filled with one opaque colour per
    /// <paramref name="state"/>: a text caret, a video picture. State 0 is the page without the block.</summary>
    public static PixelBuffer WithBlock(PixelBuffer page, PixelRect block, int state)
    {
        var copy = new PixelBuffer(page.Width, page.Height, page.Stride, (byte[])page.Data.Clone());
        if (state == 0)
        {
            return copy;
        }

        var color = new Rgb((byte)state, (byte)(state >> 8), (byte)(state >> 16));
        PixelRect clipped = block.Intersect(copy.Bounds);
        for (int y = clipped.Y; y < clipped.Bottom; y++)
        {
            for (int x = clipped.X; x < clipped.Right; x++)
            {
                copy.SetPixel(x, y, color);
            }
        }

        return copy;
    }
}

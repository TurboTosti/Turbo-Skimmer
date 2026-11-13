using TurboSkimmer.Imaging;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>Captured frames for live-mode tests, in memory only.</summary>
internal static class TestFrames
{
    /// <summary>An opaque frame with noise from <paramref name="seed"/>: the same seed gives the same pixels, another
    /// seed gives another <see cref="FrameSignature"/>.</summary>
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
}

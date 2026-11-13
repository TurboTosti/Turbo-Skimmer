using TurboSkimmer.Imaging;

namespace TurboSkimmer.Windows.Tests.Imaging;

public sealed class BgraTests
{
    [Fact]
    public void SetOpaque_Pixels_SetsAlphaTo255AndKeepsColour()
    {
        byte[] bgra = [1, 2, 3, 0, 10, 20, 30, 128, 250, 251, 252, 255];

        Bgra.SetOpaque(bgra);

        Assert.Equal(new byte[] { 1, 2, 3, 255, 10, 20, 30, 255, 250, 251, 252, 255 }, bgra);
    }

    [Fact]
    public void SetOpaque_Empty_DoesNothing()
    {
        Bgra.SetOpaque([]);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void SetOpaque_PartialPixel_ThrowsArgument(int length)
    {
        Assert.Throws<ArgumentException>(() => Bgra.SetOpaque(new byte[length]));
    }

    [Theory]
    // Overlay B, G, R, A (premultiplied) over the image pixel (200, 100, 50, 255) gives:
    [InlineData(0, 0, 0, 0, 200, 100, 50)] // transparent: the image stays
    [InlineData(10, 20, 30, 255, 10, 20, 30)] // opaque: the overlay replaces the image
    [InlineData(64, 0, 128, 128, 64 + 100, 0 + 50, 128 + 25)] // half alpha: overlay + image × 127/255
    [InlineData(0, 0, 0, 255, 0, 0, 0)] // opaque black
    public void BlendPremultipliedOver_OnePixel_GivesTheLayeredWindowBlend(
        byte b, byte g, byte r, byte a, byte expectedB, byte expectedG, byte expectedR)
    {
        var image = new PixelBuffer(1, 1, 4, [200, 100, 50, 255]);

        Bgra.BlendPremultipliedOver(image, [b, g, r, a], 4);

        Assert.Equal(new byte[] { expectedB, expectedG, expectedR, 255 }, image.Data);
    }

    [Fact]
    public void BlendPremultipliedOver_OverlayWithRowPadding_UsesItsStride()
    {
        var image = new PixelBuffer(1, 2, 4, [1, 1, 1, 255, 2, 2, 2, 255]);
        byte[] overlay = [9, 9, 9, 255, 77, 77, 77, 77, 8, 8, 8, 255];

        Bgra.BlendPremultipliedOver(image, overlay, 8);

        Assert.Equal(new byte[] { 9, 9, 9, 255, 8, 8, 8, 255 }, image.Data);
    }

    [Fact]
    public void BlendPremultipliedOver_OverlayTooShort_ThrowsArgument()
    {
        var image = new PixelBuffer(2, 2);

        Assert.Throws<ArgumentException>(() => Bgra.BlendPremultipliedOver(image, new byte[12], 8));
        Assert.Throws<ArgumentOutOfRangeException>(() => Bgra.BlendPremultipliedOver(image, new byte[16], 4));
    }
}

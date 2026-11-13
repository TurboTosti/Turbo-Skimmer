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
}

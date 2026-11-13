using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class PixelBufferTests
{
    [Fact]
    public void Constructor_WidthHeight_MakesUnpaddedBuffer()
    {
        var buffer = new PixelBuffer(3, 2);

        Assert.Equal(3, buffer.Width);
        Assert.Equal(2, buffer.Height);
        Assert.Equal(12, buffer.Stride);
        Assert.Equal(24, buffer.Data.Length);
        Assert.Equal(new PixelRect(0, 0, 3, 2), buffer.Bounds);
    }

    [Theory]
    [InlineData(0, 1, 4, 4)]
    [InlineData(1, 0, 4, 4)]
    [InlineData(-1, 1, 4, 4)]
    [InlineData(2, 2, 7, 16)]
    [InlineData(2, 2, -8, 16)]
    public void Constructor_InvalidSizes_ThrowsOutOfRange(int width, int height, int stride, int length)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PixelBuffer(width, height, stride, new byte[length]));
    }

    [Theory]
    [InlineData(2, 2, 8, 15)]
    [InlineData(2, 3, 12, 31)]
    public void Constructor_DataTooShort_Throws(int width, int height, int stride, int length)
    {
        Assert.Throws<ArgumentException>(() => new PixelBuffer(width, height, stride, new byte[length]));
    }

    [Fact]
    public void Constructor_LastRowWithoutPadding_IsAccepted()
    {
        // Two rows of 2 pixels with stride 12: the last row needs only 8 bytes.
        var buffer = new PixelBuffer(2, 2, 12, new byte[20]);

        Assert.Equal(12, buffer.Stride);
    }

    [Fact]
    public void Constructor_NullData_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new PixelBuffer(1, 1, 4, null!));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(-1, 1)]
    public void Constructor_WidthHeightInvalid_Throws(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PixelBuffer(width, height));
    }

    [Fact]
    public void GetPixel_BgraBytes_ReadsRedGreenBlue()
    {
        byte[] data = new byte[2 * 2 * 4];
        // Pixel (1, 1): B=10, G=20, R=30, A=40.
        data[12] = 10;
        data[13] = 20;
        data[14] = 30;
        data[15] = 40;
        var buffer = new PixelBuffer(2, 2, 8, data);

        Assert.Equal(new Rgb(30, 20, 10), buffer.GetPixel(1, 1));
    }

    [Fact]
    public void SetPixel_ThenGetPixel_RoundTripsAndWritesOpaqueAlpha()
    {
        PixelBuffer buffer = TestImages.Solid(4, 3, Rgb.Black, stridePadding: 4);

        buffer.SetPixel(3, 2, new Rgb(1, 2, 3));

        Assert.Equal(new Rgb(1, 2, 3), buffer.GetPixel(3, 2));
        int i = (2 * buffer.Stride) + (3 * 4);
        Assert.Equal(new byte[] { 3, 2, 1, 255 }, buffer.Data[i..(i + 4)]);
    }

    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(4, 0)]
    [InlineData(0, 3)]
    public void GetPixel_OutsideBuffer_Throws(int x, int y)
    {
        var buffer = new PixelBuffer(4, 3);

        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.GetPixel(x, y));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.SetPixel(x, y, Rgb.White));
    }

    [Fact]
    public void GetRow_PaddedBuffer_SkipsPadding()
    {
        PixelBuffer buffer = TestImages.Solid(3, 2, Rgb.White, stridePadding: 8);
        buffer.SetPixel(0, 1, new Rgb(9, 8, 7));

        Span<byte> row = buffer.GetRow(1);

        Assert.Equal(12, row.Length);
        Assert.Equal(7, row[0]);
        Assert.Equal(9, row[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.GetRow(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.GetRow(-1));
    }

    [Fact]
    public void Crop_RegionOfPaddedBuffer_CopiesPixelsWithoutPadding()
    {
        PixelBuffer source = TestImages.Solid(10, 8, Rgb.White, stridePadding: 12);
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 10; x++)
            {
                source.SetPixel(x, y, new Rgb((byte)x, (byte)y, (byte)(x + y)));
            }
        }

        PixelBuffer crop = source.Crop(new PixelRect(3, 2, 4, 5));

        Assert.Equal(4, crop.Width);
        Assert.Equal(5, crop.Height);
        Assert.Equal(16, crop.Stride);
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 4; x++)
            {
                Assert.Equal(source.GetPixel(x + 3, y + 2), crop.GetPixel(x, y));
            }
        }
    }

    [Fact]
    public void Crop_SourceChangedAfterwards_CropKeepsItsCopy()
    {
        PixelBuffer source = TestImages.Solid(4, 4, Rgb.White);
        PixelBuffer crop = source.Crop(new PixelRect(0, 0, 2, 2));

        source.SetPixel(0, 0, Rgb.Black);

        Assert.Equal(Rgb.White, crop.GetPixel(0, 0));
    }

    [Fact]
    public void Crop_WholeBuffer_IsEqualCopy()
    {
        PixelBuffer source = TestImages.WithRects(5, 5, Rgb.White, (new PixelRect(1, 1, 2, 2), Rgb.Black));

        PixelBuffer crop = source.Crop(source.Bounds);

        Assert.Equal(source.Data, crop.Data);
        Assert.NotSame(source.Data, crop.Data);
    }

    [Theory]
    [InlineData(0, 0, 0, 2)]
    [InlineData(-1, 0, 2, 2)]
    [InlineData(3, 3, 2, 2)]
    [InlineData(0, 0, 5, 5)]
    public void Crop_RegionNotInside_Throws(int x, int y, int w, int h)
    {
        var buffer = new PixelBuffer(4, 4);

        Assert.Throws<ArgumentOutOfRangeException>(() => buffer.Crop(new PixelRect(x, y, w, h)));
    }
}

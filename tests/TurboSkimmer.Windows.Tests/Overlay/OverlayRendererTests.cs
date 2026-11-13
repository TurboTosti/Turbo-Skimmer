using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>Offscreen rendering of overlay scenes. No window is shown and no image is saved: the pixels stay in
/// memory.</summary>
public sealed class OverlayRendererTests
{
    private const int Width = 240;
    private const int Height = 90;
    private const double BaselineY = 60;
    private static readonly Rgb Paper = new(0xF0, 0xE8, 0xD8);
    private static readonly Rgb Ink = new(0x20, 0x30, 0x40);

    [Fact]
    public void Render_Scene_GivesAFrozenPbgra32BitmapOfTheSceneSize()
    {
        BitmapSource bitmap = StaRunner.Run(() => OverlayRenderer.Render(Scene(Word("Hello")), OverlayStyle.Default));

        Assert.True(bitmap.IsFrozen);
        Assert.Equal(PixelFormats.Pbgra32, bitmap.Format);
        Assert.Equal((Width, Height), (bitmap.PixelWidth, bitmap.PixelHeight));
        Assert.Equal(96, bitmap.DpiX);
    }

    [Fact]
    public void Render_CoverPixel_HasTheBackgroundColourAndIsOpaque()
    {
        OverlayWord word = Word("Hello");

        byte[] pixels = Pixels(Scene(word));

        // The corners of the cover are padding, so no glyph reaches them.
        foreach ((int x, int y) in new[] { (word.Cover.X, word.Cover.Y), (word.Cover.Right - 1, word.Cover.Bottom - 1) })
        {
            Assert.Equal(new byte[] { Paper.B, Paper.G, Paper.R, 255 }, Pixel(pixels, x, y));
        }
    }

    [Fact]
    public void Render_PixelsOutsideTheCovers_AreFullyTransparent()
    {
        OverlayWord word = Word("Hello");

        byte[] pixels = Pixels(Scene(word));

        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (!word.Cover.Contains(x, y))
                {
                    Assert.Equal(new byte[4], Pixel(pixels, x, y));
                }
            }
        }
    }

    [Fact]
    public void Render_SceneWithoutWords_IsFullyTransparent()
    {
        byte[] pixels = Pixels(OverlayScene.Empty(Width, Height));

        Assert.All(pixels, value => Assert.Equal(0, value));
    }

    [Fact]
    public void Render_BoldPart_HasMoreInkThanTheSameTextInNormalWeight()
    {
        OverlayWord bold = Word("Hello", new WordSplit(string.Empty, "Hello", string.Empty));
        OverlayWord normal = Word("Hello", new WordSplit("Hello", string.Empty, string.Empty));

        double boldInk = InkSum(Pixels(Scene(bold)), bold.Cover);
        double normalInk = InkSum(Pixels(Scene(normal)), normal.Cover);

        Assert.True(boldInk > normalInk * 1.2, $"Bold ink {boldInk:F0}, normal ink {normalInk:F0}.");
    }

    [Fact]
    public void Render_WordWithBoldStart_HasMoreInkInTheBoldPart()
    {
        // "Hel" is bold, "lo" is normal. The same split with nothing bold has less ink in the "Hel" columns.
        OverlayWord split = Word("Hello", BoldSplitter.Split("Hello", BoldSplitter.DefaultRatio));
        OverlayWord normal = Word("Hello", new WordSplit("Hello", string.Empty, string.Empty));
        var start = new PixelRect(split.Cover.X, split.Cover.Y, split.Cover.Width / 3, split.Cover.Height);

        Assert.True(InkSum(Pixels(Scene(split)), start) > InkSum(Pixels(Scene(normal)), start) * 1.15);
    }

    [Theory]
    [InlineData(23.37, 1.0)]
    [InlineData(23.37, 0.82)]
    [InlineData(17.9, 1.23)]
    [InlineData(31.1, 0.97)]
    public void Render_StretchedWord_InkSpansTheFittedInkBox(double size, double scaleX)
    {
        const double OriginX = 30.4;
        OverlayWord word = Word("Turbo", BoldSplitter.Split("Turbo", BoldSplitter.DefaultRatio), size, scaleX, OriginX);
        InkMetrics ink = StaRunner.Run(() => new WpfTextMeasurer().Measure(word.Split, "Segoe UI"));
        double expectedLeft = OriginX + (ink.InkLeft * size * scaleX);
        double expectedRight = OriginX + (ink.InkRight * size * scaleX);

        byte[] pixels = Pixels(Scene(word));

        // Columns with clear ink: at least a quarter of the full contrast.
        int[] columns = [.. Enumerable.Range(0, Width).Where(x => ColumnInk(pixels, x, word.Cover) >= 0.25)];
        Assert.NotEmpty(columns);
        Assert.InRange(columns[0], expectedLeft - 1, expectedLeft + 1);
        Assert.InRange(columns[^1] + 1, expectedRight - 1, expectedRight + 1);
    }

    [Fact]
    public void Render_OnMtaThread_ThrowsInvalidOperation()
    {
        Assert.Throws<InvalidOperationException>(() => OverlayRenderer.Render(OverlayScene.Empty(10, 10), OverlayStyle.Default));
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 0)]
    public void Render_SceneWithoutPixels_ThrowsArgument(int width, int height)
    {
        Assert.Throws<ArgumentException>(() => StaRunner.Run(() => OverlayRenderer.Render(OverlayScene.Empty(width, height), OverlayStyle.Default)));
    }

    [Theory]
    [InlineData(10.0, 10.0)]
    [InlineData(10.49, 10.0)]
    [InlineData(10.5, 11.0)]
    [InlineData(10.51, 11.0)]
    [InlineData(-0.6, -1.0)]
    public void SnapBaseline_Value_GivesTheNearestWholePixel(double baseline, double expected)
    {
        Assert.Equal(expected, OverlayRenderer.SnapBaseline(baseline));
    }

    /// <summary>A word with its box on the ink of the split at the given size, like an OCR box.</summary>
    private static OverlayWord Word(string text, WordSplit? split = null, double size = 28, double scaleX = 1, double originX = 20)
    {
        WordSplit used = split ?? BoldSplitter.Split(text, BoldSplitter.DefaultRatio);
        InkMetrics ink = StaRunner.Run(() => new WpfTextMeasurer().Measure(used, "Segoe UI"));
        PixelRect box = PixelRect.FromDouble(
            originX + (ink.InkLeft * size * scaleX), BaselineY + (ink.InkTop * size),
            ink.InkWidth * size * scaleX, ink.InkHeight * size);
        return new OverlayWord(used, box, box.Inflate(3, 3), Paper, Ink, size, originX, BaselineY, scaleX);
    }

    private static OverlayScene Scene(OverlayWord word) => new(Width, Height, [word], [word.Box]);

    private static byte[] Pixels(OverlayScene scene) => StaRunner.Run(() =>
    {
        BitmapSource bitmap = OverlayRenderer.Render(scene, OverlayStyle.Default);
        byte[] data = new byte[scene.Width * scene.Height * 4];
        bitmap.CopyPixels(data, scene.Width * 4, 0);
        return data;
    });

    private static byte[] Pixel(byte[] pixels, int x, int y) => pixels.AsSpan(((y * Width) + x) * 4, 4).ToArray();

    /// <summary>The ink of one pixel: 0 for the paper colour, 1 for the ink colour (green channel).</summary>
    private static double PixelInk(byte[] pixels, int x, int y) =>
        Math.Clamp((Paper.G - Pixel(pixels, x, y)[1]) / (double)(Paper.G - Ink.G), 0, 1);

    private static double InkSum(byte[] pixels, PixelRect area)
    {
        double sum = 0;
        for (int y = area.Y; y < area.Bottom; y++)
        {
            for (int x = area.X; x < area.Right; x++)
            {
                sum += PixelInk(pixels, x, y);
            }
        }

        return sum;
    }

    private static double ColumnInk(byte[] pixels, int x, PixelRect cover) =>
        cover.Contains(x, cover.Y) ? Enumerable.Range(cover.Y, cover.Height).Max(y => PixelInk(pixels, x, y)) : 0;
}

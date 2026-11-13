using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

public sealed class DimLayerTests
{
    [Theory]
    [InlineData(0.05)]
    [InlineData(0.25)]
    [InlineData(0.6)]
    public void Render_DimEnabled_OnlyDimsOutsideTextRegions(double opacity)
    {
        var scene = new OverlayScene(100, 100, [], [new PixelRect(30, 30, 40, 20)]);
        byte[] pixels = Render(scene, new OverlayStyle("Segoe UI", true, opacity));
        for (int y = 0; y < 100; y++)
        {
            for (int x = 0; x < 100; x++)
            {
                byte[] pixel = Pixel(pixels, x, y);
                Assert.All(pixel.Take(3), channel => Assert.Equal(0, channel));
                double alpha = new PixelRect(23, 23, 54, 34).Contains(x, y) ? 0 : opacity * 255;
                Assert.InRange((double)pixel[3], alpha - 2, alpha + 2);
                if (alpha == 0)
                {
                    Assert.Equal(0, pixel[3]);
                }
            }
        }
    }

    [Fact]
    public void Render_DimDisabledOrEmptyScene_IsFullyTransparent()
    {
        Assert.False(OverlayStyle.Default.DimEnabled);
        Assert.All(Render(new OverlayScene(100, 100, [], [new(30, 30, 40, 20)]), OverlayStyle.Default),
            channel => Assert.Equal(0, channel));
        Assert.All(Render(OverlayScene.Empty(100, 100), OverlayStyle.Default with { DimEnabled = true }),
            channel => Assert.Equal(0, channel));
    }

    [Fact]
    public void Render_CoverOutsideTextRegion_DrawsCoverAboveDim()
    {
        var cover = new PixelRect(5, 5, 10, 10);
        var word = new OverlayWord(new WordSplit("", "", ""), cover, cover,
            new Rgb(240, 230, 220), new Rgb(0, 0, 0), 20, 5, 15, 1);
        var scene = new OverlayScene(100, 100, [word], [new(30, 30, 40, 20)]);
        byte[] pixels = Render(scene, OverlayStyle.Default with { DimEnabled = true });
        Assert.Equal(new byte[] { 220, 230, 240, 255 }, Pixel(pixels, 8, 8));
        Assert.Equal(new byte[4], Pixel(pixels, 25, 25));
    }

    [Theory]
    [InlineData(double.NaN, AppSettings.DefaultDimOpacity)]
    [InlineData(-1, AppSettings.MinDimOpacity)]
    [InlineData(2, AppSettings.MaxDimOpacity)]
    public void From_InvalidSettings_UsesSettingsValidation(double opacity, double expected)
    {
        OverlayStyle style = OverlayStyle.From(new AppSettings { FontFamily = "", DimEnabled = true, DimOpacity = opacity });
        Assert.Equal(AppSettings.DefaultFontFamily, style.FontFamily);
        Assert.Equal(expected, style.DimOpacity);
        Assert.True(style.DimEnabled);
    }

    private static byte[] Render(OverlayScene scene, OverlayStyle style) => StaRunner.Run(() =>
    {
        var bitmap = OverlayRenderer.Render(scene, style);
        byte[] pixels = new byte[100 * 100 * 4];
        bitmap.CopyPixels(pixels, 100 * 4, 0);
        return pixels;
    });

    private static byte[] Pixel(byte[] pixels, int x, int y) => pixels.AsSpan(((y * 100) + x) * 4, 4).ToArray();
}

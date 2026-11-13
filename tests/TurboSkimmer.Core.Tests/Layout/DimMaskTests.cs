using TurboSkimmer.Geometry;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class DimMaskTests
{
    [Fact]
    public void TextRegions_OneLine_InflatesOutward()
    {
        Assert.Equal(new PixelRect(16, 16, 48, 18), Assert.Single(
            DimMask.TextRegions(Scene(new PixelRect(20, 20, 40, 10)))));
    }

    [Fact]
    public void TextRegions_Paragraph_MergesOverlappingLines()
    {
        Assert.Equal(new PixelRect(16, 16, 58, 32), Assert.Single(
            DimMask.TextRegions(Scene(new(20, 20, 40, 10), new(20, 34, 50, 10)))));
    }

    [Theory]
    [InlineData(20, 10)]
    [InlineData(20, 20)]
    public void TextRegions_TouchingEdgesOrCorners_Merges(int x, int y)
    {
        Assert.Single(DimMask.TextRegions(Scene(new(10, 10, 10, 10), new(x, y, 10, 10)), 0));
    }

    [Fact]
    public void TextRegions_BridgeAfterSeparateLines_MergesTransitively()
    {
        Assert.Equal(new PixelRect(10, 10, 50, 10), Assert.Single(DimMask.TextRegions(
            Scene(new(10, 10, 10, 10), new(50, 10, 10, 10), new(20, 10, 30, 10)), 0)));
    }

    [Fact]
    public void TextRegions_Edges_ClipsAndKeepsSeparateRegions()
    {
        var regions = DimMask.TextRegions(Scene(new(0, 0, 20, 10), new(90, 90, 10, 10)));
        Assert.Equal(new[] { new PixelRect(0, 0, 24, 14), new PixelRect(86, 86, 14, 14) }, regions);
        Assert.False(regions[0].IntersectsWith(regions[1]));
    }

    [Fact]
    public void TextRegions_EmptyOrOutsideLines_ReturnsNoRegions()
    {
        Assert.Empty(DimMask.TextRegions(OverlayScene.Empty(100, 100)));
        Assert.Empty(DimMask.TextRegions(Scene(new(5, 5, 0, 10), new(200, 200, 10, 10))));
        Assert.Empty(DimMask.TextRegions(new OverlayScene(0, 0, [], [new(0, 0, 10, 10)])));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void TextRegions_InvalidPadding_Throws(double padding)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DimMask.TextRegions(Scene(), padding));
    }

    private static OverlayScene Scene(params PixelRect[] lines) => new(100, 100, [], lines);
}

using TurboSkimmer.Layout;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class InkMetricsTests
{
    [Fact]
    public void WidthAndHeight_AreTheInkExtents()
    {
        var metrics = new InkMetrics(0.04, -0.72, 1.64, 0.24, 1.68);

        Assert.Equal(1.6, metrics.InkWidth, 12);
        Assert.Equal(0.96, metrics.InkHeight, 12);
        Assert.True(metrics.HasInk);
    }

    [Theory]
    [InlineData(0.04, -0.72, 1.64, 0.24, 1.68, true)]
    [InlineData(-0.1, -0.5, 0.3, -0.2, 0.2, true)]
    [InlineData(0, 0, 0, 0, 0.5, false)]
    [InlineData(0.5, -0.7, 0.5, 0, 1, false)]
    [InlineData(0.6, -0.7, 0.5, 0, 1, false)]
    [InlineData(0, -0.3, 1, -0.3, 1, false)]
    [InlineData(0, 0.1, 1, -0.3, 1, false)]
    [InlineData(double.NaN, -0.7, 1, 0, 1, false)]
    [InlineData(0, double.NegativeInfinity, 1, 0, 1, false)]
    [InlineData(0, -0.7, double.PositiveInfinity, 0, 1, false)]
    [InlineData(0, -0.7, 1, double.NaN, 1, false)]
    [InlineData(0, -0.7, 1, 0, double.NaN, false)]
    public void HasInk_NeedsFiniteValuesAndAPositiveWidthAndHeight(double left, double top, double right, double bottom, double advance, bool expected)
    {
        Assert.Equal(expected, new InkMetrics(left, top, right, bottom, advance).HasInk);
    }
}

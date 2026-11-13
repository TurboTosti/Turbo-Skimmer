using TurboSkimmer.Geometry;

namespace TurboSkimmer.Core.Tests.Geometry;

public sealed class PixelRectTests
{
    [Theory]
    [InlineData(0, 0, 10, 5, 10, 5, 50L, false)]
    [InlineData(-1920, -200, 1920, 1080, 0, 880, 2073600L, false)]
    [InlineData(-5, -3, 2, 2, -3, -1, 4L, false)]
    [InlineData(1, 1, 0, 5, 1, 6, 0L, true)]
    [InlineData(1, 1, 5, 0, 6, 1, 0L, true)]
    [InlineData(1, 1, -3, 5, -2, 6, 0L, true)]
    [InlineData(0, 0, 100000, 100000, 100000, 100000, 10000000000L, false)]
    public void Properties_VariousRects_GiveEdgesAreaAndEmptiness(
        int x, int y, int width, int height, int right, int bottom, long area, bool isEmpty)
    {
        var rect = new PixelRect(x, y, width, height);

        Assert.Equal(right, rect.Right);
        Assert.Equal(bottom, rect.Bottom);
        Assert.Equal(area, rect.Area);
        Assert.Equal(isEmpty, rect.IsEmpty);
    }

    [Fact]
    public void Empty_Default_IsEmptyAtOrigin()
    {
        Assert.True(PixelRect.Empty.IsEmpty);
        Assert.Equal(default, PixelRect.Empty);
    }

    [Theory]
    [InlineData(0, 0, 10, 10, 5, 5)]
    [InlineData(0, 0, 9, 9, 4, 4)]
    [InlineData(3, 4, 1, 1, 3, 4)]
    [InlineData(-10, -10, 4, 6, -8, -7)]
    [InlineData(-3, -3, 3, 3, -2, -2)]
    public void Center_VariousRects_IsThePixelAtTheMiddle(int x, int y, int width, int height, int cx, int cy)
    {
        Assert.Equal(new PixelPoint(cx, cy), new PixelRect(x, y, width, height).Center);
    }

    [Theory]
    [InlineData(1, 2, 11, 7, 1, 2, 10, 5)]
    [InlineData(-20, -10, -5, 0, -20, -10, 15, 10)]
    [InlineData(4, 4, 4, 4, 4, 4, 0, 0)]
    public void FromLTRB_Edges_GivesRect(int l, int t, int r, int b, int x, int y, int w, int h)
    {
        Assert.Equal(new PixelRect(x, y, w, h), PixelRect.FromLTRB(l, t, r, b));
    }

    [Theory]
    // a (x, y, w, h), b (x, y, w, h), expected (x, y, w, h); expected width 0 means empty.
    [InlineData(0, 0, 10, 10, 5, 5, 10, 10, 5, 5, 5, 5)]
    [InlineData(0, 0, 10, 10, 2, 3, 4, 4, 2, 3, 4, 4)]
    [InlineData(0, 0, 10, 10, 10, 0, 5, 5, 0, 0, 0, 0)]
    [InlineData(0, 0, 10, 10, 0, 10, 5, 5, 0, 0, 0, 0)]
    [InlineData(0, 0, 10, 10, 9, 9, 5, 5, 9, 9, 1, 1)]
    [InlineData(-100, -50, 80, 80, -30, -20, 100, 100, -30, -20, 10, 50)]
    [InlineData(0, 0, 10, 10, 20, 20, 5, 5, 0, 0, 0, 0)]
    [InlineData(0, 0, 0, 10, 0, 0, 10, 10, 0, 0, 0, 0)]
    [InlineData(0, 0, 10, 10, 2, 2, -3, 5, 0, 0, 0, 0)]
    public void Intersect_TwoRects_GivesCommonPartOrEmpty(
        int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh, int ex, int ey, int ew, int eh)
    {
        var a = new PixelRect(ax, ay, aw, ah);
        var b = new PixelRect(bx, by, bw, bh);
        var expected = new PixelRect(ex, ey, ew, eh);

        Assert.Equal(expected, a.Intersect(b));
        Assert.Equal(expected, b.Intersect(a));
        Assert.Equal(!expected.IsEmpty, a.IntersectsWith(b));
        Assert.Equal(!expected.IsEmpty, b.IntersectsWith(a));
    }

    [Theory]
    [InlineData(0, 0, 10, 10, 20, 5, 5, 10, 0, 0, 25, 15)]
    [InlineData(-10, -10, 5, 5, 0, 0, 5, 5, -10, -10, 15, 15)]
    [InlineData(0, 0, 10, 10, 2, 2, 3, 3, 0, 0, 10, 10)]
    [InlineData(5, 5, 0, 0, 1, 2, 3, 4, 1, 2, 3, 4)]
    [InlineData(1, 2, 3, 4, 50, 50, -1, 9, 1, 2, 3, 4)]
    [InlineData(5, 5, 0, 0, 50, 50, 0, 3, 0, 0, 0, 0)]
    public void Union_TwoRects_GivesSmallestRectHoldingBoth(
        int ax, int ay, int aw, int ah, int bx, int by, int bw, int bh, int ex, int ey, int ew, int eh)
    {
        var a = new PixelRect(ax, ay, aw, ah);
        var b = new PixelRect(bx, by, bw, bh);

        Assert.Equal(new PixelRect(ex, ey, ew, eh), a.Union(b));
        Assert.Equal(new PixelRect(ex, ey, ew, eh), b.Union(a));
    }

    [Theory]
    [InlineData(10, 10, 20, 20, 3, 2, 7, 8, 26, 24)]
    [InlineData(10, 10, 20, 20, -5, -5, 15, 15, 10, 10)]
    [InlineData(10, 10, 20, 20, 0, 0, 10, 10, 20, 20)]
    [InlineData(-5, -5, 2, 2, 1, 1, -6, -6, 4, 4)]
    public void Inflate_Amounts_GrowsOrShrinksOnBothSides(int x, int y, int w, int h, int dx, int dy, int ex, int ey, int ew, int eh)
    {
        Assert.Equal(new PixelRect(ex, ey, ew, eh), new PixelRect(x, y, w, h).Inflate(dx, dy));
    }

    [Fact]
    public void Inflate_ShrinkPastSize_IsEmpty()
    {
        Assert.True(new PixelRect(0, 0, 4, 10).Inflate(-2, 0).IsEmpty);
        Assert.True(new PixelRect(0, 0, 4, 10).Inflate(-3, 0).IsEmpty);
    }

    [Theory]
    [InlineData(0, 0, -1920, 0, -1920, 0)]
    [InlineData(5, 6, 10, -20, 15, -14)]
    public void Offset_Amounts_MovesWithoutResize(int x, int y, int dx, int dy, int ex, int ey)
    {
        Assert.Equal(new PixelRect(ex, ey, 7, 9), new PixelRect(x, y, 7, 9).Offset(dx, dy));
    }

    [Theory]
    [InlineData(10, 20, true)]
    [InlineData(29, 39, true)]
    [InlineData(30, 20, false)]
    [InlineData(10, 40, false)]
    [InlineData(9, 20, false)]
    [InlineData(10, 19, false)]
    [InlineData(20, 30, true)]
    public void ContainsPoint_EdgesAreExclusiveOnRightAndBottom(int px, int py, bool expected)
    {
        var rect = new PixelRect(10, 20, 20, 20);

        Assert.Equal(expected, rect.Contains(px, py));
        Assert.Equal(expected, rect.Contains(new PixelPoint(px, py)));
    }

    [Theory]
    [InlineData(-1, -1, true)]
    [InlineData(-1920, -1080, true)]
    [InlineData(0, 0, false)]
    [InlineData(-1921, -5, false)]
    public void ContainsPoint_NegativeMonitor_Works(int px, int py, bool expected)
    {
        Assert.Equal(expected, new PixelRect(-1920, -1080, 1920, 1080).Contains(px, py));
    }

    [Fact]
    public void ContainsPoint_EmptyRect_ContainsNothing()
    {
        Assert.False(new PixelRect(5, 5, 0, 0).Contains(5, 5));
    }

    [Theory]
    [InlineData(10, 10, 20, 20, true)]
    [InlineData(10, 10, 1, 1, true)]
    [InlineData(29, 29, 1, 1, true)]
    [InlineData(29, 29, 2, 1, false)]
    [InlineData(9, 10, 5, 5, false)]
    [InlineData(10, 10, 21, 20, false)]
    [InlineData(15, 15, 0, 0, false)]
    [InlineData(50, 50, 5, 5, false)]
    public void ContainsRect_VariousRects_TrueOnlyWhenFullyInside(int x, int y, int w, int h, bool expected)
    {
        Assert.Equal(expected, new PixelRect(10, 10, 20, 20).Contains(new PixelRect(x, y, w, h)));
    }

    [Fact]
    public void ContainsRect_EmptyOuter_ContainsNothing()
    {
        Assert.False(new PixelRect(0, 0, 0, 10).Contains(new PixelRect(0, 0, 0, 0)));
    }

    [Theory]
    [InlineData(10.2, 20.7, 30.1, 5.5, 10, 20, 31, 7)]
    [InlineData(-1.5, -0.5, 2.0, 1.0, -2, -1, 3, 2)]
    [InlineData(5, 6, 7, 8, 5, 6, 7, 8)]
    [InlineData(3.5, 3.5, 0, 0, 3, 3, 1, 1)]
    [InlineData(3, 3, 0, 0, 3, 3, 0, 0)]
    [InlineData(-1920.25, 0.75, 100.5, 0.5, -1921, 0, 102, 2)]
    [InlineData(10, 10, 2.000000000001, 3, 10, 10, 2, 3)]
    [InlineData(9.9999999999, 19.99999999, 1, 1, 10, 20, 1, 1)]
    [InlineData(0.1, 0.2, 0.2, 0.1, 0, 0, 1, 1)]
    public void FromDouble_FractionalBox_FloorsLeftTopAndCeilsRightBottom(
        double x, double y, double w, double h, int ex, int ey, int ew, int eh)
    {
        Assert.Equal(new PixelRect(ex, ey, ew, eh), PixelRect.FromDouble(x, y, w, h));
    }

    [Fact]
    public void FromDouble_FloatOcrBox_ContainsTheWholeBox()
    {
        // Windows OCR boxes are float: 100.1f becomes 100.09999847412109 as a double.
        PixelRect rect = PixelRect.FromDouble(100.1f, 50.3f, 20.6f, 10.2f);

        Assert.Equal(new PixelRect(100, 50, 21, 11), rect);
    }

    [Theory]
    [InlineData(double.NaN, 0, 1, 1)]
    [InlineData(0, double.PositiveInfinity, 1, 1)]
    [InlineData(0, 0, double.NaN, 1)]
    [InlineData(0, 0, -1, 1)]
    [InlineData(0, 0, 1, -0.5)]
    [InlineData(1e12, 0, 1, 1)]
    [InlineData(-3e9, 0, 5e9, 1)]
    public void FromDouble_InvalidValues_Throws(double x, double y, double w, double h)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PixelRect.FromDouble(x, y, w, h));
    }

    [Fact]
    public void ToString_NegativeValues_UsesInvariantDigits()
    {
        Assert.Equal("[X=-5, Y=3, W=10, H=0]", new PixelRect(-5, 3, 10, 0).ToString());
    }
}

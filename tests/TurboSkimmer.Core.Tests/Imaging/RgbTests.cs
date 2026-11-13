using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class RgbTests
{
    [Theory]
    [InlineData("#000000", 0.0)]
    [InlineData("#FFFFFF", 1.0)]
    [InlineData("#808080", 0.21586050011389923)]
    [InlineData("#FF0000", 0.2126)]
    [InlineData("#00FF00", 0.7152)]
    [InlineData("#0000FF", 0.0722)]
    [InlineData("#0A0A0A", 0.0030352698354883752)]
    public void RelativeLuminance_KnownColors_MatchesWcag(string hex, double expected)
    {
        Assert.Equal(expected, TestImages.Hex(hex).RelativeLuminance, 1e-12);
    }

    [Theory]
    [InlineData("#FFFFFF", "#000000", 21.0)]
    [InlineData("#123456", "#123456", 1.0)]
    [InlineData("#767676", "#FFFFFF", 4.54)]
    [InlineData("#777777", "#FFFFFF", 4.48)]
    [InlineData("#1E1E1E", "#D4D4D4", 11.25)]
    public void ContrastRatio_KnownPairs_MatchesWcag(string a, string b, double expected)
    {
        Assert.Equal(expected, Rgb.ContrastRatio(TestImages.Hex(a), TestImages.Hex(b)), 0.01);
        Assert.Equal(expected, Rgb.ContrastRatio(TestImages.Hex(b), TestImages.Hex(a)), 0.01);
    }

    [Theory]
    [InlineData(0, 0, 0, 255, 255, 255, 195075)]
    [InlineData(10, 20, 30, 13, 16, 30, 25)]
    [InlineData(7, 7, 7, 7, 7, 7, 0)]
    public void DistanceSquared_TwoColors_IsSumOfSquaredDifferences(int r1, int g1, int b1, int r2, int g2, int b2, int expected)
    {
        var a = new Rgb((byte)r1, (byte)g1, (byte)b1);
        var b = new Rgb((byte)r2, (byte)g2, (byte)b2);

        Assert.Equal(expected, a.DistanceSquared(b));
        Assert.Equal(expected, b.DistanceSquared(a));
    }

    [Theory]
    [InlineData(10, 11, 255, "#0A0BFF")]
    [InlineData(0, 0, 0, "#000000")]
    [InlineData(171, 205, 239, "#ABCDEF")]
    public void ToString_Color_IsUpperCaseHex(int r, int g, int b, string expected)
    {
        Assert.Equal(expected, new Rgb((byte)r, (byte)g, (byte)b).ToString());
    }

    [Fact]
    public void BlackAndWhite_Constants_HaveExpectedChannels()
    {
        Assert.Equal(new Rgb(0, 0, 0), Rgb.Black);
        Assert.Equal(new Rgb(255, 255, 255), Rgb.White);
    }
}

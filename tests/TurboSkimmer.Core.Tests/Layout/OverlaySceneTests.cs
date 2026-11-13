using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class OverlaySceneTests
{
    private static OverlayWord Word(string text, int x) => new(
        BoldSplitter.Split(text, BoldSplitter.DefaultRatio), new PixelRect(x, 10, 40, 18), new PixelRect(x - 2, 8, 44, 22),
        Rgb.White, Rgb.Black, 25, x - 1, 28, 1.05);

    [Fact]
    public void Equals_SameContentInOtherLists_IsEqual()
    {
        var a = new OverlayScene(100, 50, [Word("hello", 1), Word("world", 50)], [new PixelRect(1, 10, 89, 18)]);
        var b = new OverlayScene(100, 50, new List<OverlayWord> { Word("hello", 1), Word("world", 50) }, new[] { new PixelRect(1, 10, 89, 18) });

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    public static TheoryData<OverlayScene> OtherScenes => new()
    {
        new OverlayScene(101, 50, [Word("hello", 1), Word("world", 50)], [new PixelRect(1, 10, 89, 18)]),
        new OverlayScene(100, 51, [Word("hello", 1), Word("world", 50)], [new PixelRect(1, 10, 89, 18)]),
        new OverlayScene(100, 50, [Word("world", 50), Word("hello", 1)], [new PixelRect(1, 10, 89, 18)]),
        new OverlayScene(100, 50, [Word("hello", 1)], [new PixelRect(1, 10, 89, 18)]),
        new OverlayScene(100, 50, [Word("hello", 1), Word("words", 50)], [new PixelRect(1, 10, 89, 18)]),
        new OverlayScene(100, 50, [Word("hello", 1), Word("world", 50)], []),
    };

    [Theory]
    [MemberData(nameof(OtherScenes))]
    public void Equals_OtherSizeWordsOrLines_IsNotEqual(OverlayScene other)
    {
        var scene = new OverlayScene(100, 50, [Word("hello", 1), Word("world", 50)], [new PixelRect(1, 10, 89, 18)]);

        Assert.NotEqual(scene, other);
    }

    [Fact]
    public void Empty_HasTheSizeAndNoContent()
    {
        OverlayScene scene = OverlayScene.Empty(2560, 1440);

        Assert.Equal((2560, 1440), (scene.Width, scene.Height));
        Assert.Empty(scene.Words);
        Assert.Empty(scene.TextLines);
    }

    [Fact]
    public void Constructor_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>("Width", () => new OverlayScene(-1, 5, [], []));
        Assert.Throws<ArgumentOutOfRangeException>("Height", () => new OverlayScene(5, -1, [], []));
        Assert.Throws<ArgumentNullException>("Words", () => new OverlayScene(5, 5, null!, []));
        Assert.Throws<ArgumentNullException>("TextLines", () => new OverlayScene(5, 5, [], null!));
    }

    [Fact]
    public void ToString_ShowsCountsAndGeometryButNoText()
    {
        OverlayWord word = Word("Confidential", 3);
        var scene = new OverlayScene(100, 50, [word], []);

        Assert.Equal("OverlayScene { Width = 100, Height = 50, Words = 1, TextLines = 0 }", scene.ToString());
        Assert.Equal(
            "OverlayWord { Length = 12, Box = [X=3, Y=10, W=40, H=18], Cover = [X=1, Y=8, W=44, H=22], " +
            "Background = #FFFFFF, Foreground = #000000, FontSizePx = 25, OriginX = 2, BaselineY = 28, ScaleX = 1.05 }",
            word.ToString());
        Assert.Contains("Length = 0", (word with { Split = default }).ToString(), StringComparison.Ordinal);
    }
}

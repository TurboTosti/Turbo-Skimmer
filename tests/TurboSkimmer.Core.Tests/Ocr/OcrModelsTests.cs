using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Core.Tests.Ocr;

public sealed class OcrModelsTests
{
    private static OcrLineBox Line(params (string Text, int X, int Y, int W, int H)[] words) =>
        new([.. words.Select(w => new OcrWordBox(w.Text, new PixelRect(w.X, w.Y, w.W, w.H)))]);

    [Fact]
    public void LineBounds_SeveralWords_IsUnionOfWordBoxes()
    {
        OcrLineBox line = Line(("Hello", 10, 20, 50, 15), ("big", 70, 18, 30, 19), ("world", 110, 21, 60, 14));

        Assert.Equal(PixelRect.FromLTRB(10, 18, 170, 37), line.Bounds);
    }

    [Fact]
    public void LineText_SeveralWords_JoinsWithSingleSpaces()
    {
        Assert.Equal("Hello big world", Line(("Hello", 0, 0, 1, 1), ("big", 2, 0, 1, 1), ("world", 4, 0, 1, 1)).Text);
    }

    [Fact]
    public void Line_NoWords_HasEmptyBoundsAndText()
    {
        var line = new OcrLineBox([]);

        Assert.True(line.Bounds.IsEmpty);
        Assert.Equal(string.Empty, line.Text);
    }

    [Fact]
    public void Line_NegativeCoordinates_BoundsWork()
    {
        OcrLineBox line = Line(("a", -1900, -100, 20, 10), ("b", -1850, -105, 20, 10));

        Assert.Equal(PixelRect.FromLTRB(-1900, -105, -1830, -90), line.Bounds);
    }

    [Fact]
    public void WordCount_SeveralLines_CountsAllWords()
    {
        var page = new OcrPage(100, 50, [Line(("a", 0, 0, 1, 1), ("b", 2, 0, 1, 1)), new OcrLineBox([]), Line(("c", 0, 5, 1, 1))]);

        Assert.Equal(3, page.WordCount);
        Assert.Equal(0, new OcrPage(10, 10, []).WordCount);
    }

    [Fact]
    public void Offset_Page_MovesEveryWordAndKeepsSizeAndOriginal()
    {
        var page = new OcrPage(200, 100, [Line(("one", 10, 20, 30, 10), ("two", 50, 20, 30, 10)), Line(("three", 5, 40, 60, 12))]);

        OcrPage moved = page.Offset(1000, -50);

        Assert.Equal(200, moved.Width);
        Assert.Equal(100, moved.Height);
        Assert.Equal(new PixelRect(1010, -30, 30, 10), moved.Lines[0].Words[0].Bounds);
        Assert.Equal(new PixelRect(1050, -30, 30, 10), moved.Lines[0].Words[1].Bounds);
        Assert.Equal(new PixelRect(1005, -10, 60, 12), moved.Lines[1].Words[0].Bounds);
        Assert.Equal("one two", moved.Lines[0].Text);
        Assert.Equal(new PixelRect(10, 20, 30, 10), page.Lines[0].Words[0].Bounds);
    }

    [Fact]
    public void Equality_SameContentInDifferentLists_IsEqual()
    {
        var a = new OcrPage(10, 10, [Line(("x", 1, 1, 2, 2))]);
        var b = new OcrPage(10, 10, new List<OcrLineBox> { Line(("x", 1, 1, 2, 2)) });

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
        Assert.NotEqual(a, b with { Width = 11 });
        Assert.NotEqual(a, new OcrPage(10, 10, [Line(("y", 1, 1, 2, 2))]));
        Assert.NotEqual(a, new OcrPage(10, 10, [Line(("x", 1, 1, 2, 3))]));
    }

    [Fact]
    public void LanguageTag_NewPage_IsNullAndCopiesKeepIt()
    {
        var page = new OcrPage(200, 100, [Line(("one", 10, 20, 30, 10))]);
        Assert.Null(page.LanguageTag);

        OcrPage tagged = page with { LanguageTag = "nl-NL" };

        Assert.Equal("nl-NL", tagged.Offset(5, 5).LanguageTag);
        Assert.Equal("nl-NL", (tagged with { Lines = [] }).LanguageTag);
        Assert.Null(page.LanguageTag);
    }

    [Fact]
    public void Equality_LanguageTag_CountsWithoutCase()
    {
        var page = new OcrPage(10, 10, [Line(("x", 1, 1, 2, 2))]) { LanguageTag = "en-US" };
        OcrPage otherCase = page with { LanguageTag = "EN-us" };

        Assert.Equal(page, otherCase);
        Assert.Equal(page.GetHashCode(), otherCase.GetHashCode());
        Assert.NotEqual(page, page with { LanguageTag = "nl-NL" });
        Assert.NotEqual(page, page with { LanguageTag = null });
        Assert.Equal(page with { LanguageTag = null }, new OcrPage(10, 10, [Line(("x", 1, 1, 2, 2))]));
    }

    [Fact]
    public void ToString_AllModels_NeverShowTheRecognisedText()
    {
        const string secret = "Password123";
        var word = new OcrWordBox(secret, new PixelRect(1, 2, 3, 4));
        var line = new OcrLineBox([word]);
        var page = new OcrPage(10, 10, [line]);

        Assert.DoesNotContain(secret, word.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, line.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(secret, page.ToString(), StringComparison.Ordinal);
        Assert.Contains("Length = 11", word.ToString(), StringComparison.Ordinal);
        Assert.Contains("Words = 1", page.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Constructors_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentNullException>(() => new OcrWordBox(null!, default));
        Assert.Throws<ArgumentNullException>(() => new OcrLineBox(null!));
        Assert.Throws<ArgumentNullException>(() => new OcrPage(1, 1, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OcrPage(-1, 1, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => new OcrPage(1, -1, []));
    }
}

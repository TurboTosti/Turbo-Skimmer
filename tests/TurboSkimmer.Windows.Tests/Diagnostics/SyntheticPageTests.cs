using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Diagnostics;

public sealed class SyntheticPageTests
{
    private static readonly Rgb LightBackground = new(0xFA, 0xFA, 0xFA);
    private static readonly Rgb LightText = new(0x1F, 0x1F, 0x1F);
    private static readonly Rgb DarkBackground = new(0x1E, 0x1E, 0x1E);
    private static readonly Rgb DarkText = new(0xD4, 0xD4, 0xD4);

    [Fact]
    public void Render_OnMtaThread_ThrowsInvalidOperation()
    {
        var options = new SyntheticPageOptions(100, 50);

        // xunit runs tests on MTA thread-pool threads.
        Assert.Equal(ApartmentState.MTA, Thread.CurrentThread.GetApartmentState());
        Assert.Throws<InvalidOperationException>(() => SyntheticPage.Render(options));
    }

    [Theory]
    [InlineData(SyntheticTheme.Light, 16)]
    [InlineData(SyntheticTheme.Light, 24)]
    [InlineData(SyntheticTheme.Dark, 16)]
    [InlineData(SyntheticTheme.Dark, 24)]
    public void Render_Theme_UsesOpaqueThemeColours(SyntheticTheme theme, double size)
    {
        (Rgb background, Rgb text) = theme == SyntheticTheme.Light ? (LightBackground, LightText) : (DarkBackground, DarkText);

        SyntheticPageResult page = Render(new SyntheticPageOptions(400, 200) { Theme = theme, FontSizePx = size });

        Assert.Equal(background, page.Pixels.GetPixel(0, 0));
        Assert.All(Pixels(page.Pixels), pixel => Assert.Equal(255, pixel.Alpha));
        // Each pixel lies between the background and the text colour; the stems of the glyphs reach the text colour.
        Rgb closest = Pixels(page.Pixels).Select(pixel => pixel.Color).MinBy(color => color.DistanceSquared(text));
        Assert.True(closest.DistanceSquared(text) <= 3 * 8 * 8, $"No pixel is near the text colour {text}: closest {closest}.");
    }

    [Theory]
    [InlineData(SyntheticTheme.Light, 16)]
    [InlineData(SyntheticTheme.Dark, 24)]
    public void Render_InkBoxes_HoldEveryTextPixelAndHaveInkInside(SyntheticTheme theme, double size)
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(600, 300) { Theme = theme, FontSizePx = size });
        Rgb background = page.Pixels.GetPixel(0, 0);

        Assert.NotEmpty(page.Words);
        foreach ((int x, int y, Rgb color, _) in Pixels(page.Pixels).Where(pixel => pixel.Color != background))
        {
            // WPF filters text horizontally when it anti-aliases: ink can reach 1 px left or right of the outlines.
            SyntheticWord nearest = page.Words.MinBy(word => Distance(word.InkBox, x, y))!;
            Assert.True(page.Words.Any(word => word.InkBox.Inflate(1, 0).Contains(x, y)),
                $"The text pixel ({x}, {y}) {color} is outside every ink box grown by 1 px left and right. Nearest: " +
                $"'{nearest.Text}' {nearest.InkBox}.");
        }

        foreach (SyntheticWord word in page.Words)
        {
            Assert.True(page.Pixels.Bounds.Contains(word.InkBox));
            Assert.Contains(Pixels(page.Pixels.Crop(word.InkBox)), pixel => pixel.Color != background);
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(25)]
    public void Render_Words_HaveWholePixelBaselinesAndExactInkInsideTheInkBox(double size)
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(500, 200) { FontSizePx = size });

        Assert.NotEmpty(page.Words);
        foreach (SyntheticWord word in page.Words)
        {
            Assert.Equal(Math.Round(word.BaselineY), word.BaselineY);
            Assert.True(word.InkBounds.Left >= word.InkBox.X && word.InkBounds.Right <= word.InkBox.Right);
            Assert.True(word.InkBounds.Top >= word.InkBox.Y && word.InkBounds.Bottom <= word.InkBox.Bottom);
            // Letters stand on the baseline: the ink starts above it and ends at most a descender below it.
            Assert.True(word.InkBounds.Top < word.BaselineY);
            Assert.True(word.InkBounds.Bottom <= word.BaselineY + (0.3 * size));
        }
    }

    [Fact]
    public void ThemeColors_GiveTheColoursOfThePages()
    {
        Assert.Equal((LightBackground, LightText), SyntheticPage.ThemeColors(SyntheticTheme.Light));
        Assert.Equal((DarkBackground, DarkText), SyntheticPage.ThemeColors(SyntheticTheme.Dark));
    }

    [Fact]
    public void Render_Margins_KeepEveryWordInside()
    {
        var options = new SyntheticPageOptions(500, 260) { Margin = 30, FontSizePx = 20, LineSpacing = 1.6 };

        SyntheticPageResult page = Render(options);

        var inside = new PixelRect(30, 30, 500 - 60, 260 - 60);
        Assert.All(page.Words, word => Assert.True(inside.Contains(word.InkBox), $"{word.InkBox} is outside {inside}."));
        // 200 px for lines of 32 px: 6 lines.
        Assert.Equal(6, page.Words.Max(word => word.Line) + 1);
    }

    [Fact]
    public void Render_LinesAndWords_GoLeftToRightAndTopToBottom()
    {
        SyntheticPageResult page = Render(new SyntheticPageOptions(800, 300));

        for (int i = 1; i < page.Words.Count; i++)
        {
            SyntheticWord previous = page.Words[i - 1];
            SyntheticWord current = page.Words[i];
            if (current.Line == previous.Line)
            {
                Assert.True(current.InkBox.X > previous.InkBox.Right, $"Word {i} overlaps the word before it.");
            }
            else
            {
                Assert.Equal(previous.Line + 1, current.Line);
                Assert.True(current.InkBox.Y > previous.InkBox.Y);
            }
        }
    }

    [Fact]
    public void Render_SameSeed_GivesSamePage()
    {
        var options = new SyntheticPageOptions(400, 150) { Seed = 42 };

        SyntheticPageResult first = Render(options);
        SyntheticPageResult second = Render(options);
        SyntheticPageResult other = Render(options with { Seed = 43 });
        SyntheticPageResult noSeed = Render(options with { Seed = null });

        Assert.Equal(first.Words, second.Words);
        Assert.Equal(first.Pixels.Data, second.Pixels.Data);
        Assert.NotEqual(first.Words.Select(word => word.Text), other.Words.Select(word => word.Text));
        Assert.Equal(["the", "quick", "brown", "fox"], noSeed.Words.Take(4).Select(word => word.Text));
    }

    [Theory]
    [InlineData(0, 10, 16, 1.5, 0)]
    [InlineData(10, 0, 16, 1.5, 0)]
    [InlineData(10, 10, 0, 1.5, 0)]
    [InlineData(10, 10, 16, 0, 0)]
    [InlineData(10, 10, 16, 1.5, -1)]
    public void Render_InvalidOptions_ThrowArgumentOutOfRange(int width, int height, double size, double spacing, int margin)
    {
        var options = new SyntheticPageOptions(width, height) { FontSizePx = size, LineSpacing = spacing, Margin = margin };

        Assert.Throws<ArgumentOutOfRangeException>(() => StaRunner.Run(() => SyntheticPage.Render(options)));
    }

    private static SyntheticPageResult Render(SyntheticPageOptions options) => StaRunner.Run(() => SyntheticPage.Render(options));

    private static int Distance(PixelRect box, int x, int y) =>
        Math.Max(Math.Max(box.X - x, x - (box.Right - 1)), Math.Max(box.Y - y, y - (box.Bottom - 1)));


    private static IEnumerable<(int X, int Y, Rgb Color, byte Alpha)> Pixels(PixelBuffer pixels)
    {
        for (int y = 0; y < pixels.Height; y++)
        {
            for (int x = 0; x < pixels.Width; x++)
            {
                yield return (x, y, pixels.GetPixel(x, y), pixels.Data[(y * pixels.Stride) + (x * 4) + 3]);
            }
        }
    }
}

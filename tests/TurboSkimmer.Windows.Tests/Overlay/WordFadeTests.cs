using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

public sealed class WordFadeTests
{
    public static IEnumerable<object[]> Cases =>
        from strength in new[] { 0.1, 0.4, 0.8 }
        from dark in new[] { false, true }
        from dim in new[] { false, true }
        select new object[] { strength, dark, dim };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Render_FadeEnabled_OnlyRestMovesTowardBackground(double strength, bool dark, bool dim)
    {
        StaRunner.Run(() =>
        {
            Rgb foreground = dark ? new(230, 210, 190) : new(20, 40, 60);
            Rgb background = dark ? new(20, 40, 60) : new(230, 210, 190);
            OverlayWord word = Word(foreground, background);
            var scene = new OverlayScene(240, 100, [word], [word.Box]);
            OverlayStyle style = OverlayStyle.From(new AppSettings
            {
                FontFamily = "Consolas", FadeRestEnabled = true, FadeRestStrength = strength, DimEnabled = dim,
            });
            byte[] before = Pixels(OverlayRenderer.Render(scene, style with { FadeRestEnabled = false }));
            byte[] after = Pixels(OverlayRenderer.Render(scene, style));
            var text = OverlayText.Format(word.Split, "Consolas", 48, Brushes.Black);
            int start = 0;
            foreach (string part in new[] { word.Split.Lead, word.Split.Bold, word.Split.Rest })
            {
                Rect bounds = text.BuildHighlightGeometry(new Point(20, 70 - text.Baseline), start, part.Length).Bounds;
                bool rest = start == word.Split.Lead.Length + word.Split.Bold.Length;
                double[] expected = rest
                    ? [foreground.B + ((background.B - foreground.B) * strength),
                       foreground.G + ((background.G - foreground.G) * strength),
                       foreground.R + ((background.R - foreground.R) * strength)]
                    : [foreground.B, foreground.G, foreground.R];
                int solidPixels = 0;
                for (int y = 15; y < 75; y++)
                for (int x = (int)Math.Ceiling(bounds.Left) + 2; x < (int)bounds.Right - 2; x++)
                {
                    int index = ((y * 240) + x) * 4;
                    if (!rest) Assert.Equal(before.AsSpan(index, 4).ToArray(), after.AsSpan(index, 4).ToArray());
                    if (Math.Abs(before[index] - foreground.B) > 2 ||
                        Math.Abs(before[index + 1] - foreground.G) > 2 ||
                        Math.Abs(before[index + 2] - foreground.R) > 2) continue;
                    solidPixels++;
                    for (int channel = 0; channel < 3; channel++)
                        Assert.InRange((double)after[index + channel], expected[channel] - 8, expected[channel] + 8);
                    // WPF can round the alpha of an opaque glyph over an opaque cover down by one.
                    Assert.InRange(after[index + 3], (byte)254, (byte)255);
                }
                Assert.True(solidPixels > 20, $"Part at {start} has only {solidPixels} solid pixels.");
                start += part.Length;
            }
            // A later frame must use its own colours and strength, even when glyphs come from the cache.
            Assert.Equal(before, Pixels(OverlayRenderer.Render(scene, style with { FadeRestEnabled = false })));
        });
    }

    [Fact]
    public void Render_FadeDisabled_MatchesOriginalDrawingPathExactly()
    {
        StaRunner.Run(() =>
        {
            OverlayWord word = Word(new(20, 40, 60), new(230, 210, 190));
            var scene = new OverlayScene(240, 100, [word], [word.Box]);
            var visual = new DrawingVisual();
            TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
            using (DrawingContext context = visual.RenderOpen())
            {
                context.DrawRectangle(Brush(word.Background), null, new Rect(5, 5, 225, 85));
                WordGlyphs.Get(word.Split, "Consolas").Draw(context, Brush(word.Foreground), 48, 1, 20, 70);
            }
            var original = new RenderTargetBitmap(240, 100, 96, 96, PixelFormats.Pbgra32);
            original.Render(visual);
            Assert.Equal(Pixels(original), Pixels(OverlayRenderer.Render(scene,
                new OverlayStyle("Consolas", false, 0.25, false, 0.8))));
        });
    }

    [Theory]
    [InlineData(double.NaN, 0.4)]
    [InlineData(-1, 0.1)]
    [InlineData(2, 0.8)]
    public void From_InvalidFadeStrength_ValidatesAndKeepsEnabled(double strength, double expected)
    {
        OverlayStyle style = OverlayStyle.From(new AppSettings { FadeRestEnabled = true, FadeRestStrength = strength });
        Assert.True(style.FadeRestEnabled);
        Assert.Equal(expected, style.FadeRestStrength);
        Assert.False(OverlayStyle.Default.FadeRestEnabled);
        Assert.Equal(0.4, OverlayStyle.Default.FadeRestStrength);
    }

    private static OverlayWord Word(Rgb foreground, Rgb background) => new(
        new WordSplit("11", "MM", "HH"), new PixelRect(20, 20, 160, 50), new PixelRect(5, 5, 225, 85),
        background, foreground, 48, 20, 70, 1);

    private static SolidColorBrush Brush(Rgb rgb) => new(Color.FromRgb(rgb.R, rgb.G, rgb.B));

    private static byte[] Pixels(BitmapSource bitmap)
    {
        byte[] pixels = new byte[240 * 100 * 4];
        bitmap.CopyPixels(pixels, 240 * 4, 0);
        return pixels;
    }
}

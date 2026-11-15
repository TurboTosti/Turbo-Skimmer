using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Overlay;

/// <summary>
/// Draws an <see cref="OverlayScene"/> into a bitmap at physical size (D3): the covers in the background colour
/// of each word (R5), then each word again in its text colour with a bold start (R6, R7).
/// </summary>
/// <remarks>
/// <para>Call <see cref="Render"/> on an STA thread: WPF drawing and <see cref="RenderTargetBitmap"/> run only
/// there. The result is frozen, so any thread can read it.</para>
/// <para>The drawing uses 96 DPI, so 1 WPF unit = 1 physical pixel, and <see cref="TextFormattingMode.Ideal"/>,
/// like <see cref="WpfTextMeasurer"/>. Text is grayscale anti-aliased: ClearType colour fringes would show on
/// a transparent layered window.</para>
/// </remarks>
internal static class OverlayRenderer
{
    /// <summary>Renders the scene. Pixels without a cover or a word stay fully transparent.</summary>
    /// <param name="scene">The scene, in capture pixels. Width and height must be at least 1.</param>
    /// <param name="style">The font and the dim settings.</param>
    /// <returns>A frozen <see cref="PixelFormats.Pbgra32"/> bitmap of <c>scene.Width</c> × <c>scene.Height</c>
    /// pixels at 96 DPI.</returns>
    /// <exception cref="ArgumentException">The scene is empty (no pixels).</exception>
    /// <exception cref="InvalidOperationException">The current thread is not an STA thread.</exception>
    public static BitmapSource Render(OverlayScene scene, OverlayStyle style)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(style);
        if (scene.Width < 1 || scene.Height < 1)
        {
            throw new ArgumentException($"The scene is {scene.Width}x{scene.Height} px. It needs at least 1x1 px.", nameof(scene));
        }

        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            throw new InvalidOperationException("OverlayRenderer.Render needs an STA thread: WPF drawing runs only there.");
        }

        var visual = new DrawingVisual();
        TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
        var brushes = new BrushCache();
        using (DrawingContext context = visual.RenderOpen())
        {
            DrawDimLayer(context, scene, style);
            DrawCovers(context, scene, brushes);
            DrawWords(context, scene, style, brushes);
        }

        var bitmap = new RenderTargetBitmap(scene.Width, scene.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    /// <summary>The dim layer (R21): when <see cref="OverlayStyle.DimEnabled"/> is true, darkens the parts of the
    /// screen without text with black at <see cref="OverlayStyle.DimOpacity"/>. The text regions of
    /// <see cref="DimMask.TextRegions"/> (every text line, also lines without redrawn words) stay undimmed. A scene
    /// without text gets no dim layer.</summary>
    /// <remarks>It draws below the covers and the words, so it never darkens a redrawn word.</remarks>
    private static void DrawDimLayer(DrawingContext context, OverlayScene scene, OverlayStyle style)
    {
        if (!style.DimEnabled)
        {
            return;
        }

        var regions = DimMask.TextRegions(scene);
        if (regions.Count == 0)
        {
            return;
        }

        // Regions do not overlap, so even-odd fill excludes each one from the scene.
        var mask = new GeometryGroup { FillRule = FillRule.EvenOdd };
        mask.Children.Add(new RectangleGeometry(new Rect(0, 0, scene.Width, scene.Height)));
        foreach (var region in regions)
        {
            mask.Children.Add(new RectangleGeometry(new Rect(region.X, region.Y, region.Width, region.Height)));
        }

        mask.Freeze();
        var brush = new SolidColorBrush(Colors.Black) { Opacity = style.DimOpacity };
        brush.Freeze();
        context.DrawGeometry(brush, null, mask);
    }

    /// <summary>Fills every cover first, so no cover hides a redrawn word of a neighbour. Covers are whole
    /// pixels, so their edges are sharp.</summary>
    private static void DrawCovers(DrawingContext context, OverlayScene scene, BrushCache brushes)
    {
        foreach (OverlayWord word in scene.Words)
        {
            if (!word.Cover.IsEmpty)
            {
                context.DrawRectangle(brushes.Get(word.Background), null,
                    new Rect(word.Cover.X, word.Cover.Y, word.Cover.Width, word.Cover.Height));
            }
        }
    }

    /// <summary>The baseline that the renderer draws for a fitted baseline: the nearest whole pixel.</summary>
    /// <remarks>Screen text has its baselines on whole pixels, and WPF <c>DrawText</c> snaps the baseline too
    /// (with a guideline). On a whole pixel, the redrawn glyphs get the same vertical anti-aliasing as the
    /// original. The fit puts the baseline within about 0.4 px of the real one, so this usually gives the real
    /// baseline back.</remarks>
    public static double SnapBaseline(double baselineY) => Math.Floor(baselineY + 0.5);

    /// <summary>Draws each word with its pen origin at <see cref="OverlayWord.OriginX"/> on the snapped baseline
    /// (<see cref="SnapBaseline"/>), stretched by <see cref="OverlayWord.ScaleX"/> around the origin. The glyphs
    /// come from the <see cref="WordGlyphs"/> cache, so each distinct word is formatted only one time.</summary>
    private static void DrawWords(DrawingContext context, OverlayScene scene, OverlayStyle style, BrushCache brushes)
    {
        foreach (OverlayWord word in scene.Words)
        {
            Brush? restBrush = style.FadeRestEnabled
                ? brushes.Get(WordFade.Blend(word.Foreground, word.Background, style.FadeRestStrength))
                : null;
            WordGlyphs.Get(word.Split, style.FontFamily, style.FadeRestEnabled)
                .Draw(context, brushes.Get(word.Foreground), word.FontSizePx,
                    word.ScaleX, word.OriginX, SnapBaseline(word.BaselineY), restBrush);
        }
    }

    /// <summary>One frozen brush per colour. A page has few distinct colours, and frozen brushes render faster.</summary>
    private sealed class BrushCache
    {
        private readonly Dictionary<Rgb, SolidColorBrush> _brushes = [];

        public SolidColorBrush Get(Rgb color)
        {
            if (!_brushes.TryGetValue(color, out SolidColorBrush? brush))
            {
                brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
                brush.Freeze();
                _brushes.Add(color, brush);
            }

            return brush;
        }
    }
}

using System.Diagnostics;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Overlay;

/// <summary>
/// Lays out and renders overlays on its own STA thread (<see cref="IOverlayRenderer"/>). The UI thread stays free
/// during the whole hotkey pipeline, so the low-level hooks of <see cref="DismissWatcher"/> always answer at once.
/// </summary>
/// <remarks>
/// <para>WPF text measurement and <c>RenderTargetBitmap</c> need an STA thread. The glyph cache of
/// <see cref="WordGlyphs"/> is per thread, so measure and render on the same thread: this one. The bitmaps are
/// frozen, so the UI thread can show them.</para>
/// <para>A low-level hook that does not answer within the system timeout (LowLevelHooksTimeout) is skipped, and
/// Windows can remove it without a message. Layout and render take up to about 200 ms on a dense 1440p page, so
/// they must not run on the UI thread, which owns the hooks.</para>
/// </remarks>
internal sealed class OverlayRenderThread : IOverlayRenderer, IDisposable
{
    private readonly Thread _thread;
    private readonly Dispatcher _dispatcher;
    private readonly WpfTextMeasurer _measurer = new();

    /// <summary>Starts the thread and waits until its dispatcher runs.</summary>
    public OverlayRenderThread()
    {
        Dispatcher? dispatcher = null;
        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            dispatcher = Dispatcher.CurrentDispatcher;
            ready.Set();
            Dispatcher.Run();
        })
        {
            Name = "Turbo Skimmer render",
            IsBackground = true,
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait();
        _dispatcher = dispatcher!;
    }

    /// <inheritdoc />
    /// <remarks>A cancelled token stops the work before the layout and before the render. The layout uses
    /// <see cref="LayoutOptions.FromSettings(AppSettings, string?)"/> with <see cref="OcrPage.LanguageTag"/>, so
    /// "Bold whole syllables" follows the language of the engine that read the page (R31).</remarks>
    public Task<RenderedOverlay> RenderAsync(OcrPage page, PixelBuffer pixels, AppSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentNullException.ThrowIfNull(settings);
        return Run(() => Render(page, pixels, settings, cancellationToken), cancellationToken);
    }

    /// <summary>Loads the font and the WPF text and drawing code with a small scene, so the first hotkey press does
    /// not pay for it.</summary>
    /// <param name="fontFamily">The font of the settings.</param>
    public Task WarmUpAsync(string fontFamily)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontFamily);
        return Run(() => WarmUp(fontFamily), CancellationToken.None);
    }

    /// <summary>Stops the thread. Work that did not start yet is cancelled.</summary>
    public void Dispose()
    {
        if (_dispatcher.HasShutdownStarted)
        {
            return;
        }

        _dispatcher.InvokeShutdown();
        _thread.Join(TimeSpan.FromSeconds(5));
    }

    private Task<T> Run<T>(Func<T> work, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_dispatcher.HasShutdownStarted, this);
        return _dispatcher.InvokeAsync(work, DispatcherPriority.Normal, cancellationToken).Task;
    }

    private RenderedOverlay Render(OcrPage page, PixelBuffer pixels, AppSettings settings, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var watch = Stopwatch.StartNew();
        OverlayScene scene = OverlayLayout.Build(page, pixels, LayoutOptions.FromSettings(settings, page.LanguageTag), _measurer);
        double layoutMs = watch.Elapsed.TotalMilliseconds;
        cancellationToken.ThrowIfCancellationRequested();
        watch.Restart();
        BitmapSource bitmap = OverlayRenderer.Render(scene, OverlayStyle.From(settings));
        return new RenderedOverlay(bitmap, scene.Words.Count, layoutMs, watch.Elapsed.TotalMilliseconds);
    }

    private bool WarmUp(string fontFamily)
    {
        WordSplit split = BoldSplitter.Split("Skimmer", BoldSplitter.DefaultRatio);
        InkMetrics ink = _measurer.Measure(split, fontFamily);
        var word = new OverlayWord(split, new PixelRect(2, 4, 60, 12), new PixelRect(1, 3, 62, 14),
            new Rgb(255, 255, 255), new Rgb(0, 0, 0), 16, 2, 15, 1);
        OverlayRenderer.Render(new OverlayScene(64, 20, [word], []), new OverlayStyle(fontFamily, false, AppSettings.DefaultDimOpacity));
        return ink.HasInk;
    }
}

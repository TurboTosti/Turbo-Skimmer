using System.Windows.Media.Imaging;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Overlay;

// The parts that OverlayController uses. Each part has an interface, so tests run the state machine with fakes.
// The real parts: ScreenSource and OcrRecognizer (OverlayAdapters.cs), OverlayRenderThread, OverlayWindow,
// DismissWatcher and TrayIcon.

/// <summary>Where the hotkey captures: the monitor and, in "active window" scope, the window.</summary>
/// <param name="Monitor">The monitor rectangle in physical pixels: the monitor under the mouse, or the monitor with
/// most of the window.</param>
/// <param name="Window">The foreground window in "active window" scope, or 0.</param>
/// <param name="WindowBounds">The visible frame of <paramref name="Window"/> in physical pixels, or null.</param>
internal readonly record struct ScreenTarget(PixelRect Monitor, nint Window, PixelRect? WindowBounds);

/// <summary>Finds the monitor and window to capture, and copies screen pixels (R2).</summary>
internal interface IScreenSource
{
    /// <summary>The monitor and, in <see cref="CaptureScope.ActiveWindow"/> scope, the foreground window. Fast:
    /// call it on the UI thread.</summary>
    ScreenTarget Locate(CaptureScope scope);

    /// <summary>Copies the pixels of a screen rectangle (physical pixels) into memory, off the UI thread.</summary>
    Task<PixelBuffer> CaptureAsync(PixelRect screenRect, CancellationToken cancellationToken);
}

/// <summary>Reads the words in an image (R3), off the UI thread.</summary>
internal interface ITextRecognizer
{
    /// <summary>Reads the words.</summary>
    /// <param name="pixels">The captured image.</param>
    /// <param name="language">"auto" or a language tag from the settings.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The words. <see cref="OcrPage.LanguageTag"/> is the language that the engine used, also for
    /// "auto" (R31).</returns>
    /// <exception cref="OcrUnavailableException">Windows has no OCR language for the setting.</exception>
    Task<OcrPage> RecognizeAsync(PixelBuffer pixels, string language, CancellationToken cancellationToken);
}

/// <summary>A rendered overlay and what it took.</summary>
/// <param name="Bitmap">The frozen overlay bitmap, with the size of the capture.</param>
/// <param name="WordCount">The number of redrawn words. 0: the overlay would show nothing.</param>
/// <param name="LayoutMs">The time of <c>OverlayLayout.Build</c>.</param>
/// <param name="RenderMs">The time of <c>OverlayRenderer.Render</c>.</param>
internal sealed record RenderedOverlay(BitmapSource Bitmap, int WordCount, double LayoutMs, double RenderMs);

/// <summary>Builds the scene and renders it (D5, R5–R7), off the UI thread.</summary>
internal interface IOverlayRenderer
{
    /// <summary>Lays out the words of <paramref name="page"/> on <paramref name="pixels"/> and renders them. With
    /// <see cref="AppSettings.BoldSyllables"/> on, the bold parts end at syllable breaks of the page's
    /// <see cref="OcrPage.LanguageTag"/> (R31).</summary>
    Task<RenderedOverlay> RenderAsync(OcrPage page, PixelBuffer pixels, AppSettings settings, CancellationToken cancellationToken);
}

/// <summary>The overlay on the screen (R4). <see cref="OverlayWindow"/> is the real one.</summary>
internal interface IOverlaySurface
{
    /// <summary>True when screen captures (also the app's own) do not show the overlay (WDA_EXCLUDEFROMCAPTURE).
    /// False: live mode conceals the overlay during each capture.</summary>
    bool IsExcludedFromCapture { get; }

    /// <summary>Shows the bitmap 1:1 at the screen rectangle (physical pixels), without activation.</summary>
    void Show(PixelRect screenRect, BitmapSource bitmap);

    /// <summary>Hides the overlay.</summary>
    void Hide();

    /// <summary>Makes the shown overlay fully transparent at once, at the same place (live mode). Without capture
    /// exclusion, it returns when a screen capture no longer sees the overlay.</summary>
    void Conceal();

    /// <summary>Shows the concealed overlay again with the same pixels.</summary>
    void Reveal();
}

/// <summary>Why the overlay must close (R8, R9, D4).</summary>
internal enum DismissReason
{
    /// <summary>The user pressed Esc. The key does not reach any app.</summary>
    Escape,

    /// <summary>The user pressed another key that is not a modifier or a hotkey.</summary>
    Key,

    /// <summary>A mouse button went down, or the user turned the wheel.</summary>
    Mouse,

    /// <summary>Another window became the foreground window (for example Alt+Tab).</summary>
    Foreground,

    /// <summary>A window started to minimise.</summary>
    Minimize,

    /// <summary>The captured window moved or changed its size ("active window" scope).</summary>
    TargetMoved,
}

/// <summary>Watches the close triggers while a capture runs or the overlay is visible.</summary>
internal interface IDismissWatcher
{
    /// <summary>Raised on the UI thread for the first close trigger after <see cref="Start"/>.</summary>
    event EventHandler<DismissReason>? DismissRequested;

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/>.</summary>
    bool IsWatching { get; }

    /// <summary>Starts to watch all close triggers of the overlay.</summary>
    /// <param name="targetWindow">The captured window in "active window" scope: its moves close the overlay. 0
    /// for none.</param>
    void Start(nint targetWindow);

    /// <summary>Starts to watch only Esc (live mode, R20). Esc alone or with Shift is swallowed and raises
    /// <see cref="DismissRequested"/> with <see cref="DismissReason.Escape"/>. Clicks, scrolls, other keys and
    /// window switches do nothing.</summary>
    void StartEscapeOnly();

    /// <summary>Stops at once. No event comes after this call.</summary>
    void Stop();
}

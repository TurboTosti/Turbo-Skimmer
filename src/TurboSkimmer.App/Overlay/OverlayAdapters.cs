using TurboSkimmer.Capture;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Overlay;

/// <summary>The real <see cref="IScreenSource"/>: <see cref="ScreenCapture"/>, with the capture on a thread-pool
/// thread so that the UI thread stays free.</summary>
internal sealed class ScreenSource(ScreenCapture capture) : IScreenSource
{
    private readonly ScreenCapture _capture = capture ?? throw new ArgumentNullException(nameof(capture));

    /// <inheritdoc />
    /// <remarks>In <see cref="CaptureScope.ActiveWindow"/> scope without a usable foreground window (the desktop,
    /// a taskbar, a minimised window), the monitor under the mouse.</remarks>
    public ScreenTarget Locate(CaptureScope scope)
    {
        if (scope == CaptureScope.ActiveWindow && _capture.GetForegroundWindow() is { } window)
        {
            return new ScreenTarget(_capture.GetMonitorForRect(window.Bounds).Bounds, window.Handle, window.Bounds);
        }

        return new ScreenTarget(_capture.GetMonitorUnderCursor().Bounds, 0, null);
    }

    /// <inheritdoc />
    public Task<PixelBuffer> CaptureAsync(PixelRect screenRect, CancellationToken cancellationToken) =>
        Task.Run(() => _capture.Capture(screenRect), cancellationToken);
}

/// <summary>The real <see cref="ITextRecognizer"/>: <see cref="OcrService"/>, started on a thread-pool thread so
/// that the bitmap copy and the engine call never run on the UI thread.</summary>
internal sealed class OcrRecognizer(OcrService ocr) : ITextRecognizer
{
    private readonly OcrService _ocr = ocr ?? throw new ArgumentNullException(nameof(ocr));

    /// <inheritdoc />
    public Task<OcrPage> RecognizeAsync(PixelBuffer pixels, string language, CancellationToken cancellationToken) =>
        Task.Run(() => _ocr.RecognizeAsync(pixels, language, cancellationToken), cancellationToken);
}

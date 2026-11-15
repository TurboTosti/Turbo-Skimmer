using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Layout;
using TurboSkimmer.Ocr;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;

namespace TurboSkimmer.Overlay;

/// <summary>The state of <see cref="OverlayController"/>.</summary>
internal enum OverlayState
{
    /// <summary>No overlay and no capture.</summary>
    Idle,

    /// <summary>A capture runs: capture, OCR, layout and render. The overlay is not visible yet.</summary>
    Busy,

    /// <summary>The overlay is visible.</summary>
    Showing,

    /// <summary>Live mode runs (R20): the overlay follows the screen until the user stops it.</summary>
    Live,
}

/// <summary>The stage of a run or a live cycle, for the error message and the log.</summary>
internal enum OverlayStage
{
    /// <summary>Choose the region and copy the screen pixels.</summary>
    Capture,

    /// <summary>Windows OCR.</summary>
    Ocr,

    /// <summary>The layout and the render.</summary>
    Render,

    /// <summary>The copy into the layered window and the show.</summary>
    Show,
}

/// <summary>The times of one hotkey press, in milliseconds (R16, D6).</summary>
/// <param name="CaptureMs">Choose the region and copy the screen pixels.</param>
/// <param name="OcrMs">Windows OCR.</param>
/// <param name="LayoutMs">The font fit and the colours (<see cref="OverlayLayout"/>).</param>
/// <param name="RenderMs">The drawing into the bitmap (<see cref="OverlayRenderer"/>).</param>
/// <param name="ShowMs">The copy into the layered window and the show.</param>
/// <param name="TotalMs">From the hotkey to the visible overlay, with the thread changes between the stages.</param>
/// <param name="WordCount">The number of redrawn words.</param>
internal sealed record OverlayTimings(double CaptureMs, double OcrMs, double LayoutMs, double RenderMs, double ShowMs, double TotalMs, int WordCount)
{
    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"capture {CaptureMs:F0} ms, OCR {OcrMs:F0} ms, layout {LayoutMs:F0} ms, render {RenderMs:F0} ms, show {ShowMs:F0} ms, total {TotalMs:F0} ms, {WordCount} words");
}

/// <summary>
/// The overlay state machine (R1, R8, R9, R16, R28): Idle, Busy, Showing and Live. The overlay hotkey calls
/// <see cref="Toggle"/>.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>Idle + <see cref="Toggle"/>, live mode switch off (<see cref="AppSettings.LiveMode"/>): a run
/// starts. <see cref="CaptureRegion.Choose"/> (scope from the settings), capture, OCR, layout and render, then the
/// still overlay shows.</description></item>
/// <item><description>Idle + <see cref="Toggle"/>, live mode switch on: a live session starts, as with
/// <see cref="StartLive"/>.</description></item>
/// <item><description>Busy + <see cref="Toggle"/> or a close trigger: the run is cancelled (the content
/// changed). Nothing shows.</description></item>
/// <item><description>Showing + <see cref="Toggle"/> or a close trigger: the overlay closes at once.</description></item>
/// <item><description><see cref="StartLive"/>: a live session starts (<see cref="LiveModeLoop"/>), after the still
/// overlay closed or its run was cancelled. Live mode and the still overlay never run at the same time. The app
/// calls it when the user turns the live mode switch on.</description></item>
/// <item><description>Live + <see cref="Toggle"/>, Esc or <see cref="Reset"/> (switch off, Disable, Exit): the live
/// session stops at once. Clicks, scrolls, typing and window switches do not stop it. The controller never changes
/// the switch: the next <see cref="Toggle"/> with the switch on starts a live session again.</description></item>
/// </list>
/// <para>The <see cref="IDismissWatcher"/> watches while the state is Busy or Showing, and stops at once when the
/// state goes back to Idle. In live mode it watches only Esc.</para>
/// <para>Thread rules: use the controller on the UI thread. Its awaits come back to that thread through the
/// dispatcher's synchronization context. Capture, OCR, layout and render run on other threads (see the real
/// parts), so the UI thread stays free.</para>
/// <para>Errors: the user gets one plain-English message (<see cref="IUserNotifier"/>), and the details go to
/// <see cref="IErrorLog"/>. Messages and log entries never hold screen text (R17).</para>
/// </remarks>
internal sealed class OverlayController : IDisposable
{
    /// <summary>The message when the capture had no text to redraw.</summary>
    public const string NoTextMessage = "Turbo Skimmer found no text to redraw on the screen.";

    /// <summary>The message when Windows refused the screen capture.</summary>
    public const string CaptureFailedMessage =
        "Turbo Skimmer could not capture the screen. Windows can block this while it shows a security prompt or the lock screen. Try again.";

    /// <summary>The message when Windows OCR fails with something other than a missing language (PLAN.md notes:
    /// OCR without package identity).</summary>
    public const string OcrFailedMessage =
        "Windows text recognition is not available, so Turbo Skimmer cannot read the screen. The details are in errors.log in the folder %AppData%\\TurboSkimmer.";

    /// <summary>The message when the layout, the render or the show fails.</summary>
    public const string ShowFailedMessage =
        "Turbo Skimmer could not show the overlay. The details are in errors.log in the folder %AppData%\\TurboSkimmer.";

    private readonly Func<AppSettings> _settings;
    private readonly IScreenSource _screen;
    private readonly ITextRecognizer _ocr;
    private readonly IOverlayRenderer _renderer;
    private readonly IOverlaySurface _surface;
    private readonly IDismissWatcher _watcher;
    private readonly IUserNotifier _notifier;
    private readonly IErrorLog _log;
    private readonly LiveModeLoop _live;

    /// <summary>The cancellation of the current run while the state is Busy, else null.</summary>
    private CancellationTokenSource? _run;
    private bool _disposed;

    /// <summary>Makes the controller in the Idle state.</summary>
    /// <param name="settings">Gives the current settings. The controller reads them at the start of each run.</param>
    /// <param name="screen">Finds and captures the screen region.</param>
    /// <param name="ocr">Reads the words.</param>
    /// <param name="renderer">Lays out and renders the overlay.</param>
    /// <param name="surface">Shows the overlay.</param>
    /// <param name="watcher">Watches the close triggers.</param>
    /// <param name="notifier">Shows messages to the user.</param>
    /// <param name="log">Gets the error details.</param>
    /// <param name="liveClock">The clock of live mode. Null: <see cref="SystemLiveClock"/>. Tests give a fake clock.</param>
    public OverlayController(Func<AppSettings> settings, IScreenSource screen, ITextRecognizer ocr, IOverlayRenderer renderer,
        IOverlaySurface surface, IDismissWatcher watcher, IUserNotifier notifier, IErrorLog log, ILiveClock? liveClock = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _ocr = ocr ?? throw new ArgumentNullException(nameof(ocr));
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        _watcher = watcher ?? throw new ArgumentNullException(nameof(watcher));
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _live = new LiveModeLoop(settings, screen, ocr, renderer, surface, notifier, log, liveClock);
        _watcher.DismissRequested += OnDismissRequested;
        _live.FrameShown += OnLiveFrameShown;
        _live.Failed += OnLiveFailed;
    }

    /// <summary>Raised on the UI thread when the overlay became visible, with the times of the run. In live mode,
    /// it is raised for each new frame.</summary>
    public event EventHandler<OverlayTimings>? OverlayShown;

    /// <summary>Raised on the UI thread after each change of <see cref="State"/>.</summary>
    public event EventHandler? StateChanged;

    /// <summary>The current state.</summary>
    public OverlayState State { get; private set; } = OverlayState.Idle;

    /// <summary>The times of the last run that showed an overlay, or null.</summary>
    public OverlayTimings? LastTimings { get; private set; }

    /// <summary>The task of the last run. Tests wait for it; the app does not need it.</summary>
    internal Task LastRun { get; private set; } = Task.CompletedTask;

    /// <summary>The live-mode loop. Tests read its counters and wait for its task.</summary>
    internal LiveModeLoop Live => _live;

    /// <summary>The overlay hotkey: shows the still overlay (or starts a live session when the live mode switch is
    /// on), closes it, cancels a running capture, or stops the live session.</summary>
    public void Toggle()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        switch (State)
        {
            case OverlayState.Showing:
                Close();
                break;
            case OverlayState.Busy:
                CancelRun();
                break;
            case OverlayState.Live:
                StopLive();
                break;
            default:
                if (_settings().LiveMode)
                {
                    StartLive();
                }
                else
                {
                    LastRun = RunAsync();
                }

                break;
        }
    }

    /// <summary>Starts a live session. A still overlay closes first, and a running capture is cancelled. It does
    /// nothing while a live session runs.</summary>
    /// <param name="firstCaptureDelay">The shortest time to the first capture (see <see cref="LiveModeLoop.Start"/>).
    /// The tray item uses it, so its menu is off the screen at the first capture.</param>
    public void StartLive(TimeSpan firstCaptureDelay = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (State == OverlayState.Live)
        {
            return;
        }

        Reset();
        // The state and the watcher first: the first cycle can fail at once, and its handler goes back to Idle.
        _watcher.StartEscapeOnly();
        SetState(OverlayState.Live);
        _live.Start(firstCaptureDelay);
    }

    /// <summary>Closes the overlay, cancels the running capture or stops live mode, and goes to Idle. The app calls
    /// it when the user disables Turbo Skimmer or turns the live mode switch off.</summary>
    public void Reset()
    {
        switch (State)
        {
            case OverlayState.Showing:
                Close();
                break;
            case OverlayState.Busy:
                CancelRun();
                break;
            case OverlayState.Live:
                StopLive();
                break;
        }
    }

    /// <summary>Goes to Idle and stops listening to the watcher and the live loop. Call it on the UI thread.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Reset();
        _watcher.DismissRequested -= OnDismissRequested;
        _live.FrameShown -= OnLiveFrameShown;
        _live.Failed -= OnLiveFailed;
        _disposed = true;
    }

    private void OnDismissRequested(object? sender, DismissReason reason)
    {
        // Busy: the content under the capture changed, so the result would not match the screen.
        // Live: the watcher watches only Esc, which stops live mode.
        Reset();
    }

    private async Task RunAsync()
    {
        var total = Stopwatch.StartNew();
        var run = new CancellationTokenSource();
        _run = run;
        SetState(OverlayState.Busy);
        OverlayStage stage = OverlayStage.Capture;
        try
        {
            AppSettings settings = _settings();
            ScreenTarget target = _screen.Locate(settings.Scope);
            PixelRect region = CaptureRegion.Choose(settings.Scope, target.Monitor, target.WindowBounds);
            _watcher.Start(settings.Scope == CaptureScope.ActiveWindow ? target.Window : 0);
            var lap = Stopwatch.StartNew();
            PixelBuffer pixels = await _screen.CaptureAsync(region, run.Token);
            double captureMs = Lap(lap);
            run.Token.ThrowIfCancellationRequested();

            stage = OverlayStage.Ocr;
            OcrPage page = await _ocr.RecognizeAsync(pixels, settings.OcrLanguage, run.Token);
            double ocrMs = Lap(lap);
            run.Token.ThrowIfCancellationRequested();

            stage = OverlayStage.Render;
            RenderedOverlay overlay = await _renderer.RenderAsync(page, pixels, settings, run.Token);
            lap.Restart();
            run.Token.ThrowIfCancellationRequested();
            if (overlay.WordCount == 0)
            {
                GoIdle();
                _notifier.Notify(NoTextMessage, NoticeKind.Info);
                return;
            }

            stage = OverlayStage.Show;
            _surface.Show(region, overlay.Bitmap);
            double showMs = Lap(lap);
            _run = null;
            SetState(OverlayState.Showing);
            LastTimings = new OverlayTimings(captureMs, ocrMs, overlay.LayoutMs, overlay.RenderMs, showMs,
                total.Elapsed.TotalMilliseconds, overlay.WordCount);
            OverlayShown?.Invoke(this, LastTimings);
        }
        catch (Exception error)
        {
            // A cancelled run (the hotkey or a close trigger) already went to Idle. Its result and errors do not
            // matter any more: they belong to content that changed.
            if (!run.IsCancellationRequested)
            {
                Fail(stage, error);
            }
        }

        // The CancellationTokenSource is not disposed: Cancel can run this method's continuation inline, and a
        // source without a timer or a wait handle holds no unmanaged resources.
    }

    /// <summary>Handles a failed run: back to Idle, one message for the user, the details in the log.</summary>
    private void Fail(OverlayStage stage, Exception error)
    {
        GoIdle();
        HideSurface();
        Report("The overlay", stage, error);
    }

    /// <summary>Live mode stopped itself after an error (the loop already hid the overlay).</summary>
    private void OnLiveFailed(object? sender, LiveModeFailure failure)
    {
        if (State == OverlayState.Live)
        {
            GoIdle();
        }

        Report("Live mode", failure.Stage, failure.Error);
    }

    /// <summary>One plain-English message for the user and the details in the log (never screen text).</summary>
    private void Report(string what, OverlayStage stage, Exception error)
    {
        string message = stage switch
        {
            OverlayStage.Capture => CaptureFailedMessage,
            OverlayStage.Ocr when error is OcrUnavailableException => error.Message,
            OverlayStage.Ocr => OcrFailedMessage,
            _ => ShowFailedMessage,
        };
        _log.Write(string.Create(CultureInfo.InvariantCulture,
            $"{what} failed at the {stage} stage ({error.GetType().Name}, HRESULT 0x{error.HResult:X8})."), error);
        _notifier.Notify(message, error is OcrUnavailableException ? NoticeKind.Warning : NoticeKind.Error);
    }

    private void OnLiveFrameShown(object? sender, OverlayTimings timings)
    {
        LastTimings = timings;
        OverlayShown?.Invoke(this, timings);
    }

    /// <summary>Stops live mode at once and goes to Idle.</summary>
    private void StopLive()
    {
        _live.Stop();
        GoIdle();
    }

    private void Close()
    {
        GoIdle();
        HideSurface();
    }

    private void CancelRun()
    {
        CancellationTokenSource? run = _run;
        GoIdle();
        run?.Cancel();
    }

    /// <summary>Stops the watcher at once, forgets the run and goes to Idle.</summary>
    private void GoIdle()
    {
        _watcher.Stop();
        _run = null;
        SetState(OverlayState.Idle);
    }

    private void HideSurface()
    {
        try
        {
            _surface.Hide();
        }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException or Win32Exception)
        {
            _log.Write("Turbo Skimmer could not hide the overlay.", error);
        }
    }

    private void SetState(OverlayState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    private static double Lap(Stopwatch watch)
    {
        double ms = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        return ms;
    }
}

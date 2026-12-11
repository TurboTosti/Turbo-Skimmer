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

/// <summary>The clock of live mode. Tests give a fake clock, so they control the time.</summary>
internal interface ILiveClock
{
    /// <summary>The time since an arbitrary start. Only differences count.</summary>
    TimeSpan Now { get; }

    /// <summary>Waits <paramref name="delay"/>, or ends cancelled when <paramref name="cancellationToken"/> is
    /// cancelled.</summary>
    Task Delay(TimeSpan delay, CancellationToken cancellationToken);
}

/// <summary>The real clock: <see cref="Stopwatch"/> and <see cref="Task.Delay(TimeSpan, CancellationToken)"/>.</summary>
internal sealed class SystemLiveClock : ILiveClock
{
    private readonly long _start = Stopwatch.GetTimestamp();

    /// <summary>The one instance.</summary>
    public static SystemLiveClock Instance { get; } = new();

    /// <inheritdoc />
    public TimeSpan Now => Stopwatch.GetElapsedTime(_start);

    /// <inheritdoc />
    public Task Delay(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}

/// <summary>Why live mode stopped by itself.</summary>
/// <param name="Stage">The stage that failed.</param>
/// <param name="Error">The error.</param>
internal sealed record LiveModeFailure(OverlayStage Stage, Exception Error);

/// <summary>
/// Live mode (R20): the overlay follows the screen. About every <see cref="AppSettings.LiveIntervalMs"/> the loop
/// captures the region, and a <see cref="LiveChangeTracker"/> compares its <see cref="TileSignature"/> with the
/// frame before it.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><see cref="LiveChange.Unchanged"/>: nothing happens, and OCR does not run. Blinking tiles (a
/// text caret) and animated tiles (a video, a log that keeps scrolling, a countdown, typing) do not count as
/// changes. One exception: when the settings changed after the render of the overlay on the screen (for example
/// "Bold whole syllables", R31), the loop renders its words again with the new settings, without OCR.</description></item>
/// <item><description><see cref="LiveChange.Changed"/> with a big change (more than a quarter of the tiles: a scroll,
/// a new page), or the first frame of a region: the old overlay is concealed at once (it no longer matches the
/// screen). Then OCR runs, and the new overlay shows.</description></item>
/// <item><description><see cref="LiveChange.Changed"/> with a small change (T20,
/// <see cref="LiveChangeTracker.LastWasSmallChange"/>): only the words on the changed tiles are old. The overlay
/// shows again at once without them (<see cref="LiveChangeTracker.WithoutOldWords"/>); the rest stays on the screen,
/// so a countdown or a small animation gives no flash. Then OCR runs, and the new overlay shows. When no shown word
/// is on a changed tile, the overlay stays as it is.</description></item>
/// <item><description><see cref="LiveChange.Moving"/>: a tile became animated. The overlay can have old words on that
/// tile: it shows again at once without them, as after a small change (T20; before T20 it was concealed). Then OCR
/// runs, and the new overlay shows without the words of the moving tiles.</description></item>
/// <item><description><see cref="LiveChange.Settled"/>: an animated tile is still again. OCR runs, and the old
/// overlay stays until the new one shows: it still matches the screen, but it left out the words of that tile.</description></item>
/// <item><description>Old results: after OCR, the loop captures again (the check capture). If the tracker finds a big
/// change in this frame (a scroll while OCR ran), the result is old: the loop drops it and conceals the overlay, and
/// the next cycle reads the new frame. After a small change, the result is still right on the other tiles: it shows
/// without the words on the changed tiles, and the next cycle runs OCR again for them (T20). This check runs before
/// the render, because the render leaves out the words in the tiles that are animated now
/// (<see cref="LiveChangeTracker.WithoutOldWords"/>). So <see cref="LiveChange.Moving"/> here keeps the result.</description></item>
/// <item><description>First frame (T17, R28): until the first frame of a session shows, an OCR result shows at once,
/// like the still overlay: after one capture and one OCR call, without the check capture before the show. On a page
/// that keeps changing, that check would drop the result, and the first overlay would come one or more cycles later.
/// A result without words shows nothing, so the next result is still a first one. After the show,
/// the loop captures one more time (the look after the show). This look has the rules of the check: after a big
/// change (a scroll during OCR), the overlay is concealed at once, and the next cycle reads the new frame. After a
/// small change, or when a tile moves now, the overlay shows again without the old words (T20). The look also gives
/// the tracker the same frames as before T17, so moving areas become animated just as soon.</description></item>
/// <item><description>Stable frame (T20): the summary gives the time to the first frame after which the overlay stayed
/// on the screen for <see cref="LiveSessionStats.StableFor"/> without a full conceal.</description></item>
/// <item><description>Start delay: <see cref="Start"/> can delay the first capture (the tray menu must be off the
/// screen first). The wait for the session before counts toward this delay.</description></item>
/// <item><description>Time: the tracker gets the clock time of each capture, because some of its rules count
/// changes within a time (<see cref="LiveChangeTracker.RepeatWindow"/>, <see cref="LiveChangeTracker.StillFor"/>).</description></item>
/// <item><description>Settings: each render reads the settings of that moment, so a change that the user saves while
/// OCR runs applies to the result of that OCR call. The words keep the language tag of the engine that read them
/// (<see cref="OcrPage.LanguageTag"/>). The OCR language is the setting at the start of the OCR call.</description></item>
/// <item><description>Summary: when a session stops (<see cref="Stop"/> or an error), the loop writes one line with
/// the counts of the session to the log (<see cref="LiveSessionStats.Summary"/>). It never has screen text.</description></item>
/// <item><description>Cycles never overlap: one async loop runs them one after the other. The next cycle starts
/// one interval after the start of the last one, or right after it when it took longer. So slow cycles do not
/// pile up, frames are skipped while OCR runs, and at most one OCR call is in flight (PLAN.md notes, T4 review).</description></item>
/// <item><description>Region: in "monitor under the mouse" scope, the monitor chosen at <see cref="Start"/>. In
/// "active window" scope, the current foreground window in each cycle. A new region starts the tracker again.</description></item>
/// <item><description>Capture exclusion: Windows keeps the overlay out of the captures (WDA_EXCLUDEFROMCAPTURE),
/// so the loop never reads its own output. Without exclusion, the loop conceals the overlay during each capture
/// and writes this to the log one time.</description></item>
/// <item><description>Errors: a refused capture (a UAC prompt, the lock screen) conceals the overlay, and the next
/// cycle tries again; the log gets it one time per session. After <see cref="FailedCyclesBeforeNotice"/> failed
/// cycles in a row, the user gets <see cref="OverlayController.CaptureFailedMessage"/> one time per session. An OCR,
/// render or show error stops live mode and raises <see cref="Failed"/>.</description></item>
/// </list>
/// <para>Thread rules: like <see cref="OverlayController"/>, use the loop on the UI thread. Its awaits come back to
/// that thread; capture, OCR, layout and render run on other threads. The tile signature and the tracker run on the
/// UI thread: they take well under a millisecond at 1440p.</para>
/// </remarks>
internal sealed class LiveModeLoop
{
    /// <summary>The log line when Windows does not keep the overlay out of screen captures.</summary>
    public const string ExclusionFallbackLogLine =
        "Windows does not keep the overlay out of screen captures, so live mode hides the overlay during each capture. The overlay can flicker.";

    /// <summary>After this many failed cycles in a row, the user gets one message per session.</summary>
    public const int FailedCyclesBeforeNotice = 5;

    /// <summary>The start of the summary line that each session writes to the log when it stops.</summary>
    public const string SummaryStart = "Live mode summary:";

    /// <summary>The end of the summary when the user stopped live mode (also when the app closes).</summary>
    public const string StoppedByUser = "the user stopped it";

    private readonly Func<AppSettings> _settings;
    private readonly IScreenSource _screen;
    private readonly ITextRecognizer _ocr;
    private readonly IOverlayRenderer _renderer;
    private readonly IOverlaySurface _surface;
    private readonly IUserNotifier _notifier;
    private readonly IErrorLog _log;
    private readonly ILiveClock _clock;

    /// <summary>The cancellation of the running session, else null.</summary>
    private CancellationTokenSource? _session;

    /// <summary>The state of the running session, else null. Set and cleared together with <see cref="_session"/>.</summary>
    private SessionState? _state;
    private bool _fallbackLogged;

    /// <summary>Makes the loop. It does not run until <see cref="Start"/>.</summary>
    /// <param name="settings">Gives the current settings. The scope is read at <see cref="Start"/>; the interval and
    /// the OCR language in each cycle; the style at each render.</param>
    /// <param name="screen">Finds and captures the screen region.</param>
    /// <param name="ocr">Reads the words.</param>
    /// <param name="renderer">Lays out and renders the overlay.</param>
    /// <param name="surface">Shows the overlay.</param>
    /// <param name="notifier">Tells the user when the captures fail again and again.</param>
    /// <param name="log">Gets the error details.</param>
    /// <param name="clock">The clock. Null: <see cref="SystemLiveClock"/>.</param>
    public LiveModeLoop(Func<AppSettings> settings, IScreenSource screen, ITextRecognizer ocr, IOverlayRenderer renderer,
        IOverlaySurface surface, IUserNotifier notifier, IErrorLog log, ILiveClock? clock = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _screen = screen ?? throw new ArgumentNullException(nameof(screen));
        _ocr = ocr ?? throw new ArgumentNullException(nameof(ocr));
        _renderer = renderer ?? throw new ArgumentNullException(nameof(renderer));
        _surface = surface ?? throw new ArgumentNullException(nameof(surface));
        _notifier = notifier ?? throw new ArgumentNullException(nameof(notifier));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _clock = clock ?? SystemLiveClock.Instance;
    }

    /// <summary>Raised on the UI thread each time a new overlay frame shows, with the times of its cycle.</summary>
    public event EventHandler<OverlayTimings>? FrameShown;

    /// <summary>Raised on the UI thread when an error stopped live mode. <see cref="IsRunning"/> is false then.</summary>
    public event EventHandler<LiveModeFailure>? Failed;

    /// <summary>True between <see cref="Start"/> and <see cref="Stop"/> (or an error).</summary>
    public bool IsRunning => _session is not null;

    /// <summary>The task of the last session. Tests wait for it; the app does not need it.</summary>
    internal Task LoopTask { get; private set; } = Task.CompletedTask;

    /// <summary>The number of cycles that started, over all sessions.</summary>
    internal int CycleCount { get; private set; }

    /// <summary>The number of cycles that found no change that counts, and skipped OCR.</summary>
    internal int UnchangedCount { get; private set; }

    /// <summary>The number of results that the loop dropped because the screen changed while OCR ran.</summary>
    internal int DroppedCount { get; private set; }

    /// <summary>Starts a session. It does nothing while a session runs.</summary>
    /// <param name="firstCaptureDelay">The shortest time from now to the first capture. Zero (the default): the first
    /// capture comes at once, or when the last OCR call of the session before ends.</param>
    public void Start(TimeSpan firstCaptureDelay = default)
    {
        if (IsRunning)
        {
            return;
        }

        var session = new CancellationTokenSource();
        var state = new SessionState(_clock.Now) { FirstCaptureDelay = firstCaptureDelay };
        _session = session;
        _state = state;
        LoopTask = RunAsync(LoopTask, session, state);
    }

    /// <summary>Stops the session at once: the overlay hides, and the running cycle is cancelled. Its result never
    /// shows. The log gets the summary of the session. It does nothing when no session runs.</summary>
    public void Stop()
    {
        CancellationTokenSource? session = _session;
        SessionState? state = _state;
        if (session is null || state is null)
        {
            return;
        }

        _session = null;
        _state = null;
        session.Cancel();
        HideSurface();
        WriteSummary(state, StoppedByUser);
    }

    private async Task RunAsync(Task previous, CancellationTokenSource session, SessionState state)
    {
        // A stopped session can still wait for its last OCR call: a cancelled OCR call blocks until the engine
        // ends (PLAN.md notes, T4 review). The new session waits for it, so only one OCR call is in flight.
        await previous;
        CancellationToken token = session.Token;
        try
        {
            token.ThrowIfCancellationRequested();
            TimeSpan delay = state.FirstCaptureDelay - (_clock.Now - state.Started);
            if (delay > TimeSpan.Zero)
            {
                await _clock.Delay(delay, token);
                token.ThrowIfCancellationRequested();
            }

            state.Stats.CountStartWait((_clock.Now - state.Started).TotalMilliseconds);
            state.FixedRegion = ChooseFixedRegion();
            LogFallbackOnce();
            while (true)
            {
                TimeSpan cycleStart = _clock.Now;
                state.CycleFailed = false;
                await RunCycleAsync(state, token);
                CountFailedCycle(state);
                TimeSpan wait = Interval() - (_clock.Now - cycleStart);
                if (wait > TimeSpan.Zero)
                {
                    await _clock.Delay(wait, token);
                }

                token.ThrowIfCancellationRequested();
            }
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            Fail(state, error);
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            // Stop ended the session and already hid the overlay. The cancellation, or an error of the cancelled
            // cycle, belongs to content that is gone. A new session can already wait for this one.
        }

        // The CancellationTokenSource is not disposed: Cancel can run this method's continuation inline, and a
        // source without a timer or a wait handle holds no unmanaged resources.
    }

    /// <summary>One cycle: capture and compare. When the frame needs OCR: conceal the overlay (a big change) or show it
    /// without the old words (a small change), OCR, check, render and show.</summary>
    private async Task RunCycleAsync(SessionState state, CancellationToken token)
    {
        CycleCount++;
        state.Stats.CountCycle();
        var total = Stopwatch.StartNew();
        state.Stage = OverlayStage.Capture;
        if (TryChooseRegion(state) is not { } region)
        {
            return;
        }

        if (region != state.Region)
        {
            // Another region (the active window moved): the tiles cover other pixels, and the overlay belongs to the
            // old region.
            state.Tracker.Reset();
            state.Region = region;
            Forget(state);
        }

        PixelBuffer? pixels = await TryCaptureAsync(state, region, token);
        if (pixels is null)
        {
            return;
        }

        double captureMs = total.Elapsed.TotalMilliseconds;
        LiveChange change = Observe(state, pixels);
        state.Stats.Count(change);
        if (change == LiveChange.Changed && !state.Tracker.LastWasSmallChange)
        {
            // A big change (a scroll, a new page) or a new region: the overlay no longer matches the screen. Hide it
            // before the slow part.
            Forget(state);
        }
        else if (change is LiveChange.Changed or LiveChange.Moving)
        {
            // A small change, or a tile that moves now: only the words on those tiles are old (T20). The overlay shows
            // again without them at once, and OCR reads the new words.
            state.HasResult = false;
            await ShowWithoutOldWordsAsync(state, token);
        }
        else if (change == LiveChange.Unchanged && state.HasResult)
        {
            UnchangedCount++;
            if (!await RedrawWithNewSettingsAsync(state, token))
            {
                RevealIfFresh(state);
            }

            return;
        }
        else
        {
            // Settled, or the last result was dropped or left out words: an overlay on the screen still matches the
            // screen. It stays.
            RevealIfFresh(state);
        }

        var lap = Stopwatch.StartNew();
        state.Stage = OverlayStage.Ocr;
        OcrPage page = await _ocr.RecognizeAsync(pixels, _settings().OcrLanguage, token);
        double ocrMs = Lap(lap);
        token.ThrowIfCancellationRequested();
        state.Stats.CountOcr(ocrMs);

        // Until the first frame of the session shows, a result shows at once and gets its look after the show (see
        // the remarks). Later results get the check capture before the render.
        bool first = !state.FirstFrameShown;
        LiveChange check = LiveChange.Unchanged;
        if (!first)
        {
            if (await CheckAsync(state, region, token) is not { } found)
            {
                return;
            }

            check = found;
        }

        // The first result belongs to the last observed frame: only the words on moving tiles go. After the check
        // capture, the words on the tiles that changed since this frame go too.
        OcrPage words = first ? state.Tracker.WithoutMovingWords(page) : state.Tracker.WithoutOldWords(page);
        state.Stage = OverlayStage.Render;
        // The settings of now, not of the cycle start: a change that the user saved while OCR ran applies to this
        // render (R31). The words keep the language tag of the engine that read them.
        AppSettings settings = _settings();
        RenderedOverlay overlay = await _renderer.RenderAsync(words, pixels, settings, token);
        token.ThrowIfCancellationRequested();

        // After a small change at the check, the words on the changed tiles are missing: the next cycle reads them.
        state.HasResult = check != LiveChange.Changed;
        if (overlay.WordCount == 0)
        {
            // No text (or only on moving or changed tiles): nothing to show, and an older overlay goes. The same
            // frame does not run OCR again.
            state.Stats.CountEmpty();
            HideFrame(state);
            return;
        }

        state.Stage = OverlayStage.Show;
        lap.Restart();
        Show(state, region, overlay, words, pixels, settings);
        state.FirstFrameShown = true;
        state.Stats.CountShown(overlay.WordCount, SinceStartMs(state));
        double showMs = Lap(lap);
        FrameShown?.Invoke(this, new OverlayTimings(captureMs, ocrMs, overlay.LayoutMs, overlay.RenderMs, showMs,
            total.Elapsed.TotalMilliseconds, overlay.WordCount));
        if (first)
        {
            await LookAfterTheShowAsync(state, region, token);
        }
    }

    /// <summary>Renders the words of the overlay on the screen again when the settings changed after their render, for
    /// example when the user saved "Bold whole syllables" (R31). The screen did not change, so the words and the frame
    /// pixels still match it, and the words keep the language tag of the engine that read them. Returns false when the
    /// settings did not change or no overlay is on the screen.</summary>
    private async Task<bool> RedrawWithNewSettingsAsync(SessionState state, CancellationToken token)
    {
        AppSettings settings = _settings();
        if (state.Shown is not { } shown || shown.Settings == settings)
        {
            return false;
        }

        state.Stage = OverlayStage.Render;
        RenderedOverlay overlay = await _renderer.RenderAsync(shown.Words, shown.Pixels, settings, token);
        token.ThrowIfCancellationRequested();
        if (overlay.WordCount == 0)
        {
            HideFrame(state);
            return true;
        }

        state.Stage = OverlayStage.Show;
        Show(state, shown.Region, overlay, shown.Words, shown.Pixels, settings);
        return true;
    }

    /// <summary>The look after the show of the first result (T17): one more capture with the rules of the check
    /// capture. A big change conceals the overlay at once, and the next cycle reads the new frame. A small change, or
    /// a tile that moves now, shows the overlay again without the old words (T20).</summary>
    private async Task LookAfterTheShowAsync(SessionState state, PixelRect region, CancellationToken token)
    {
        if (await CheckAsync(state, region, token) is not { } look)
        {
            return;
        }

        if (look == LiveChange.Changed)
        {
            // The words on the changed tiles go: the next cycle reads them.
            state.HasResult = false;
        }

        if (look is LiveChange.Changed or LiveChange.Moving)
        {
            await ShowWithoutOldWordsAsync(state, token);
        }
        else
        {
            // No change. Without capture exclusion, the look concealed the overlay: show it again.
            RevealIfFresh(state);
        }
    }

    /// <summary>The check capture after OCR, and the look after the first show. Null when the capture failed, or when
    /// the result is old: a big change (a scroll during OCR) drops it and conceals the overlay, and the next cycle
    /// reads the new frame. Else the change of the new frame. A small change or a tile that started to move does not
    /// make the result old: the render leaves out the words on those tiles
    /// (<see cref="LiveChangeTracker.WithoutOldWords"/>).</summary>
    private async Task<LiveChange?> CheckAsync(SessionState state, PixelRect region, CancellationToken token)
    {
        state.Stage = OverlayStage.Capture;
        PixelBuffer? now = await TryCaptureAsync(state, region, token);
        if (now is null)
        {
            return null;
        }

        LiveChange change = Observe(state, now);
        if (change != LiveChange.Changed || state.Tracker.LastWasSmallChange)
        {
            return change;
        }

        DroppedCount++;
        state.Stats.CountDropped();
        Forget(state);
        return null;
    }

    /// <summary>Shows the overlay on the screen again without the words that touch a changed or a moving tile of the
    /// last observed frame (T20). The rest of the overlay stays right: those tiles did not change. When no shown word
    /// is old, the overlay stays as it is. When no word is left, the overlay is concealed.</summary>
    private async Task ShowWithoutOldWordsAsync(SessionState state, CancellationToken token)
    {
        if (state.Shown is not { } shown)
        {
            return;
        }

        OcrPage words = state.Tracker.WithoutOldWords(shown.Words);
        if (ReferenceEquals(words, shown.Words))
        {
            RevealIfFresh(state);
            return;
        }

        AppSettings settings = _settings();
        RenderedOverlay? overlay = null;
        if (words.WordCount > 0)
        {
            // The pixels of the shown frame give the same word colours as before.
            state.Stage = OverlayStage.Render;
            overlay = await _renderer.RenderAsync(words, shown.Pixels, settings, token);
            token.ThrowIfCancellationRequested();
        }

        if (overlay is null || overlay.WordCount == 0)
        {
            HideFrame(state);
            return;
        }

        state.Stage = OverlayStage.Show;
        Show(state, shown.Region, overlay, words, shown.Pixels, settings);
    }

    /// <summary>Puts a rendered overlay on the screen and remembers its words and settings for
    /// <see cref="ShowWithoutOldWordsAsync"/> and <see cref="RedrawWithNewSettingsAsync"/>.</summary>
    private void Show(SessionState state, PixelRect region, RenderedOverlay overlay, OcrPage words, PixelBuffer pixels,
        AppSettings settings)
    {
        _surface.Show(region, overlay.Bitmap);
        state.Concealed = false;
        state.Shown = new ShownFrame(region, words, pixels, settings);
    }

    /// <summary>Gives the tracker the frame and the time of its capture, and counts a big or a small change.</summary>
    private LiveChange Observe(SessionState state, PixelBuffer pixels)
    {
        LiveChange change = state.Tracker.Observe(TileSignature.Of(pixels), _clock.Now);
        if (state.Tracker.LastWasBigChange)
        {
            state.Stats.CountBigChange();
        }
        else if (state.Tracker.LastWasSmallChange)
        {
            state.Stats.CountSmallChange();
        }

        return change;
    }

    private double SinceStartMs(SessionState state) => (_clock.Now - state.Started).TotalMilliseconds;

    /// <summary>The region of "monitor under the mouse" scope, fixed for the session; null in "active window" scope.</summary>
    private PixelRect? ChooseFixedRegion()
    {
        CaptureScope scope = _settings().Scope;
        if (scope == CaptureScope.ActiveWindow)
        {
            return null;
        }

        return CaptureRegion.Choose(scope, _screen.Locate(scope).Monitor, null);
    }

    /// <summary>The region of this cycle. Null when Windows gave no monitor (it counts as a refused capture).</summary>
    private PixelRect? TryChooseRegion(SessionState state)
    {
        if (state.FixedRegion is { } fixedRegion)
        {
            return fixedRegion;
        }

        try
        {
            ScreenTarget target = _screen.Locate(CaptureScope.ActiveWindow);
            return CaptureRegion.Choose(CaptureScope.ActiveWindow, target.Monitor, target.WindowBounds);
        }
        catch (Exception error) when (error is ArgumentException or Win32Exception or InvalidOperationException)
        {
            CaptureFailed(state, error);
            return null;
        }
    }

    /// <summary>Captures the region. Null when Windows refused it: the overlay is concealed and the next cycle
    /// tries again.</summary>
    private async Task<PixelBuffer?> TryCaptureAsync(SessionState state, PixelRect region, CancellationToken token)
    {
        if (!_surface.IsExcludedFromCapture)
        {
            // The fallback: the overlay must not be in its own capture.
            Conceal(state);
        }

        try
        {
            PixelBuffer pixels = await _screen.CaptureAsync(region, token);
            token.ThrowIfCancellationRequested();
            return pixels;
        }
        catch (Exception error) when (!token.IsCancellationRequested && error is not OperationCanceledException)
        {
            CaptureFailed(state, error);
            return null;
        }
    }

    /// <summary>A refused capture (a UAC prompt, the lock screen): conceal, forget the result, and log it one time
    /// per session.</summary>
    private void CaptureFailed(SessionState state, Exception error)
    {
        Forget(state);
        state.CycleFailed = true;
        state.Stats.CountFailedCapture();
        if (state.CaptureFailureLogged)
        {
            return;
        }

        state.CaptureFailureLogged = true;
        _log.Write(string.Create(CultureInfo.InvariantCulture,
            $"Live mode could not capture the screen ({error.GetType().Name}, HRESULT 0x{error.HResult:X8}). It tries again in each cycle."), error);
    }

    /// <summary>Counts the failed cycles in a row. The user gets one message per session when Windows keeps refusing
    /// the capture; the loop keeps trying.</summary>
    private void CountFailedCycle(SessionState state)
    {
        if (!state.CycleFailed)
        {
            state.FailedCycles = 0;
            return;
        }

        state.FailedCycles++;
        if (state.FailedCycles >= FailedCyclesBeforeNotice && !state.CaptureFailureNotified)
        {
            state.CaptureFailureNotified = true;
            _notifier.Notify(OverlayController.CaptureFailedMessage, NoticeKind.Warning);
        }
    }

    /// <summary>Conceals the overlay and forgets the result: its pixels no longer match the screen, and the next cycle
    /// runs OCR.</summary>
    private void Forget(SessionState state)
    {
        HideFrame(state);
        state.HasResult = false;
    }

    /// <summary>Conceals the overlay until the next show: it no longer matches the screen, or it has no words. The
    /// summary counts this as a full conceal.</summary>
    private void HideFrame(SessionState state)
    {
        Conceal(state);
        state.Shown = null;
        state.Stats.CountHidden(SinceStartMs(state));
    }

    private void Conceal(SessionState state)
    {
        if (state.Concealed)
        {
            return;
        }

        // A window error here is a show error, whatever stage runs.
        OverlayStage stage = state.Stage;
        state.Stage = OverlayStage.Show;
        _surface.Conceal();
        state.Stage = stage;
        state.Concealed = true;
    }

    /// <summary>Shows the concealed overlay again when it still matches the screen (the capture fallback).</summary>
    private void RevealIfFresh(SessionState state)
    {
        if (!state.Concealed || state.Shown is null)
        {
            return;
        }

        OverlayStage stage = state.Stage;
        state.Stage = OverlayStage.Show;
        _surface.Reveal();
        state.Stage = stage;
        state.Concealed = false;
    }

    private void LogFallbackOnce()
    {
        if (_surface.IsExcludedFromCapture || _fallbackLogged)
        {
            return;
        }

        _fallbackLogged = true;
        _log.Write(ExclusionFallbackLogLine);
    }

    /// <summary>Ends the running session after an error: hide the overlay, raise <see cref="Failed"/>, and write the
    /// summary after the error line of the handler. Only a session that was not stopped gets here, so
    /// <c>_session</c> is still this session.</summary>
    private void Fail(SessionState state, Exception error)
    {
        OverlayStage stage = state.Stage;
        _session = null;
        _state = null;
        HideSurface();
        Failed?.Invoke(this, new LiveModeFailure(stage, error));
        WriteSummary(state, string.Create(CultureInfo.InvariantCulture, $"it stopped after an error at the {stage} stage"));
    }

    /// <summary>Writes the one summary line of a session to the log: counts only, never screen text.</summary>
    private void WriteSummary(SessionState state, string end)
    {
        if (state.SummaryWritten)
        {
            return;
        }

        state.SummaryWritten = true;
        LiveChangeTracker tracker = state.Tracker;
        _log.Write(state.Stats.Summary(_clock.Now - state.Started, state.Region, tracker.TileCount, tracker.MovingTiles.Count, end));
    }

    private void HideSurface()
    {
        try
        {
            _surface.Hide();
        }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException or Win32Exception)
        {
            _log.Write("Turbo Skimmer could not hide the live overlay.", error);
        }
    }

    private TimeSpan Interval() => TimeSpan.FromMilliseconds(
        Math.Clamp(_settings().LiveIntervalMs, AppSettings.MinLiveIntervalMs, AppSettings.MaxLiveIntervalMs));

    private static double Lap(Stopwatch watch)
    {
        double ms = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        return ms;
    }

    /// <summary>What one session knows about the screen and the overlay.</summary>
    /// <param name="started">The clock time of <see cref="Start"/>.</param>
    private sealed class SessionState(TimeSpan started)
    {
        /// <summary>The clock time of <see cref="Start"/>.</summary>
        public TimeSpan Started { get; } = started;

        /// <summary>The counts for the summary line.</summary>
        public LiveSessionStats Stats { get; } = new();

        /// <summary>True when the summary line is in the log.</summary>
        public bool SummaryWritten { get; set; }

        /// <summary>The shortest time from <see cref="Started"/> to the first capture.</summary>
        public TimeSpan FirstCaptureDelay { get; init; }

        /// <summary>True after the first frame of the session showed. Until then, a result shows without the check
        /// capture before the show.</summary>
        public bool FirstFrameShown { get; set; }

        /// <summary>The region of "monitor under the mouse" scope, or null in "active window" scope.</summary>
        public PixelRect? FixedRegion { get; set; }

        /// <summary>Compares each frame of <see cref="Region"/> with the frame before it.</summary>
        public LiveChangeTracker Tracker { get; } = new();

        /// <summary>The region that <see cref="Tracker"/> follows.</summary>
        public PixelRect Region { get; set; }

        /// <summary>True when OCR read a frame since the last change that counts, and the overlay left out no words of
        /// a changed tile. Then an unchanged frame needs no OCR.</summary>
        public bool HasResult { get; set; }

        /// <summary>True when nothing of the overlay is on the screen. At the start the window is hidden.</summary>
        public bool Concealed { get; set; } = true;

        /// <summary>The overlay that matches the screen (it can be concealed for a capture), or null when its pixels no
        /// longer match the screen.</summary>
        public ShownFrame? Shown { get; set; }

        /// <summary>The stage that runs now, for the error message.</summary>
        public OverlayStage Stage { get; set; } = OverlayStage.Capture;

        public bool CaptureFailureLogged { get; set; }

        /// <summary>True when a capture of the running cycle failed.</summary>
        public bool CycleFailed { get; set; }

        /// <summary>The number of failed cycles in a row.</summary>
        public int FailedCycles { get; set; }

        public bool CaptureFailureNotified { get; set; }
    }

    /// <summary>The overlay on the screen: its region, its words and the frame pixels of its render. After a small
    /// change, the loop renders these words again without the old ones (T20).</summary>
    /// <param name="Region">The screen region of the overlay.</param>
    /// <param name="Words">The words of the overlay, in frame pixels.</param>
    /// <param name="Pixels">The captured frame that the overlay was rendered on (it gives the word colours).</param>
    /// <param name="Settings">The settings of the render.</param>
    private sealed record ShownFrame(PixelRect Region, OcrPage Words, PixelBuffer Pixels, AppSettings Settings);
}

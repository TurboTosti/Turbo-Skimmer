using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// R16: the time from the hotkey to the overlay, with the real pipeline of the app (OverlayController, OCR on the
/// thread pool, layout and render on the render thread, the copy into the layered window) on the self-test's dense
/// 2560x1440 page. The capture step is replaced by the page pixels.
/// </summary>
/// <remarks>Safety (AGENTS.md): no screen capture and no visible window. The overlay window stays hidden: the
/// surface places it far outside every monitor with UpdateLayeredWindow and never shows it.</remarks>
[Collection(OcrCollection.Name)]
public sealed class HotkeyToOverlaySpeedTests(ITestOutputHelper output)
{
    /// <summary>A 2560x1440 rectangle far outside every monitor.</summary>
    private static readonly PixelRect Offscreen = new(-30000, -20000, 2560, 1440);

    [Fact]
    public void Toggle_Dense1440pPage_ShowsTheOverlayInTimeAndKeepsTheUiThreadFree()
    {
        SyntheticPageResult page = StaRunner.Run(() =>
            SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 }));

        Measurement result = DispatcherThread.Run(() => MeasureAsync(page));

        for (int i = 0; i < result.Runs.Count; i++)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Hotkey to overlay, dense 2560x1440 page at 16 px ({page.Words.Count} words), run {i + 1} ({(i == 0 ? "first press after start" : "next press")}): {result.Runs[i]}; UI thread longest pause {result.UiPausesMs[i]:F0} ms"));
        }

        Assert.Empty(result.Messages);
        Assert.Empty(result.LogEntries);
        Assert.All(result.Runs, run => Assert.True(run.TotalMs < SelfTest.MaxPipelineMs, $"Hotkey to overlay took {run}."));
        Assert.All(result.Runs, run => Assert.True(run.WordCount > 3000, $"Only {run.WordCount} words were redrawn."));
        // The UI thread owns the hooks. OCR, layout and render run elsewhere, so it pauses only for the show.
        Assert.All(result.UiPausesMs, pause => Assert.True(pause < 250, $"The UI thread did not answer for {pause:F0} ms."));
    }

    private static async Task<Measurement> MeasureAsync(SyntheticPageResult page)
    {
        var log = new FakeLog();
        var notifier = new FakeNotifier();
        var settings = new AppSettings();
        var ocr = new OcrService();
        using var renderThread = new OverlayRenderThread();
        using var window = new OverlayWindow(line => log.Write(line));
        var screen = new FakeScreen { Monitor = Offscreen, Pixels = _ => page.Pixels };

        // The app warms up OCR and the measurer at start. The word glyphs are still cold for the first press.
        await Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
        await renderThread.WarmUpAsync(settings.FontFamily);

        var controller = new OverlayController(() => settings, screen, new OcrRecognizer(ocr), renderThread,
            new HiddenSurface(window), new FakeWatcher(), notifier, log);
        var runs = new List<OverlayTimings>();
        var pauses = new List<double>();
        for (int i = 0; i < 3; i++)
        {
            var meter = new UiPauseMeter();
            controller.Toggle();
            await controller.LastRun;
            meter.Dispose();
            pauses.Add(meter.LongestPauseMs);
            Assert.Equal(OverlayState.Showing, controller.State);
            runs.Add(controller.LastTimings!);
            controller.Toggle();
        }

        return new Measurement(runs, pauses, notifier.Messages, log.Entries);
    }

    /// <summary>Live mode (T10) with the real loop and clock: the first frame, unchanged cycles, then a new page.</summary>
    [Fact]
    public void LiveMode_Dense1440pPage_ShowsNewFramesInTimeAndSkipsOcrForUnchangedFrames()
    {
        (SyntheticPageResult first, SyntheticPageResult second) = StaRunner.Run(() => (
            SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 }),
            SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 4 })));

        LiveMeasurement result = DispatcherThread.Run(() => MeasureLiveAsync(first, second));

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Live mode, dense 2560x1440 page at 16 px: first frame {result.Frames[0]}; {result.UnchangedCycles} unchanged cycles in {result.UnchangedPeriodMs:F0} ms skipped OCR; new page {result.Frames[1]}; UI thread longest pause {result.UiPauseMs:F0} ms"));
        Assert.Empty(result.Messages);
        // Only the summary of the session (T14), without an error.
        (string summary, Exception? error) = Assert.Single(result.LogEntries);
        output.WriteLine(summary);
        Assert.StartsWith(LiveModeLoop.SummaryStart, summary, StringComparison.Ordinal);
        Assert.Null(error);
        Assert.Equal(2, result.Frames.Count);
        Assert.All(result.Frames, frame => Assert.True(frame.TotalMs < SelfTest.MaxPipelineMs, $"A live frame took {frame}."));
        Assert.All(result.Frames, frame => Assert.True(frame.WordCount > 3000, $"Only {frame.WordCount} words were redrawn."));
        Assert.True(result.UnchangedCycles >= 2, $"Only {result.UnchangedCycles} unchanged cycles ran.");
        Assert.True(result.UiPauseMs < 250, $"The UI thread did not answer for {result.UiPauseMs:F0} ms.");
    }

    private static async Task<LiveMeasurement> MeasureLiveAsync(SyntheticPageResult first, SyntheticPageResult second)
    {
        var log = new FakeLog();
        var notifier = new FakeNotifier();
        var settings = new AppSettings();
        var ocr = new OcrService();
        using var renderThread = new OverlayRenderThread();
        using var window = new OverlayWindow(line => log.Write(line));
        var page = first.Pixels;
        var screen = new FakeScreen { Monitor = Offscreen, Pixels = _ => page };
        await Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
        await renderThread.WarmUpAsync(settings.FontFamily);

        var controller = new OverlayController(() => settings, screen, new OcrRecognizer(ocr), renderThread,
            new HiddenSurface(window), new FakeWatcher(), notifier, log);
        var frames = new List<OverlayTimings>();
        controller.OverlayShown += (_, timings) => frames.Add(timings);
        var meter = new UiPauseMeter();
        controller.StartLive();
        await WaitUntilAsync(() => frames.Count >= 1);

        // The same page: the next cycles only capture and compare.
        int unchangedBefore = controller.Live.UnchangedCount;
        var unchangedPeriod = Stopwatch.StartNew();
        await Task.Delay(1600);
        int unchanged = controller.Live.UnchangedCount - unchangedBefore;
        double unchangedMs = unchangedPeriod.Elapsed.TotalMilliseconds;

        // A new page: the next cycle reads it.
        page = second.Pixels;
        await WaitUntilAsync(() => frames.Count >= 2);
        controller.Toggle();
        await controller.Live.LoopTask;
        meter.Dispose();
        return new LiveMeasurement(frames, unchanged, unchangedMs, meter.LongestPauseMs, notifier.Messages, log.Entries);
    }

    /// <summary>The live mode switch (T17, R28): from the key press to the first live overlay, with the real loop and
    /// clock, for each start path of the app. Run 1 is the first press after the warm-up; the other runs stop the
    /// session (the overlay hotkey) and start it again.</summary>
    [Fact]
    public void LiveSwitch_Dense1440pPage_ShowsTheFirstLiveOverlayInTimeOnEachStartPath()
    {
        SyntheticPageResult page = StaRunner.Run(() =>
            SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 }));

        FirstFrameMeasurement result = DispatcherThread.Run(() => MeasureFirstLiveFramesAsync(page));

        foreach ((string path, double ms, OverlayTimings frame) in result.Runs)
        {
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"Key press to the first live overlay, dense 2560x1440 page at 16 px, {path}: {ms:F0} ms ({frame})"));
        }

        foreach (string line in result.LogEntries.Select(entry => entry.Message))
        {
            output.WriteLine(line);
        }

        Assert.Empty(result.Messages);
        Assert.All(result.LogEntries, entry => Assert.StartsWith(LiveModeLoop.SummaryStart, entry.Message, StringComparison.Ordinal));
        Assert.Equal(result.Sessions, result.LogEntries.Count);
        Assert.All(result.Runs, run => Assert.True(run.Ms < SelfTest.MaxPipelineMs, $"The first live overlay took {run.Ms:F0} ms ({run.Path})."));
        Assert.All(result.Runs, run => Assert.True(run.Frame.WordCount > 3000, $"Only {run.Frame.WordCount} words were redrawn ({run.Path})."));
        Assert.True(result.UiPauseMs < 250, $"The UI thread did not answer for {result.UiPauseMs:F0} ms.");
    }

    private static async Task<FirstFrameMeasurement> MeasureFirstLiveFramesAsync(SyntheticPageResult page)
    {
        var log = new FakeLog();
        var notifier = new FakeNotifier();
        var settings = new AppSettings { LiveMode = true };
        var ocr = new OcrService();
        using var renderThread = new OverlayRenderThread();
        using var window = new OverlayWindow(line => log.Write(line));
        var screen = new FakeScreen { Monitor = Offscreen, Pixels = _ => page.Pixels };
        await Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
        await renderThread.WarmUpAsync(settings.FontFamily);

        var controller = new OverlayController(() => settings, screen, new OcrRecognizer(ocr), renderThread,
            new HiddenSurface(window), new FakeWatcher(), notifier, log);
        var watch = new Stopwatch();
        var shown = new List<(double Ms, OverlayTimings Frame)>();
        controller.OverlayShown += (_, timings) => shown.Add((watch.Elapsed.TotalMilliseconds, timings));
        (string Path, Action Start)[] paths =
        [
            ("overlay hotkey with the switch on, first press after start", controller.Toggle),
            ("overlay hotkey with the switch on, next press", controller.Toggle),
            ("live-mode hotkey (switch turned on)", () => controller.StartLive()),
            ("tray item (switch turned on, 150 ms menu delay)", () => controller.StartLive(TimeSpan.FromMilliseconds(150))),
        ];
        var runs = new List<(string Path, double Ms, OverlayTimings Frame)>();
        var meter = new UiPauseMeter();
        foreach ((string path, Action start) in paths)
        {
            shown.Clear();
            watch.Restart();
            start();
            await WaitUntilAsync(() => shown.Count >= 1);
            runs.Add((path, shown[0].Ms, shown[0].Frame));
            controller.Toggle();
            await controller.Live.LoopTask;
        }

        // A start while the OCR call of the session before still runs: the new session waits for it (one OCR call in
        // flight), so this path cannot be faster than the rest of that call plus one cycle.
        shown.Clear();
        controller.Toggle();
        await Task.Delay(100);
        controller.Toggle();
        watch.Restart();
        controller.Toggle();
        await WaitUntilAsync(() => shown.Count >= 1);
        runs.Add(("overlay hotkey with the switch on, 100 ms after a start and a stop (the last OCR call still runs)", shown[0].Ms, shown[0].Frame));
        controller.Toggle();
        await controller.Live.LoopTask;

        meter.Dispose();
        return new FirstFrameMeasurement(runs, paths.Length + 2, meter.LongestPauseMs, notifier.Messages, log.Entries);
    }

    /// <summary>T20 with the real loop, clock, OCR and render thread: the dense 2560x1440 page with a countdown (6 of
    /// 920 tiles) that changes once per second. The first live frame stays on the screen: the summary gives the same
    /// time for the first frame and the first stable frame. After each change, the overlay shows again soon.</summary>
    [Fact]
    public void LiveMode_Dense1440pPageWithACountdown_TheFirstFrameStaysAndEachChangeShowsSoon()
    {
        SyntheticPageResult page = StaRunner.Run(() =>
            SyntheticPage.Render(new SyntheticPageOptions(2560, 1440) { FontSizePx = 16, LineSpacing = 1.4, Seed = 3 }));

        CountdownMeasurement result = DispatcherThread.Run(() => MeasureCountdownAsync(page));

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Live mode, dense 2560x1440 page at 16 px with a countdown that changes each second: first frame after {result.FirstFrameMs:F0} ms; " +
            $"from the capture that saw a change to the next show: {string.Join(", ", result.ChangeToShowMs.Select(ms => ms.ToString("F0", CultureInfo.InvariantCulture)))} ms; " +
            $"{result.Conceals} conceals after the first show"));
        foreach ((string message, _) in result.LogEntries)
        {
            output.WriteLine(message);
        }

        Assert.Empty(result.Messages);
        (string summary, Exception? error) = Assert.Single(result.LogEntries);
        Assert.Null(error);
        Match times = Regex.Match(summary, @"first frame after (\d+) ms \(the start waited \d+ ms\), first stable frame after (\d+) ms, 0 results dropped");
        Assert.True(times.Success, summary);
        Assert.Equal(times.Groups[1].Value, times.Groups[2].Value);
        Assert.True(int.Parse(times.Groups[2].Value, CultureInfo.InvariantCulture) < SelfTest.MaxPipelineMs, summary);
        Assert.Equal(0, result.Conceals);
        Assert.NotEmpty(result.ChangeToShowMs);
        Assert.All(result.ChangeToShowMs, ms => Assert.True(ms < SelfTest.MaxPipelineMs, $"The overlay showed {ms:F0} ms after the capture that saw a change."));
    }

    private static async Task<CountdownMeasurement> MeasureCountdownAsync(SyntheticPageResult page)
    {
        var log = new FakeLog();
        var notifier = new FakeNotifier();
        var settings = new AppSettings { LiveMode = true };
        var ocr = new OcrService();
        using var renderThread = new OverlayRenderThread();
        using var window = new OverlayWindow(line => log.Write(line));
        var countdownBlock = new PixelRect(1200, 690, 100, 24);
        var watch = new Stopwatch();
        var captures = new List<(double Ms, int State)>();
        (int State, PixelBuffer Pixels)? frame = null;
        var screen = new FakeScreen
        {
            Monitor = Offscreen,
            Pixels = _ =>
            {
                int state = 1 + (int)(watch.ElapsedMilliseconds / 1000);
                if (frame?.State != state)
                {
                    frame = (state, TestFrames.WithBlock(page.Pixels, countdownBlock, state));
                }

                captures.Add((watch.Elapsed.TotalMilliseconds, state));
                return frame.Value.Pixels;
            },
        };
        var surface = new RecordingSurface(new HiddenSurface(window), watch);
        await Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
        await renderThread.WarmUpAsync(settings.FontFamily);

        var controller = new OverlayController(() => settings, screen, new OcrRecognizer(ocr), renderThread,
            surface, new FakeWatcher(), notifier, log);
        double? firstFrameMs = null;
        controller.OverlayShown += (_, _) => firstFrameMs ??= watch.Elapsed.TotalMilliseconds;
        watch.Start();
        controller.StartLive();
        await Task.Delay(4500);
        controller.Toggle();
        await controller.Live.LoopTask;

        // For each capture that saw a new countdown state: the time to the next show.
        var changeToShow = new List<double>();
        for (int index = 1; index < captures.Count; index++)
        {
            if (captures[index].State != captures[index - 1].State
                && surface.ShowsMs.FirstOrDefault(ms => ms >= captures[index].Ms, double.NaN) is var shownMs && !double.IsNaN(shownMs))
            {
                changeToShow.Add(shownMs - captures[index].Ms);
            }
        }

        int conceals = surface.ConcealsMs.Count(ms => ms > (firstFrameMs ?? double.MaxValue));
        return new CountdownMeasurement(firstFrameMs ?? double.NaN, changeToShow, conceals, notifier.Messages, log.Entries);
    }

    private sealed record CountdownMeasurement(
        double FirstFrameMs, List<double> ChangeToShowMs, int Conceals,
        List<(string Text, NoticeKind Kind)> Messages, List<(string Message, Exception? Error)> LogEntries);

    /// <summary>A surface that records the time of each show and each conceal.</summary>
    private sealed class RecordingSurface(IOverlaySurface inner, Stopwatch watch) : IOverlaySurface
    {
        public List<double> ShowsMs { get; } = [];

        public List<double> ConcealsMs { get; } = [];

        public bool IsExcludedFromCapture => inner.IsExcludedFromCapture;

        public void Show(PixelRect screenRect, BitmapSource bitmap)
        {
            inner.Show(screenRect, bitmap);
            ShowsMs.Add(watch.Elapsed.TotalMilliseconds);
        }

        public void Hide() => inner.Hide();

        public void Conceal()
        {
            inner.Conceal();
            ConcealsMs.Add(watch.Elapsed.TotalMilliseconds);
        }

        public void Reveal() => inner.Reveal();
    }

    private sealed record FirstFrameMeasurement(
        List<(string Path, double Ms, OverlayTimings Frame)> Runs, int Sessions, double UiPauseMs,
        List<(string Text, NoticeKind Kind)> Messages, List<(string Message, Exception? Error)> LogEntries);

    /// <summary>Waits on the UI thread (its messages keep running) until <paramref name="done"/> is true.</summary>
    private static async Task WaitUntilAsync(Func<bool> done)
    {
        var watch = Stopwatch.StartNew();
        while (!done())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(20))
            {
                throw new TimeoutException("Live mode did not show the frame in 20 s.");
            }

            await Task.Delay(10);
        }
    }

    private sealed record LiveMeasurement(
        List<OverlayTimings> Frames, int UnchangedCycles, double UnchangedPeriodMs, double UiPauseMs,
        List<(string Text, NoticeKind Kind)> Messages, List<(string Message, Exception? Error)> LogEntries);

    private sealed record Measurement(
        List<OverlayTimings> Runs, List<double> UiPausesMs, List<(string Text, NoticeKind Kind)> Messages,
        List<(string Message, Exception? Error)> LogEntries);

    /// <summary>The real overlay window, placed but never shown.</summary>
    private sealed class HiddenSurface(OverlayWindow window) : IOverlaySurface
    {
        public bool IsExcludedFromCapture => window.IsExcludedFromCapture;

        public void Show(PixelRect screenRect, BitmapSource bitmap) => window.Place(screenRect, bitmap);

        public void Hide() => window.Hide();

        public void Conceal() => window.Conceal();

        public void Reveal() => window.Reveal();
    }

    /// <summary>Measures the longest time between two ticks of a fast UI-thread timer: how long the UI thread did
    /// not answer. Windows timers tick about every 15.6 ms, so that is the smallest pause it can see.</summary>
    private sealed class UiPauseMeter : IDisposable
    {
        private readonly DispatcherTimer _timer;
        private readonly Stopwatch _watch = Stopwatch.StartNew();
        private double _lastTickMs;

        public UiPauseMeter()
        {
            _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(5), DispatcherPriority.Input, OnTick, Dispatcher.CurrentDispatcher);
            _timer.Start();
        }

        public double LongestPauseMs { get; private set; }

        public void Dispose()
        {
            OnTick(null, EventArgs.Empty);
            _timer.Stop();
        }

        private void OnTick(object? sender, EventArgs e)
        {
            double now = _watch.Elapsed.TotalMilliseconds;
            LongestPauseMs = Math.Max(LongestPauseMs, now - _lastTickMs);
            _lastTickMs = now;
        }
    }
}

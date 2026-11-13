using System.Diagnostics;
using System.Globalization;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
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

    private sealed record Measurement(
        List<OverlayTimings> Runs, List<double> UiPausesMs, List<(string Text, NoticeKind Kind)> Messages,
        List<(string Message, Exception? Error)> LogEntries);

    /// <summary>The real overlay window, placed but never shown.</summary>
    private sealed class HiddenSurface(OverlayWindow window) : IOverlaySurface
    {
        public void Show(PixelRect screenRect, BitmapSource bitmap) => window.Place(screenRect, bitmap);

        public void Hide() => window.Hide();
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

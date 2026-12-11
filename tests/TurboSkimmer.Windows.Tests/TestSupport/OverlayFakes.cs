using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;

namespace TurboSkimmer.Windows.Tests.TestSupport;

// Fakes for the parts of OverlayController and LiveModeLoop. Each fake completes at once, unless the test sets a
// Pending task source: the run then waits until the test completes it. Without a synchronization context
// (StaRunner), the controller continues inline in SetResult, so the tests run in a fixed order. A fake with a
// Journal adds one word per call to it ("capture", "ocr", "render", "show", "hide", "conceal", "reveal"), so a
// test can check the order of the calls over all fakes.

internal sealed class FakeScreen : IScreenSource
{
    public PixelRect Monitor { get; set; } = new(0, 0, 200, 100);

    public nint Window { get; set; }

    public PixelRect? WindowBounds { get; set; }

    public TaskCompletionSource<PixelBuffer>? Pending { get; set; }

    public Exception? Error { get; set; }

    /// <summary>Gives the pixels of a capture. Null: a white buffer of the capture size.</summary>
    public Func<PixelRect, PixelBuffer>? Pixels { get; set; }

    public List<string>? Journal { get; set; }

    public List<CaptureScope> Located { get; } = [];

    public List<PixelRect> Captured { get; } = [];

    public ScreenTarget Locate(CaptureScope scope)
    {
        Located.Add(scope);
        return new ScreenTarget(Monitor, Window, WindowBounds);
    }

    public Task<PixelBuffer> CaptureAsync(PixelRect screenRect, CancellationToken cancellationToken)
    {
        Captured.Add(screenRect);
        Journal?.Add("capture");
        if (Error is not null)
        {
            return Task.FromException<PixelBuffer>(Error);
        }

        return Pending?.Task ?? Task.FromResult(Pixels?.Invoke(screenRect) ?? new PixelBuffer(screenRect.Width, screenRect.Height));
    }
}

/// <summary>The OCR of the overlay. Like <see cref="OcrService"/> in the app, it also gives the OCR languages for the
/// settings window (<see cref="IOcrLanguages"/>).</summary>
internal sealed class FakeOcr : ITextRecognizer, IOcrLanguages
{
    public TaskCompletionSource<OcrPage>? Pending { get; set; }

    /// <summary>The OCR languages that <see cref="GetLanguages"/> gives.</summary>
    public List<OcrLanguageOption> InstalledLanguages { get; } = [];

    /// <summary>The language that "auto" reads. Null: Windows has no OCR language.</summary>
    public OcrLanguageOption? AutoLanguage { get; set; }

    /// <summary>The number of <see cref="GetLanguages"/> and <see cref="GetAutoLanguage"/> calls.</summary>
    public int LanguageQueries { get; private set; }

    public IReadOnlyList<OcrLanguageOption> GetLanguages()
    {
        LanguageQueries++;
        return [.. InstalledLanguages];
    }

    public OcrLanguageOption? GetAutoLanguage()
    {
        LanguageQueries++;
        return AutoLanguage;
    }

    public Exception? Error { get; set; }

    /// <summary>Gives the page of a call that ends at once. Null: a page without words.</summary>
    public Func<PixelBuffer, OcrPage>? Page { get; set; }

    public List<string>? Journal { get; set; }

    public List<string> Languages { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public int Calls { get; private set; }

    /// <summary>The OCR calls that started and did not end yet.</summary>
    public int InFlight { get; private set; }

    /// <summary>The highest <see cref="InFlight"/> so far, the new call included.</summary>
    public int MaxInFlight { get; private set; }

    public Task<OcrPage> RecognizeAsync(PixelBuffer pixels, string language, CancellationToken cancellationToken)
    {
        Calls++;
        Journal?.Add("ocr");
        Languages.Add(language);
        LastToken = cancellationToken;
        MaxInFlight = Math.Max(MaxInFlight, InFlight + 1);
        if (Error is not null)
        {
            return Task.FromException<OcrPage>(Error);
        }

        Task<OcrPage> task = Pending?.Task ?? Task.FromResult(Page?.Invoke(pixels) ?? new OcrPage(pixels.Width, pixels.Height, []));
        if (!task.IsCompleted)
        {
            // Registered before the caller's await, so it runs first when the test completes the task.
            InFlight++;
            task.ContinueWith(_ => InFlight--, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }

        return task;
    }
}

internal sealed class FakeRenderer : IOverlayRenderer
{
    public int WordCount { get; set; } = 12;

    /// <summary>True: the overlay has the words of the page, as the real renderer does. False: <see cref="WordCount"/>.</summary>
    public bool CountsPageWords { get; set; }

    public TaskCompletionSource<RenderedOverlay>? Pending { get; set; }

    public Exception? Error { get; set; }

    public List<string>? Journal { get; set; }

    public int Calls { get; private set; }

    /// <summary>The pages of all calls, in order.</summary>
    public List<OcrPage> Pages { get; } = [];

    /// <summary>The settings of all calls, in order.</summary>
    public List<AppSettings> Settings { get; } = [];

    public Task<RenderedOverlay> RenderAsync(OcrPage page, PixelBuffer pixels, AppSettings settings, CancellationToken cancellationToken)
    {
        Calls++;
        Pages.Add(page);
        Settings.Add(settings);
        Journal?.Add("render");
        if (Error is not null)
        {
            return Task.FromException<RenderedOverlay>(Error);
        }

        int words = CountsPageWords ? page.Lines.Sum(line => line.Words.Count) : WordCount;
        return Pending?.Task ?? Task.FromResult(Overlay(words));
    }

    /// <summary>A rendered overlay with a tiny frozen bitmap.</summary>
    public static RenderedOverlay Overlay(int wordCount)
    {
        BitmapSource bitmap = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Pbgra32, null, new byte[4], 4);
        bitmap.Freeze();
        return new RenderedOverlay(bitmap, wordCount, 3, 4);
    }
}

internal sealed class FakeSurface : IOverlaySurface
{
    public bool IsExcludedFromCapture { get; set; } = true;

    public List<PixelRect> Shown { get; } = [];

    /// <summary>The bitmaps of all shows, in order. In memory only.</summary>
    public List<BitmapSource> Bitmaps { get; } = [];

    public List<string>? Journal { get; set; }

    public int HideCount { get; private set; }

    public int ConcealCount { get; private set; }

    public int RevealCount { get; private set; }

    public bool IsVisible { get; private set; }

    /// <summary>True when the window is visible but fully transparent.</summary>
    public bool IsConcealed { get; private set; }

    /// <summary>True when the screen shows overlay pixels.</summary>
    public bool ShowsPixels => IsVisible && !IsConcealed;

    public Exception? ShowError { get; set; }

    /// <summary>Runs after each show, so a test can check the overlay that the screen shows now.</summary>
    public Action? OnShow { get; set; }

    public void Show(PixelRect screenRect, BitmapSource bitmap)
    {
        Journal?.Add("show");
        if (ShowError is not null)
        {
            throw ShowError;
        }

        Shown.Add(screenRect);
        Bitmaps.Add(bitmap);
        IsVisible = true;
        IsConcealed = false;
        OnShow?.Invoke();
    }

    public void Hide()
    {
        Journal?.Add("hide");
        HideCount++;
        IsVisible = false;
    }

    public void Conceal()
    {
        Journal?.Add("conceal");
        ConcealCount++;
        IsConcealed = true;
    }

    public void Reveal()
    {
        Journal?.Add("reveal");
        RevealCount++;
        IsConcealed = false;
    }
}

internal sealed class FakeWatcher : IDismissWatcher
{
    public event EventHandler<DismissReason>? DismissRequested;

    public bool IsWatching { get; private set; }

    public bool IsEscapeOnly { get; private set; }

    public List<nint> Starts { get; } = [];

    public int EscapeOnlyStarts { get; private set; }

    public int Stops { get; private set; }

    public void Start(nint targetWindow)
    {
        Starts.Add(targetWindow);
        IsWatching = true;
        IsEscapeOnly = false;
    }

    public void StartEscapeOnly()
    {
        EscapeOnlyStarts++;
        IsWatching = true;
        IsEscapeOnly = true;
    }

    public void Stop()
    {
        Stops++;
        IsWatching = false;
        IsEscapeOnly = false;
    }

    /// <summary>Raises a close trigger, as the real watcher does on the UI thread.</summary>
    public void Raise(DismissReason reason)
    {
        Assert.True(IsWatching, "The real watcher raises events only while it watches.");
        Assert.True(!IsEscapeOnly || reason == DismissReason.Escape, "In live mode the real watcher raises only Escape.");
        DismissRequested?.Invoke(this, reason);
    }
}

internal sealed class FakeNotifier : IUserNotifier
{
    public List<(string Text, NoticeKind Kind)> Messages { get; } = [];

    public void Notify(string text, NoticeKind kind) => Messages.Add((text, kind));
}

internal sealed class FakeLog : IErrorLog
{
    public List<(string Message, Exception? Error)> Entries { get; } = [];

    public void Write(string message, Exception? error = null) => Entries.Add((message, error));
}

/// <summary>A controller with fakes for every part. All fakes write to one <see cref="Journal"/>.</summary>
internal sealed class ControllerRig
{
    public ControllerRig(AppSettings? settings = null)
    {
        Settings = settings ?? new AppSettings();
        Screen.Journal = Journal;
        Ocr.Journal = Journal;
        Renderer.Journal = Journal;
        Surface.Journal = Journal;
        Controller = new OverlayController(() => SettingsSource?.Invoke() ?? Settings, Screen, Ocr, Renderer, Surface, Watcher, Notifier, Log, Clock);
    }

    public AppSettings Settings { get; set; }

    /// <summary>Gives the settings instead of <see cref="Settings"/>, for example the current settings of a
    /// SettingsService. Null: <see cref="Settings"/>.</summary>
    public Func<AppSettings>? SettingsSource { get; set; }

    public FakeScreen Screen { get; } = new();

    public FakeOcr Ocr { get; } = new();

    public FakeRenderer Renderer { get; } = new();

    public FakeSurface Surface { get; } = new();

    public FakeWatcher Watcher { get; } = new();

    public FakeNotifier Notifier { get; } = new();

    public FakeLog Log { get; } = new();

    public FakeClock Clock { get; } = new();

    public List<string> Journal { get; } = [];

    public OverlayController Controller { get; }
}

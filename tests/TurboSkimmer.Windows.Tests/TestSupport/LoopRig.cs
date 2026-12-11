using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>A live-mode loop with fakes that all write to one <see cref="Journal"/>. The screen shows the frame of
/// <see cref="Seed"/>, or the frame that <see cref="Frame"/> gives.</summary>
internal sealed class LoopRig
{
    public LoopRig(AppSettings? settings = null)
    {
        Settings = settings ?? new AppSettings();
        Screen.Journal = Journal;
        Ocr.Journal = Journal;
        Renderer.Journal = Journal;
        Surface.Journal = Journal;
        Screen.Pixels = rect => Frame?.Invoke(Screen.Captured.Count - 1) ?? TestFrames.Page(rect.Width, rect.Height, Seed);
        Loop = new LiveModeLoop(() => Settings, Screen, Ocr, Renderer, Surface, Notifier, Log, Clock);
    }

    /// <summary>The settings that the loop reads. A test can change them while the loop runs.</summary>
    public AppSettings Settings { get; set; }

    public int Seed { get; set; } = 1;

    /// <summary>Gives the frame of each capture from its number (0 for the first capture of the test). Null: the
    /// frame of <see cref="Seed"/>.</summary>
    public Func<int, PixelBuffer>? Frame { get; set; }

    public FakeScreen Screen { get; } = new();

    public FakeOcr Ocr { get; } = new();

    public FakeRenderer Renderer { get; } = new();

    public FakeSurface Surface { get; } = new();

    public FakeNotifier Notifier { get; } = new();

    public FakeLog Log { get; } = new();

    public FakeClock Clock { get; } = new();

    public List<string> Journal { get; } = [];

    public LiveModeLoop Loop { get; }

    /// <summary>Ends the pending OCR call with an empty page. Later calls end at once.</summary>
    public void CompleteOcr()
    {
        TaskCompletionSource<OcrPage> pending = Ocr.Pending ?? throw new InvalidOperationException("No OCR call is pending.");
        Ocr.Pending = null;
        pending.SetResult(new OcrPage(200, 100, []));
    }
}

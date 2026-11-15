using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// The summary line of a live-mode session (T14): when a session stops, the log gets exactly one line with counts
/// only. OCR finds two words with the texts <see cref="QuietText"/> and <see cref="BusyText"/>; the line never has them.
/// </summary>
public sealed class LiveModeLoopSummaryTests(ITestOutputHelper output)
{
    private const string QuietText = "Quietword";
    private const string BusyText = "Busyword";

    [Fact]
    public void Stop_AfterASession_WritesOneSummaryLineWithCountsAndNoScreenText()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);
            rig.Seed = 2;
            rig.Clock.AdvanceMs(500);

            rig.Loop.Stop();

            (string line, Exception? error) = Assert.Single(rig.Log.Entries);
            output.WriteLine(line);
            Assert.Null(error);
            AssertNoScreenText(line);
            // The first frame stayed 1.5 s until the new page (a big change) concealed it, so it is the first stable frame.
            Assert.StartsWith($"{LiveModeLoop.SummaryStart} 2 s, 4 cycles, 2 frames shown (last 2 words), first frame after 0 ms (the start waited 0 ms), first stable frame after 0 ms, 0 results dropped, 0 empty results, OCR 2 times", line, StringComparison.Ordinal);
            Assert.Contains("; cycles: 2 changed, 2 unchanged, 0 settled, 0 moving; 1 big changes, 0 small changes; ", line, StringComparison.Ordinal);
            Assert.Contains("; 0 failed captures; 0% of 8 tiles moving at the end (region 200x100); ", line, StringComparison.Ordinal);
            Assert.EndsWith($"; {LiveModeLoop.StoppedByUser}.", line, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Stop_TwoTimes_WritesOneSummaryLine()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);

            rig.Loop.Stop();
            rig.Loop.Stop();
            rig.Clock.AdvanceMs(500);

            Assert.StartsWith(LiveModeLoop.SummaryStart, Assert.Single(rig.Log.Entries).Message, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void StopAndStart_EachSessionWritesItsOwnSummaryWithItsOwnCounts()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);
            rig.Loop.Stop();

            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);
            rig.Loop.Stop();

            string[] lines = rig.Log.Entries.Select(entry => entry.Message).ToArray();
            Assert.Equal(2, lines.Length);
            Assert.StartsWith($"{LiveModeLoop.SummaryStart} 1 s, 2 cycles, ", lines[0], StringComparison.Ordinal);
            Assert.StartsWith($"{LiveModeLoop.SummaryStart} 1 s, 3 cycles, ", lines[1], StringComparison.Ordinal);
            Assert.All(lines, AssertNoScreenText);
        });
    }

    [Fact]
    public void OcrError_WritesTheSummaryAfterTheFailedEventAndStopWritesNoSecondLine()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            var failures = new List<LiveModeFailure>();
            // The controller writes the error line in its handler: the summary must come after it.
            rig.Loop.Failed += (_, failure) =>
            {
                failures.Add(failure);
                rig.Log.Write("error line", failure.Error);
            };
            rig.Loop.Start();
            rig.Clock.AdvanceMs(500);
            rig.Ocr.Error = new InvalidOperationException("The engine broke.");
            rig.Seed = 2;

            rig.Clock.AdvanceMs(500);
            rig.Loop.Stop();

            Assert.Single(failures);
            Assert.False(rig.Loop.IsRunning);
            Assert.Equal(2, rig.Log.Entries.Count);
            Assert.Equal("error line", rig.Log.Entries[0].Message);
            (string line, Exception? error) = rig.Log.Entries[1];
            output.WriteLine(line);
            Assert.Null(error);
            Assert.StartsWith($"{LiveModeLoop.SummaryStart} 1 s, 3 cycles, 1 frames shown (last 2 words), ", line, StringComparison.Ordinal);
            Assert.EndsWith("; it stopped after an error at the Ocr stage.", line, StringComparison.Ordinal);
            AssertNoScreenText(line);
        });
    }

    [Fact]
    public void FailedCaptures_AreCountedInTheSummary()
    {
        StaRunner.Run(() =>
        {
            LoopRig rig = NewRig();
            rig.Loop.Start();
            rig.Screen.Error = new InvalidOperationException("Access is denied.");
            rig.Clock.AdvanceMs(500);
            rig.Clock.AdvanceMs(500);

            rig.Loop.Stop();

            string line = rig.Log.Entries[^1].Message;
            output.WriteLine(line);
            Assert.StartsWith(LiveModeLoop.SummaryStart, line, StringComparison.Ordinal);
            Assert.Contains("; 2 failed captures; ", line, StringComparison.Ordinal);
            Assert.Single(rig.Log.Entries, entry => entry.Message.StartsWith(LiveModeLoop.SummaryStart, StringComparison.Ordinal));
        });
    }

    [Fact]
    public void Controller_StartLiveThenTheOverlayHotkey_WritesOneSummaryLine()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            rig.Clock.AdvanceMs(500);

            rig.Controller.Toggle();

            Assert.Equal(OverlayState.Idle, rig.Controller.State);
            (string line, Exception? error) = Assert.Single(rig.Log.Entries);
            Assert.StartsWith($"{LiveModeLoop.SummaryStart} 1 s, 2 cycles, ", line, StringComparison.Ordinal);
            Assert.EndsWith($"; {LiveModeLoop.StoppedByUser}.", line, StringComparison.Ordinal);
            Assert.Null(error);
        });
    }

    [Fact]
    public void Controller_DisposeWhileLive_WritesOneSummaryLine()
    {
        StaRunner.Run(() =>
        {
            var rig = new ControllerRig();
            rig.Controller.StartLive();
            rig.Clock.AdvanceMs(500);

            rig.Controller.Dispose();
            rig.Controller.Dispose();

            Assert.StartsWith(LiveModeLoop.SummaryStart, Assert.Single(rig.Log.Entries).Message, StringComparison.Ordinal);
        });
    }

    /// <summary>A rig on the default 200x100 region (4 x 2 = 8 tiles). OCR finds two words, and the overlay has them.</summary>
    private static LoopRig NewRig()
    {
        var rig = new LoopRig();
        rig.Renderer.CountsPageWords = true;
        rig.Ocr.Page = pixels => new OcrPage(pixels.Width, pixels.Height,
        [
            new OcrLineBox([new OcrWordBox(QuietText, new PixelRect(10, 10, 60, 12))]),
            new OcrLineBox([new OcrWordBox(BusyText, new PixelRect(110, 60, 60, 12))]),
        ]);
        return rig;
    }

    private static void AssertNoScreenText(string line)
    {
        Assert.DoesNotContain(QuietText, line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(BusyText, line, StringComparison.OrdinalIgnoreCase);
    }
}

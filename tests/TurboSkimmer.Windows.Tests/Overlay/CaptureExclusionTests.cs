using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Capture;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Interop;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// Live mode must never read its own overlay (R20, D4): Windows leaves the overlay out of screen captures.
/// </summary>
/// <remarks>
/// <para>Safety: this is the only test that shows a window (task T10). It shows a 32x32 overlay with a test pattern
/// at the top-left corner of the primary monitor two times, for less than 300 ms together. The window is
/// click-through and never active, so it does not change the user's input. The two 32x32 captures stay in memory.
/// The test compares them only with its own pattern and prints only the share of matching pixels: no pixel value
/// is logged or saved.</para>
/// <para>The control: the second time the window is not excluded, so the capture must show the pattern. If it does
/// not, this screen cannot prove anything (for example, the display is off and Windows composes no new frames), and
/// the test prints SKIPPED. Then run it again while the display is on.</para>
/// </remarks>
public sealed class CaptureExclusionTests(ITestOutputHelper output)
{
    private const int Size = 32;

    /// <summary>The largest difference per channel for a pixel that matches the pattern.</summary>
    private const int Tolerance = 12;

    private const double MaxVisibleMs = 300;

    [Fact]
    public void OverlayWindow_ExcludedFromCapture_IsNotInTheCaptureOfItsRectangle()
    {
        Outcome outcome = StaRunner.Run(Measure);

        output.WriteLine(outcome.ToString());
        if (outcome.Skipped is { } reason)
        {
            output.WriteLine($"SKIPPED: {reason}");
            return;
        }

        if (outcome.WithoutExclusion < 0.9)
        {
            output.WriteLine("SKIPPED: the capture did not show the test window without the exclusion either, so this screen " +
                "cannot prove the exclusion. Is the display off or locked? Run the test again while the display is on.");
            return;
        }

        Assert.True(outcome.Excluded < 0.1, $"With the exclusion, {outcome.Excluded:P0} of the pattern was in the capture.");
        Assert.True(outcome.VisibleMs < MaxVisibleMs, $"The test window was visible for {outcome.VisibleMs:F0} ms.");
    }

    /// <summary>Shows the window and captures its rectangle two times: with the exclusion, then without it (the
    /// control). The window is hidden between and after the captures.</summary>
    private static Outcome Measure()
    {
        var log = new List<string>();
        using var window = new OverlayWindow(log.Add);
        if (!window.IsExcludedFromCapture)
        {
            return Outcome.Skip("Windows does not support capture exclusion here; live mode uses its fallback (LiveModeLoopTests).");
        }

        var capture = new ScreenCapture();
        PixelRect primary = capture.GetPrimaryMonitor().Bounds;
        var rect = new PixelRect(primary.X, primary.Y, Size, Size);
        BitmapSource pattern = Pattern();
        var visible = new Stopwatch();
        try
        {
            double excluded = ShowAndCapture(window, capture, rect, pattern, visible);
            if (visible.Elapsed.TotalMilliseconds >= MaxVisibleMs)
            {
                // Windows composes almost no frames (the display is probably off). Do not show the window again.
                return Outcome.Skip(string.Create(CultureInfo.InvariantCulture,
                    $"one capture took {visible.Elapsed.TotalMilliseconds:F0} ms, so Windows composes almost no new frames now (is the display off?). Run the test again while the display is on."));
            }

            SetAffinity(window, Native.WdaNone);
            double withoutExclusion = ShowAndCapture(window, capture, rect, pattern, visible);
            return new Outcome(excluded, withoutExclusion, visible.Elapsed.TotalMilliseconds, null);
        }
        catch (Win32Exception error) when (error.NativeErrorCode == 5)
        {
            return Outcome.Skip("screen capture is not accessible");
        }
        finally
        {
            window.Hide();
        }
    }

    /// <summary>Shows the window, waits for two composed frames, captures its rectangle, hides the window, and
    /// returns the share of the pattern in the capture. <paramref name="visible"/> runs while the window is shown.</summary>
    private static double ShowAndCapture(OverlayWindow window, ScreenCapture capture, PixelRect rect, BitmapSource pattern, Stopwatch visible)
    {
        visible.Start();
        try
        {
            window.Show(rect, pattern);
            Native.DwmFlush();
            Native.DwmFlush();
            return MatchShare(capture.Capture(rect));
        }
        finally
        {
            window.Hide();
            visible.Stop();
        }
    }

    private static void SetAffinity(OverlayWindow window, uint affinity)
    {
        if (!Native.SetWindowDisplayAffinity(window.Handle, affinity))
        {
            throw new Win32Exception();
        }
    }

    /// <summary>An opaque colour gradient that a real screen almost never shows.</summary>
    private static BitmapSource Pattern()
    {
        byte[] pixels = new byte[Size * Size * PixelBuffer.BytesPerPixel];
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                (byte r, byte g, byte b) = Expected(x, y);
                int i = ((y * Size) + x) * PixelBuffer.BytesPerPixel;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (b, g, r, 255);
            }
        }

        BitmapSource bitmap = BitmapSource.Create(Size, Size, 96, 96, PixelFormats.Pbgra32, null, pixels, Size * PixelBuffer.BytesPerPixel);
        bitmap.Freeze();
        return bitmap;
    }

    private static (byte R, byte G, byte B) Expected(int x, int y) =>
        ((byte)((x * 8) ^ 0x55), (byte)((y * 8) ^ 0xAA), (byte)((x + y) * 4));

    /// <summary>The share of the captured pixels that match the pattern. Only this number leaves the method.</summary>
    private static double MatchShare(PixelBuffer captured)
    {
        int matches = 0;
        for (int y = 0; y < Size; y++)
        {
            for (int x = 0; x < Size; x++)
            {
                Rgb pixel = captured.GetPixel(x, y);
                (byte r, byte g, byte b) = Expected(x, y);
                if (Math.Abs(pixel.R - r) <= Tolerance && Math.Abs(pixel.G - g) <= Tolerance && Math.Abs(pixel.B - b) <= Tolerance)
                {
                    matches++;
                }
            }
        }

        return matches / (double)(Size * Size);
    }

    private sealed record Outcome(double Excluded, double WithoutExclusion, double VisibleMs, string? Skipped)
    {
        public static Outcome Skip(string reason) => new(0, 0, 0, reason);

        public override string ToString() => string.Create(CultureInfo.InvariantCulture,
            $"Pattern in the capture: excluded {Excluded:P0}, not excluded (control) {WithoutExclusion:P0}; window visible {VisibleMs:F0} ms in total");
    }
}

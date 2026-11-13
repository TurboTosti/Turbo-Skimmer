using System.ComponentModel;
using System.Diagnostics;
using TurboSkimmer.Capture;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Capture;

/// <summary>
/// Screen capture tests. Safety (AGENTS.md): they show no window, and the only capture is a 64x64 corner of the
/// primary monitor, kept in memory and never saved.
/// </summary>
public sealed class ScreenCaptureTests(ITestOutputHelper output)
{
    /// <summary>ERROR_ACCESS_DENIED. A sandbox (for example the Codex sandbox) refuses BitBlt with this code.</summary>
    private const int AccessDenied = 5;

    private readonly ScreenCapture _capture = new();

    [Fact]
    public void Capture_64x64AtPrimaryTopLeft_GivesOpaqueBgraBufferOfThatSize()
    {
        MonitorInfo primary = _capture.GetPrimaryMonitor();
        var rect = new PixelRect(primary.Bounds.X, primary.Bounds.Y, 64, 64);

        var stopwatch = Stopwatch.StartNew();
        PixelBuffer pixels;
        try
        {
            pixels = _capture.Capture(rect);
        }
        catch (Win32Exception error) when (error.NativeErrorCode == AccessDenied)
        {
            // AGENTS.md (safety rules): a sandbox that denies the capture is not a failure of the capture code.
            output.WriteLine("SKIPPED: screen capture is not accessible");
            return;
        }

        stopwatch.Stop();

        output.WriteLine($"Capture of {rect}: {stopwatch.Elapsed.TotalMilliseconds:F2} ms");
        Assert.Equal(64, pixels.Width);
        Assert.Equal(64, pixels.Height);
        Assert.Equal(64 * PixelBuffer.BytesPerPixel, pixels.Stride);
        Assert.Equal(64 * 64 * PixelBuffer.BytesPerPixel, pixels.Data.Length);
        for (int i = 3; i < pixels.Data.Length; i += PixelBuffer.BytesPerPixel)
        {
            Assert.Equal(255, pixels.Data[i]);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    [InlineData(-3, 5)]
    public void Capture_EmptyRect_ThrowsArgumentOutOfRange(int width, int height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _capture.Capture(new PixelRect(0, 0, width, height)));
    }

    [Fact]
    public void GetPrimaryMonitor_IsAtTheOriginWithWorkAreaInside()
    {
        MonitorInfo primary = _capture.GetPrimaryMonitor();

        output.WriteLine(primary.ToString());
        Assert.True(primary.IsPrimary);
        Assert.Equal(0, primary.Bounds.X);
        Assert.Equal(0, primary.Bounds.Y);
        AssertSane(primary);
    }

    [Fact]
    public void GetMonitorUnderCursor_GivesAMonitorWithSaneValues()
    {
        MonitorInfo monitor = _capture.GetMonitorUnderCursor();

        output.WriteLine(monitor.ToString());
        AssertSane(monitor);
    }

    [Fact]
    public void GetMonitorForRect_RectOnPrimary_GivesPrimary()
    {
        MonitorInfo primary = _capture.GetPrimaryMonitor();

        MonitorInfo monitor = _capture.GetMonitorForRect(new PixelRect(10, 10, 100, 100));

        Assert.Equal(primary, monitor);
    }

    [Fact]
    public void GetMonitorForRect_RectOnNoMonitor_GivesTheNearestMonitor()
    {
        MonitorInfo monitor = _capture.GetMonitorForRect(new PixelRect(-1_000_000, -1_000_000, 10, 10));

        AssertSane(monitor);
    }

    [Fact]
    public void GetForegroundWindow_IsNullOrAnotherProcessesVisibleWindow()
    {
        // Reads which window is in front; changes nothing. The test host has no window of its own.
        ForegroundWindowInfo? window = _capture.GetForegroundWindow();

        output.WriteLine(window is null ? "No capture target in front." : $"Foreground window bounds {window.Bounds}");
        if (window is not null)
        {
            Assert.NotEqual(0, window.Handle);
            Assert.False(window.Bounds.IsEmpty);
        }
    }

    [Theory]
    [InlineData(200u, 100, false, "Notepad", true)]
    [InlineData(100u, 100, false, "Notepad", false)] // our own window
    [InlineData(200u, 100, true, "Notepad", false)] // minimised
    [InlineData(200u, 100, false, "Progman", false)] // desktop
    [InlineData(200u, 100, false, "WorkerW", false)] // desktop behind the icons
    [InlineData(200u, 100, false, "Shell_TrayWnd", false)] // taskbar
    [InlineData(200u, 100, false, "Shell_SecondaryTrayWnd", false)] // taskbar on another monitor
    [InlineData(200u, 100, false, "progman", true)] // class names compare exactly
    [InlineData(200u, 100, false, "", true)]
    public void IsCaptureTarget_Window_SkipsOwnMinimisedDesktopAndTaskbar(
        uint windowProcess, int ownProcess, bool minimised, string className, bool expected)
    {
        Assert.Equal(expected, ScreenCapture.IsCaptureTarget(windowProcess, ownProcess, minimised, className));
    }

    private static void AssertSane(MonitorInfo monitor)
    {
        Assert.NotEqual(0, monitor.Handle);
        Assert.False(monitor.Bounds.IsEmpty);
        Assert.True(monitor.Bounds.Contains(monitor.WorkArea), $"WorkArea {monitor.WorkArea} is outside {monitor.Bounds}.");
        Assert.InRange(monitor.Dpi, 96, 96 * 5);
        Assert.Equal(monitor.Dpi / 96.0, monitor.Scale);
        Assert.False(string.IsNullOrEmpty(monitor.DeviceName));
    }
}

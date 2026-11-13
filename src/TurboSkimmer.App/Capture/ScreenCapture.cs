using System.ComponentModel;
using System.Runtime.InteropServices;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Capture;

/// <summary>
/// Finds monitors and the foreground window, and copies screen pixels into memory (R2, D3).
/// </summary>
/// <remarks>
/// <para>Every method switches the calling thread to per-monitor DPI awareness v2 for the duration of the call.
/// So the cursor, monitor, window and capture coordinates are physical pixels, also in a process that is not
/// DPI aware (for example a test host).</para>
/// <para>Privacy (R17): a capture lives only in the returned <see cref="PixelBuffer"/>. This class never writes
/// pixels to a file, the clipboard or a log.</para>
/// </remarks>
internal sealed class ScreenCapture
{
    /// <summary>Window classes of the desktop and the taskbars. "Active window only" has nothing to read there.</summary>
    private static readonly HashSet<string> ShellWindowClasses =
        new(["Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd"], StringComparer.Ordinal);

    /// <summary>The monitor under the mouse pointer. If Windows cannot read the pointer (for example on the
    /// secure desktop), the primary monitor.</summary>
    public MonitorInfo GetMonitorUnderCursor()
    {
        using var dpi = DpiScope.PerMonitorV2();
        nint monitor = Native.GetCursorPos(out Native.Point cursor)
            ? Native.MonitorFromPoint(cursor, Native.MonitorDefaultToNearest)
            : Native.MonitorFromPoint(default, Native.MonitorDefaultToPrimary);
        return Describe(monitor);
    }

    /// <summary>The monitor that has the largest part of <paramref name="screenRect"/>, or the nearest monitor
    /// when the rectangle is on no monitor.</summary>
    public MonitorInfo GetMonitorForRect(PixelRect screenRect)
    {
        using var dpi = DpiScope.PerMonitorV2();
        var rect = new Native.Rect { Left = screenRect.X, Top = screenRect.Y, Right = screenRect.Right, Bottom = screenRect.Bottom };
        return Describe(Native.MonitorFromRect(in rect, Native.MonitorDefaultToNearest));
    }

    /// <summary>The primary monitor. Its top-left corner is (0, 0).</summary>
    public MonitorInfo GetPrimaryMonitor()
    {
        using var dpi = DpiScope.PerMonitorV2();
        return Describe(Native.MonitorFromPoint(default, Native.MonitorDefaultToPrimary));
    }

    /// <summary>
    /// The foreground window and its visible frame, or null when there is nothing to read: no foreground window,
    /// a window of this process, a minimised window, the desktop or a taskbar.
    /// </summary>
    public ForegroundWindowInfo? GetForegroundWindow()
    {
        using var dpi = DpiScope.PerMonitorV2();
        nint window = Native.GetForegroundWindow();
        if (window == 0)
        {
            return null;
        }

        Native.GetWindowThreadProcessId(window, out uint processId);
        if (!IsCaptureTarget(processId, Environment.ProcessId, Native.IsIconic(window), GetClassName(window)))
        {
            return null;
        }

        PixelRect bounds = GetFrameBounds(window);
        return bounds.IsEmpty ? null : new ForegroundWindowInfo(window, bounds);
    }

    /// <summary>
    /// Copies the screen pixels of <paramref name="screenRect"/> (virtual-screen coordinates, physical pixels)
    /// into a new buffer: BGRA, top-down, alpha 255. Parts outside every monitor are black.
    /// </summary>
    /// <remarks>BitBlt with CAPTUREBLT also copies layered windows. Windows that set
    /// WDA_EXCLUDEFROMCAPTURE (the overlay) are left out by Windows.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The rectangle is empty.</exception>
    /// <exception cref="Win32Exception">Windows refused the capture, for example on the secure desktop.</exception>
    public PixelBuffer Capture(PixelRect screenRect)
    {
        if (screenRect.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(screenRect), screenRect, "The capture rectangle must not be empty.");
        }

        using var dpi = DpiScope.PerMonitorV2();
        nint screenDc = 0;
        nint memoryDc = 0;
        nint bitmap = 0;
        nint previousObject = 0;
        try
        {
            screenDc = Native.GetDC(0);
            if (screenDc == 0)
            {
                throw new Win32Exception("Windows did not give access to the screen.");
            }

            memoryDc = Native.CreateCompatibleDC(screenDc);
            if (memoryDc == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            Native.BitmapInfo info = TopDown32BitInfo(screenRect.Width, screenRect.Height);
            bitmap = Native.CreateDIBSection(memoryDc, in info, Native.DibRgbColors, out nint bits, 0, 0);
            if (bitmap == 0 || bits == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            previousObject = Native.SelectObject(memoryDc, bitmap);
            if (!Native.BitBlt(memoryDc, 0, 0, screenRect.Width, screenRect.Height, screenDc, screenRect.X, screenRect.Y,
                    Native.SrcCopy | Native.CaptureBlt))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error());
            }

            // GDI can batch drawing calls. Finish them before the bits are read.
            Native.GdiFlush();
            var pixels = new PixelBuffer(screenRect.Width, screenRect.Height);
            Marshal.Copy(bits, pixels.Data, 0, pixels.Data.Length);
            // The screen DIB leaves alpha undefined.
            Bgra.SetOpaque(pixels.Data);
            return pixels;
        }
        finally
        {
            if (previousObject != 0)
            {
                Native.SelectObject(memoryDc, previousObject);
            }

            if (bitmap != 0)
            {
                Native.DeleteObject(bitmap);
            }

            if (memoryDc != 0)
            {
                Native.DeleteDC(memoryDc);
            }

            if (screenDc != 0)
            {
                _ = Native.ReleaseDC(0, screenDc);
            }
        }
    }

    /// <summary>True when the foreground window has something to read: it is not ours, not minimised, and not
    /// the desktop or a taskbar.</summary>
    internal static bool IsCaptureTarget(uint windowProcessId, int ownProcessId, bool isMinimised, string className) =>
        windowProcessId != (uint)ownProcessId && !isMinimised && !ShellWindowClasses.Contains(className);

    private static MonitorInfo Describe(nint monitor)
    {
        var info = new Native.MonitorInfoEx { Size = Marshal.SizeOf<Native.MonitorInfoEx>(), DeviceName = string.Empty };
        if (monitor == 0 || !Native.GetMonitorInfo(monitor, ref info))
        {
            throw new InvalidOperationException("Windows did not describe the monitor.");
        }

        // GetDpiForMonitor can fail on very old drivers. 96 DPI (100%) is the safe default.
        int dpi = Native.GetDpiForMonitor(monitor, Native.MdtEffectiveDpi, out uint dpiX, out _) == 0 && dpiX > 0
            ? (int)dpiX
            : 96;
        return new MonitorInfo(monitor, ToPixelRect(info.Monitor), ToPixelRect(info.WorkArea), dpi,
            (info.Flags & Native.MonitorInfoFPrimary) != 0, info.DeviceName ?? string.Empty);
    }

    private static PixelRect GetFrameBounds(nint window)
    {
        // The DWM frame bounds leave out the invisible resize borders of Windows 10 and 11 windows.
        if (Native.DwmGetWindowAttribute(window, Native.DwmwaExtendedFrameBounds, out Native.Rect frame,
                Marshal.SizeOf<Native.Rect>()) == 0)
        {
            return ToPixelRect(frame);
        }

        return Native.GetWindowRect(window, out Native.Rect rect) ? ToPixelRect(rect) : PixelRect.Empty;
    }

    private static string GetClassName(nint window)
    {
        // Window class names have at most 256 characters.
        var buffer = new char[257];
        int length = Native.GetClassName(window, buffer, buffer.Length);
        return length > 0 ? new string(buffer, 0, length) : string.Empty;
    }

    private static Native.BitmapInfo TopDown32BitInfo(int width, int height) => new()
    {
        Header = new Native.BitmapInfoHeader
        {
            Size = Marshal.SizeOf<Native.BitmapInfoHeader>(),
            Width = width,
            Height = -height,
            Planes = 1,
            BitCount = 32,
            Compression = Native.BiRgb,
        },
    };

    private static PixelRect ToPixelRect(Native.Rect rect) => PixelRect.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>Switches the calling thread to per-monitor DPI awareness v2 and back on Dispose.</summary>
    private readonly struct DpiScope : IDisposable
    {
        private readonly nint _previous;

        private DpiScope(nint previous) => _previous = previous;

        public static DpiScope PerMonitorV2() =>
            new(Native.SetThreadDpiAwarenessContext(Native.DpiAwarenessContextPerMonitorAwareV2));

        public void Dispose()
        {
            if (_previous != 0)
            {
                Native.SetThreadDpiAwarenessContext(_previous);
            }
        }
    }
}

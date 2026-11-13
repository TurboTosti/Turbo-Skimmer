using System.Runtime.InteropServices;

namespace TurboSkimmer.Interop;

/// <summary>
/// Cursor, monitor, window and GDI functions for the screen capture (T4). All coordinates are physical pixels
/// when the calling thread is per-monitor DPI aware v2 (D3); <c>ScreenCapture</c> makes sure of that.
/// </summary>
internal static partial class Native
{
    /// <summary>MonitorFrom*: return the nearest monitor when the point or rect is on no monitor.</summary>
    internal const uint MonitorDefaultToNearest = 2;

    /// <summary>MonitorFrom*: return the primary monitor when the point or rect is on no monitor.</summary>
    internal const uint MonitorDefaultToPrimary = 1;

    /// <summary>MONITORINFO.dwFlags: this is the primary monitor.</summary>
    internal const uint MonitorInfoFPrimary = 1;

    /// <summary>GetDpiForMonitor: the DPI that Windows uses for scaling on that monitor.</summary>
    internal const int MdtEffectiveDpi = 0;

    /// <summary>DwmGetWindowAttribute: the visible window frame without the invisible resize borders.</summary>
    internal const int DwmwaExtendedFrameBounds = 9;

    /// <summary>BitBlt: copy the source pixels.</summary>
    internal const uint SrcCopy = 0x00CC0020;

    /// <summary>BitBlt: include layered windows (for example tooltips and other apps' overlays).</summary>
    internal const uint CaptureBlt = 0x40000000;

    /// <summary>CreateDIBSection: the colour table has RGB values.</summary>
    internal const uint DibRgbColors = 0;

    /// <summary>BITMAPINFOHEADER.biCompression: no compression.</summary>
    internal const uint BiRgb = 0;

    /// <summary>The DPI_AWARENESS_CONTEXT handle for per-monitor DPI awareness v2.</summary>
    internal static readonly nint DpiAwarenessContextPerMonitorAwareV2 = -4;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    internal static extern nint MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll")]
    internal static extern nint MonitorFromWindow(nint window, uint flags);

    [DllImport("user32.dll")]
    internal static extern nint MonitorFromRect(in Rect rect, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(nint monitor, ref MonitorInfoEx info);

    /// <summary>Returns an HRESULT: 0 on success.</summary>
    [DllImport("shcore.dll")]
    internal static extern int GetDpiForMonitor(nint monitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    internal static extern nint GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(nint window);

    [DllImport("user32.dll", EntryPoint = "GetClassNameW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetClassName(nint window, [Out] char[] className, int maxCount);

    /// <summary>Returns an HRESULT: 0 on success.</summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect value, int size);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(nint window, out Rect rect);

    [DllImport("user32.dll")]
    internal static extern nint SetThreadDpiAwarenessContext(nint context);

    [DllImport("user32.dll")]
    internal static extern nint GetDC(nint window);

    [DllImport("user32.dll")]
    internal static extern int ReleaseDC(nint window, nint dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    internal static extern nint CreateCompatibleDC(nint dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    internal static extern nint CreateDIBSection(nint dc, in BitmapInfo info, uint usage, out nint bits, nint section, uint offset);

    [DllImport("gdi32.dll")]
    internal static extern nint SelectObject(nint dc, nint gdiObject);

    [DllImport("gdi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool BitBlt(nint destination, int x, int y, int width, int height, nint source, int sourceX, int sourceY, uint operation);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GdiFlush();

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(nint gdiObject);

    [DllImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteDC(nint dc);

    /// <summary>POINT.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Point
    {
        public int X;
        public int Y;
    }

    /// <summary>RECT: right and bottom are exclusive, like <c>PixelRect</c>.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    /// <summary>MONITORINFOEXW.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct MonitorInfoEx
    {
        public int Size;
        public Rect Monitor;
        public Rect WorkArea;
        public uint Flags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
    }

    /// <summary>BITMAPINFOHEADER.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfoHeader
    {
        public int Size;
        public int Width;

        /// <summary>Negative for a top-down bitmap (the first row is the top row).</summary>
        public int Height;
        public ushort Planes;
        public ushort BitCount;
        public uint Compression;
        public uint SizeImage;
        public int XPelsPerMeter;
        public int YPelsPerMeter;
        public uint ClrUsed;
        public uint ClrImportant;
    }

    /// <summary>BITMAPINFO with its one-entry colour table, which a 32-bit BI_RGB bitmap does not use.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BitmapInfo
    {
        public BitmapInfoHeader Header;
        public uint Colors;
    }
}

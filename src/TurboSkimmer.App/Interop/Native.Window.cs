using System.Runtime.InteropServices;

namespace TurboSkimmer.Interop;

/// <summary>
/// Window functions for the layered overlay window (T6). Positions and sizes are physical pixels when the calling
/// thread is per-monitor DPI aware v2 (D3); <c>OverlayWindow</c> uses <see cref="DpiScope"/> for that.
/// </summary>
internal static partial class Native
{
    /// <summary>WS_POPUP: a window without a frame or a caption.</summary>
    internal const uint WsPopup = 0x80000000;

    /// <summary>WS_EX_LAYERED: the window gets its pixels and per-pixel alpha from UpdateLayeredWindow.</summary>
    internal const uint WsExLayered = 0x00080000;

    /// <summary>WS_EX_TRANSPARENT: with WS_EX_LAYERED, mouse input goes through to the window below.</summary>
    internal const uint WsExTransparent = 0x00000020;

    /// <summary>WS_EX_TOPMOST: above all windows that are not topmost.</summary>
    internal const uint WsExTopmost = 0x00000008;

    /// <summary>WS_EX_TOOLWINDOW: no taskbar button and no Alt+Tab entry.</summary>
    internal const uint WsExToolWindow = 0x00000080;

    /// <summary>WS_EX_NOACTIVATE: a click or ShowWindow never makes the window the active window.</summary>
    internal const uint WsExNoActivate = 0x08000000;

    /// <summary>GetWindowLongPtr: the window style.</summary>
    internal const int GwlStyle = -16;

    /// <summary>GetWindowLongPtr: the extended window style.</summary>
    internal const int GwlExStyle = -20;

    /// <summary>ShowWindow: hide the window.</summary>
    internal const int SwHide = 0;

    /// <summary>SetWindowPos: keep the size.</summary>
    internal const uint SwpNoSize = 0x0001;

    /// <summary>SetWindowPos: keep the position.</summary>
    internal const uint SwpNoMove = 0x0002;

    /// <summary>SetWindowPos: do not activate the window.</summary>
    internal const uint SwpNoActivate = 0x0010;

    /// <summary>SetWindowPos: show the window.</summary>
    internal const uint SwpShowWindow = 0x0040;

    /// <summary>SetWindowPos: do not change the Z order of the owner window.</summary>
    internal const uint SwpNoOwnerZOrder = 0x0200;

    /// <summary>UpdateLayeredWindow: use the BLENDFUNCTION, so per-pixel alpha applies.</summary>
    internal const uint UlwAlpha = 0x00000002;

    /// <summary>BLENDFUNCTION.BlendOp: the source goes over the destination.</summary>
    internal const byte AcSrcOver = 0x00;

    /// <summary>BLENDFUNCTION.AlphaFormat: the source has premultiplied per-pixel alpha.</summary>
    internal const byte AcSrcAlpha = 0x01;

    /// <summary>SetWindowDisplayAffinity: no restriction.</summary>
    internal const uint WdaNone = 0x00;

    /// <summary>SetWindowDisplayAffinity: screen captures do not show the window (Windows 10 2004 and later).</summary>
    internal const uint WdaExcludeFromCapture = 0x11;

    /// <summary>WM_MOUSEACTIVATE.</summary>
    internal const uint WmMouseActivate = 0x0021;

    /// <summary>WM_NCHITTEST.</summary>
    internal const uint WmNcHitTest = 0x0084;

    /// <summary>WM_DPICHANGED.</summary>
    internal const uint WmDpiChanged = 0x02E0;

    /// <summary>WM_MOUSEACTIVATE result: do not activate the window, and pass the click on.</summary>
    internal const nint MaNoActivate = 3;

    /// <summary>WM_NCHITTEST result: the window below gets the mouse input.</summary>
    internal const nint HtTransparent = -1;

    /// <summary>RegisterClassEx error: the class exists already in this process.</summary>
    internal const int ErrorClassAlreadyExists = 1410;

    /// <summary>SetWindowPos: the window goes above all windows that are not topmost.</summary>
    internal static readonly nint HwndTopmost = -1;

    /// <summary>A window procedure. Keep each delegate that native code calls in a field (see AGENTS.md).</summary>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate nint WindowProc(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", EntryPoint = "RegisterClassExW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern ushort RegisterClassEx(in WindowClassEx windowClass);

    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint CreateWindowEx(
        uint exStyle, string className, string? windowName, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")]
    internal static extern nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UpdateLayeredWindow(
        nint window, nint destinationDc, in Point destination, in Size size, nint sourceDc, in Point source,
        uint colorKey, in BlendFunction blend, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowDisplayAffinity(nint window, uint affinity);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowDisplayAffinity(nint window, out uint affinity);

    /// <summary>DwmFlush (T10): waits until the desktop window manager composed the next frame, so a screen
    /// capture after it sees the latest window changes.</summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmFlush();

    /// <summary>The 64-bit export. Turbo Skimmer runs as a 64-bit process (D9: win-x64).</summary>
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    internal static extern nint GetWindowLongPtr(nint window, int index);

    [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW", CharSet = CharSet.Unicode)]
    internal static extern nint GetModuleHandle(string? moduleName);

    /// <summary>WNDCLASSEXW.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct WindowClassEx
    {
        public int Size;
        public uint Style;
        public nint WindowProcedure;
        public int ClassExtraBytes;
        public int WindowExtraBytes;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public nint MenuName;

        [MarshalAs(UnmanagedType.LPWStr)]
        public string ClassName;
        public nint SmallIcon;
    }

    /// <summary>SIZE.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct Size
    {
        public int Width;
        public int Height;
    }

    /// <summary>BLENDFUNCTION.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct BlendFunction
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }
}

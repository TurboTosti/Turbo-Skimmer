using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Geometry;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Overlay;

/// <summary>
/// The overlay on the screen (R4, D3, D4): a layered Win32 popup that shows a premultiplied bitmap 1:1 at a
/// physical pixel position. It is topmost, click-through, never active, has no taskbar button, and asks Windows
/// to leave it out of screen captures.
/// </summary>
/// <remarks>
/// <para>Thread rules: create, show, update, hide and dispose the window on one thread, and that thread must run
/// a message loop while the window is visible (in the app: the WPF dispatcher thread). Each method throws
/// <see cref="InvalidOperationException"/> on another thread. The bitmaps must be frozen or belong to this
/// thread.</para>
/// <para>The window is created hidden. It is visible only after <see cref="Show"/>. It never takes the focus:
/// WS_EX_NOACTIVATE, SWP_NOACTIVATE, and WM_MOUSEACTIVATE answers MA_NOACTIVATE.</para>
/// <para>All positions are physical pixels. Each Win32 call runs in a per-monitor DPI aware v2 scope, so Windows
/// does not scale the window, also on a monitor with another DPI.</para>
/// </remarks>
internal sealed class OverlayWindow : IOverlaySurface, IDisposable
{
    /// <summary>The Win32 window class name.</summary>
    public const string WindowClassName = "TurboSkimmer.Overlay";

    /// <summary>The extended styles: layered, click-through, topmost, no taskbar button, never active.</summary>
    public const uint ExtendedStyle =
        Native.WsExLayered | Native.WsExTransparent | Native.WsExTopmost | Native.WsExToolWindow | Native.WsExNoActivate;

    private const int BytesPerPixel = 4;

    /// <summary>Native code calls this delegate for every window message. It is in a static field, so the
    /// garbage collector never collects it while a window of the class exists.</summary>
    private static readonly Native.WindowProc Procedure = WindowProcedure;

    private static readonly Lock ClassLock = new();
    private static bool s_classRegistered;

    private readonly int _threadId;
    private nint _handle;
    private nint _memoryDc;
    private nint _dib;
    private nint _dibBits;
    private nint _previousBitmap;
    private int _dibWidth;
    private int _dibHeight;

    /// <summary>Creates the hidden overlay window on the calling thread.</summary>
    /// <param name="log">Gets a plain-English line when Windows refuses something that is not fatal (for
    /// example the capture exclusion). Null: <see cref="Trace.TraceWarning(string)"/>.</param>
    /// <exception cref="Win32Exception">Windows could not create the window.</exception>
    public OverlayWindow(Action<string>? log = null)
    {
        _threadId = Environment.CurrentManagedThreadId;
        nint instance = Native.GetModuleHandle(null);
        EnsureClassRegistered(instance);
        using (DpiScope.PerMonitorV2())
        {
            _handle = Native.CreateWindowEx(ExtendedStyle, WindowClassName, "Turbo Skimmer overlay", Native.WsPopup,
                0, 0, 0, 0, 0, 0, instance, 0);
        }

        if (_handle == 0)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Turbo Skimmer could not create the overlay window.");
        }

        IsExcludedFromCapture = Native.SetWindowDisplayAffinity(_handle, Native.WdaExcludeFromCapture);
        if (!IsExcludedFromCapture)
        {
            int error = Marshal.GetLastWin32Error();
            Action<string> warn = log ?? (line => Trace.TraceWarning(line));
            warn($"Windows did not exclude the overlay from screen captures (SetWindowDisplayAffinity error {error}). " +
                "Screen captures can show the overlay.");
        }
    }

    /// <summary>The window handle, or 0 after <see cref="Dispose"/>.</summary>
    public nint Handle => _handle;

    /// <summary>True when Windows accepted WDA_EXCLUDEFROMCAPTURE: screen captures (also the app's own, T10) do
    /// not show the overlay. False on Windows before 10 version 2004 or when Windows refused it.</summary>
    public bool IsExcludedFromCapture { get; }

    /// <summary>True while the window is on the screen.</summary>
    public bool IsVisible => _handle != 0 && Native.IsWindowVisible(_handle);

    /// <summary>The screen rectangle in physical pixels of the last <see cref="Show"/>, or
    /// <see cref="PixelRect.Empty"/> before the first one.</summary>
    public PixelRect Bounds { get; private set; } = PixelRect.Empty;

    /// <summary>Shows <paramref name="bitmap"/> 1:1 at <paramref name="screenRect"/>, above all windows that are
    /// not topmost. The window does not become active and does not take the focus.</summary>
    /// <param name="screenRect">The screen rectangle in physical pixels. Monitors can have negative coordinates.</param>
    /// <param name="bitmap">The overlay: <see cref="PixelFormats.Pbgra32"/> (other formats are converted), with
    /// the size of <paramref name="screenRect"/>.</param>
    /// <exception cref="ArgumentException">The rectangle is empty or the bitmap has another size.</exception>
    /// <exception cref="Win32Exception">Windows refused the new pixels or the position.</exception>
    public void Show(PixelRect screenRect, BitmapSource bitmap)
    {
        Place(screenRect, bitmap);
        using (DpiScope.PerMonitorV2())
        {
            // Topmost again: another topmost window can have come up since the window was created.
            if (!Native.SetWindowPos(_handle, Native.HwndTopmost, 0, 0, 0, 0,
                    Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate | Native.SwpShowWindow | Native.SwpNoOwnerZOrder))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Turbo Skimmer could not show the overlay window.");
            }
        }
    }

    /// <summary>Replaces the pixels at the same position and size (live mode, T10). A hidden window stays hidden.</summary>
    /// <param name="bitmap">The new overlay, with the size of <see cref="Bounds"/>.</param>
    /// <exception cref="InvalidOperationException"><see cref="Show"/> was not called yet.</exception>
    public void Update(BitmapSource bitmap)
    {
        CheckUsable();
        if (Bounds.IsEmpty)
        {
            throw new InvalidOperationException("Call Show before Update: the overlay window has no position yet.");
        }

        Place(Bounds, bitmap);
    }

    /// <summary>Hides the window. <see cref="Show"/> shows it again.</summary>
    public void Hide()
    {
        CheckUsable();
        Native.ShowWindow(_handle, Native.SwHide);
    }

    /// <summary>True after <see cref="Conceal"/>, until the next <see cref="Show"/>, <see cref="Update"/> or
    /// <see cref="Reveal"/>.</summary>
    public bool IsConcealed { get; private set; }

    /// <summary>Makes the overlay fully transparent at once (live mode, T10). Its place, size and topmost position
    /// do not change. <see cref="Show"/> or <see cref="Reveal"/> makes it visible again. Before the first
    /// <see cref="Show"/>, it does nothing.</summary>
    /// <remarks>Without capture exclusion, it also waits for the next screen composition (DwmFlush), so a
    /// screen capture right after this call does not see the overlay.</remarks>
    /// <exception cref="Win32Exception">Windows refused the change.</exception>
    public void Conceal()
    {
        CheckUsable();
        if (_dib == 0 || Bounds.IsEmpty)
        {
            return;
        }

        Blend(Bounds, 0);
        IsConcealed = true;
        if (!IsExcludedFromCapture)
        {
            Native.DwmFlush();
        }
    }

    /// <summary>Shows the pixels of the last <see cref="Show"/> again after <see cref="Conceal"/>.</summary>
    /// <exception cref="Win32Exception">Windows refused the change.</exception>
    public void Reveal()
    {
        CheckUsable();
        if (_dib == 0 || Bounds.IsEmpty)
        {
            return;
        }

        Blend(Bounds, 255);
        IsConcealed = false;
    }

    /// <summary>Destroys the window and frees its bitmap. Call it on the thread that created the window.</summary>
    /// <exception cref="InvalidOperationException">The current thread did not create the window.</exception>
    public void Dispose()
    {
        if (_handle == 0)
        {
            return;
        }

        CheckThread();
        Native.DestroyWindow(_handle);
        _handle = 0;
        ReleaseDib();
        if (_memoryDc != 0)
        {
            Native.DeleteDC(_memoryDc);
            _memoryDc = 0;
        }
    }

    /// <summary>Copies the pixels and sets the position and size with UpdateLayeredWindow, without a change of
    /// visibility. <see cref="Show"/> uses it; tests use it to check the placement without showing a window.</summary>
    internal void Place(PixelRect screenRect, BitmapSource bitmap)
    {
        CheckUsable();
        ArgumentNullException.ThrowIfNull(bitmap);
        if (screenRect.IsEmpty)
        {
            throw new ArgumentException("The overlay rectangle is empty.", nameof(screenRect));
        }

        if (bitmap.PixelWidth != screenRect.Width || bitmap.PixelHeight != screenRect.Height)
        {
            throw new ArgumentException(
                $"The bitmap is {bitmap.PixelWidth}x{bitmap.PixelHeight} px, but the overlay rectangle is " +
                $"{screenRect.Width}x{screenRect.Height} px. They must have the same size.", nameof(bitmap));
        }

        CopyToDib(bitmap);
        Blend(screenRect, 255);
        Bounds = screenRect;
        IsConcealed = false;
    }

    /// <summary>Gives the window the pixels of the DIB section at <paramref name="screenRect"/>, with
    /// <paramref name="constantAlpha"/> on top of the per-pixel alpha (0: nothing shows, 255: the pixels as they
    /// are).</summary>
    private void Blend(PixelRect screenRect, byte constantAlpha)
    {
        var destination = new Native.Point { X = screenRect.X, Y = screenRect.Y };
        var size = new Native.Size { Width = screenRect.Width, Height = screenRect.Height };
        var blend = new Native.BlendFunction
        {
            BlendOp = Native.AcSrcOver,
            SourceConstantAlpha = constantAlpha,
            AlphaFormat = Native.AcSrcAlpha,
        };
        using (DpiScope.PerMonitorV2())
        {
            if (!Native.UpdateLayeredWindow(_handle, 0, destination, size, _memoryDc, default, 0, blend, Native.UlwAlpha))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Turbo Skimmer could not update the overlay window.");
            }
        }
    }

    /// <summary>Handles the messages that keep the window inactive and click-through; Windows handles the rest.</summary>
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam) => message switch
    {
        Native.WmMouseActivate => Native.MaNoActivate,
        Native.WmNcHitTest => Native.HtTransparent,
        // Keep the physical size when the window moves to a monitor with another DPI: the caller places it.
        Native.WmDpiChanged => 0,
        _ => Native.DefWindowProc(window, message, wParam, lParam),
    };

    private static void EnsureClassRegistered(nint instance)
    {
        lock (ClassLock)
        {
            if (s_classRegistered)
            {
                return;
            }

            var windowClass = new Native.WindowClassEx
            {
                Size = Marshal.SizeOf<Native.WindowClassEx>(),
                WindowProcedure = Marshal.GetFunctionPointerForDelegate(Procedure),
                Instance = instance,
                ClassName = WindowClassName,
            };
            if (Native.RegisterClassEx(windowClass) == 0)
            {
                int error = Marshal.GetLastWin32Error();
                if (error != Native.ErrorClassAlreadyExists)
                {
                    throw new Win32Exception(error, "Turbo Skimmer could not register the overlay window class.");
                }
            }

            s_classRegistered = true;
        }
    }

    /// <summary>Copies the premultiplied pixels into the DIB section. The DIB is used again while the size stays
    /// the same (live mode redraws about every 500 ms).</summary>
    private void CopyToDib(BitmapSource bitmap)
    {
        BitmapSource source = bitmap.Format == PixelFormats.Pbgra32
            ? bitmap
            : new FormatConvertedBitmap(bitmap, PixelFormats.Pbgra32, null, 0);
        EnsureDib(source.PixelWidth, source.PixelHeight);
        int stride = source.PixelWidth * BytesPerPixel;
        source.CopyPixels(Int32Rect.Empty, _dibBits, stride * source.PixelHeight, stride);
    }

    private void EnsureDib(int width, int height)
    {
        if (_dib != 0 && _dibWidth == width && _dibHeight == height)
        {
            return;
        }

        ReleaseDib();
        if (_memoryDc == 0)
        {
            _memoryDc = Native.CreateCompatibleDC(0);
            if (_memoryDc == 0)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Turbo Skimmer could not create a drawing context for the overlay.");
            }
        }

        var info = new Native.BitmapInfo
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
        _dib = Native.CreateDIBSection(_memoryDc, info, Native.DibRgbColors, out _dibBits, 0, 0);
        if (_dib == 0 || _dibBits == 0)
        {
            int error = Marshal.GetLastWin32Error();
            _dib = 0;
            throw new Win32Exception(error, $"Turbo Skimmer could not create a {width}x{height} px bitmap for the overlay.");
        }

        _previousBitmap = Native.SelectObject(_memoryDc, _dib);
        _dibWidth = width;
        _dibHeight = height;
    }

    private void ReleaseDib()
    {
        if (_dib == 0)
        {
            return;
        }

        Native.SelectObject(_memoryDc, _previousBitmap);
        Native.DeleteObject(_dib);
        _dib = 0;
        _dibBits = 0;
        _dibWidth = 0;
        _dibHeight = 0;
    }

    private void CheckUsable()
    {
        ObjectDisposedException.ThrowIf(_handle == 0, this);
        CheckThread();
    }

    private void CheckThread()
    {
        if (Environment.CurrentManagedThreadId != _threadId)
        {
            throw new InvalidOperationException("Use the overlay window only on the thread that created it.");
        }
    }
}

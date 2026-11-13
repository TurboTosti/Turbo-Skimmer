using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TurboSkimmer.Geometry;
using TurboSkimmer.Interop;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// The overlay window. Safety (AGENTS.md): no test shows the window. The tests create it hidden, read its styles,
/// and place it with UpdateLayeredWindow far outside every monitor; a hidden window stays hidden.
/// </summary>
public sealed class OverlayWindowTests
{
    /// <summary>Far left of and above every monitor, also with monitors at negative coordinates.</summary>
    private static readonly PixelRect Offscreen = new(-30000, -20000, 300, 200);

    [Fact]
    public void Constructor_CreatesAHiddenLayeredTopmostClickThroughNoActivateToolPopup()
    {
        (long style, long extendedStyle, bool visible) = WithWindow(window => (
            (long)Native.GetWindowLongPtr(window.Handle, Native.GwlStyle),
            (long)Native.GetWindowLongPtr(window.Handle, Native.GwlExStyle),
            window.IsVisible));

        Assert.Equal((long)Native.WsPopup, style & Native.WsPopup);
        foreach (uint bit in new[] { Native.WsExLayered, Native.WsExTransparent, Native.WsExTopmost, Native.WsExToolWindow, Native.WsExNoActivate })
        {
            Assert.True((extendedStyle & bit) == bit, $"Extended style 0x{extendedStyle:X} misses 0x{bit:X}.");
        }

        Assert.False(visible);
    }

    [Fact]
    public void Constructor_AsksWindowsToExcludeTheWindowFromScreenCaptures()
    {
        (bool excluded, bool read, uint affinity) = WithWindow(window =>
        {
            bool ok = Native.GetWindowDisplayAffinity(window.Handle, out uint value);
            return (window.IsExcludedFromCapture, ok, value);
        });

        // Windows 11 supports WDA_EXCLUDEFROMCAPTURE for layered windows.
        Assert.True(excluded);
        Assert.True(read);
        Assert.Equal(Native.WdaExcludeFromCapture, affinity);
    }

    [Fact]
    public void Place_Bitmap_PutsTheWindowAtTheExactPhysicalRectangleAndKeepsItHidden()
    {
        (Native.Rect rect, bool visible, PixelRect bounds) = WithWindow(window =>
        {
            window.Place(Offscreen, Bitmap(Offscreen.Width, Offscreen.Height));
            using (DpiScope.PerMonitorV2())
            {
                Assert.True(Native.GetWindowRect(window.Handle, out Native.Rect placed));
                return (placed, window.IsVisible, window.Bounds);
            }
        });

        Assert.Equal(Offscreen, PixelRect.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom));
        Assert.Equal(Offscreen, bounds);
        Assert.False(visible);
    }

    [Fact]
    public void Place_NonPremultipliedBitmap_IsConvertedAndPlaced()
    {
        PixelRect bounds = WithWindow(window =>
        {
            window.Place(Offscreen, Bitmap(Offscreen.Width, Offscreen.Height, PixelFormats.Bgra32));
            return window.Bounds;
        });

        Assert.Equal(Offscreen, bounds);
    }

    [Theory]
    [InlineData(299, 200)]
    [InlineData(300, 201)]
    public void Place_BitmapOfAnotherSize_ThrowsArgument(int width, int height)
    {
        WithWindow(window =>
        {
            Assert.Throws<ArgumentException>(() => window.Place(Offscreen, Bitmap(width, height)));
            return true;
        });
    }

    [Fact]
    public void Place_EmptyRectangle_ThrowsArgument()
    {
        WithWindow(window =>
        {
            Assert.Throws<ArgumentException>(() => window.Place(PixelRect.Empty, Bitmap(1, 1)));
            return true;
        });
    }

    [Fact]
    public void Update_BeforeShow_ThrowsInvalidOperation()
    {
        WithWindow(window =>
        {
            Assert.Throws<InvalidOperationException>(() => window.Update(Bitmap(10, 10)));
            return true;
        });
    }

    [Fact]
    public void ConcealReveal_BeforeTheFirstPlace_DoNothing()
    {
        bool concealed = WithWindow(window =>
        {
            window.Conceal();
            window.Reveal();
            window.Conceal();
            return window.IsConcealed;
        });

        Assert.False(concealed);
    }

    [Fact]
    public void ConcealReveal_PlacedHiddenWindow_KeepThePlaceAndTheVisibility()
    {
        // The window stays hidden and offscreen: Conceal and Reveal only change its constant alpha.
        (bool afterConceal, bool afterReveal, bool afterPlace, bool visible, PixelRect bounds) = WithWindow(window =>
        {
            window.Place(Offscreen, Bitmap(Offscreen.Width, Offscreen.Height));
            window.Conceal();
            bool concealed = window.IsConcealed;
            window.Reveal();
            bool revealed = window.IsConcealed;
            window.Conceal();
            window.Place(Offscreen, Bitmap(Offscreen.Width, Offscreen.Height));
            return (concealed, revealed, window.IsConcealed, window.IsVisible, window.Bounds);
        });

        Assert.True(afterConceal);
        Assert.False(afterReveal);
        Assert.False(afterPlace);
        Assert.False(visible);
        Assert.Equal(Offscreen, bounds);
    }

    [Fact]
    public void Methods_OnAnotherThread_ThrowInvalidOperation()
    {
        WithWindow(window =>
        {
            BitmapSource bitmap = Bitmap(Offscreen.Width, Offscreen.Height);
            Exception? place = Task.Run(() => Record.Exception(() => window.Place(Offscreen, bitmap))).GetAwaiter().GetResult();
            Exception? hide = Task.Run(() => Record.Exception(window.Hide)).GetAwaiter().GetResult();
            Exception? dispose = Task.Run(() => Record.Exception(window.Dispose)).GetAwaiter().GetResult();

            Assert.IsType<InvalidOperationException>(place);
            Assert.IsType<InvalidOperationException>(hide);
            Assert.IsType<InvalidOperationException>(dispose);
            Assert.True(Native.IsWindow(window.Handle));
            return true;
        });
    }

    [Theory]
    [InlineData(Native.WmNcHitTest, -1L)] // HTTRANSPARENT: the window below gets the mouse
    [InlineData(Native.WmMouseActivate, 3L)] // MA_NOACTIVATE: a click never activates the overlay
    public void WindowProcedure_Message_KeepsTheWindowClickThroughAndInactive(uint message, long expected)
    {
        long result = WithWindow(window => (long)SendMessage(window.Handle, message, 0, 0));

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Dispose_DestroysTheWindowAndCanBeCalledAgain()
    {
        (nint handle, bool alive, nint afterHandle) = StaRunner.Run(() =>
        {
            var window = new OverlayWindow();
            nint created = window.Handle;
            window.Dispose();
            window.Dispose();
            Assert.Throws<ObjectDisposedException>(() => window.Place(Offscreen, Bitmap(Offscreen.Width, Offscreen.Height)));
            return (created, Native.IsWindow(created), window.Handle);
        });

        Assert.NotEqual(0, handle);
        Assert.False(alive);
        Assert.Equal(0, afterHandle);
    }

    /// <summary>Creates a hidden overlay window on a new STA thread, runs <paramref name="test"/> and destroys
    /// the window.</summary>
    private static T WithWindow<T>(Func<OverlayWindow, T> test) => StaRunner.Run(() =>
    {
        using var window = new OverlayWindow(_ => { });
        return test(window);
    });

    /// <summary>A frozen bitmap with a half-transparent red pixel pattern, in memory.</summary>
    private static BitmapSource Bitmap(int width, int height, PixelFormat? format = null)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i + 2] = 128;
            pixels[i + 3] = 128;
        }

        BitmapSource bitmap = BitmapSource.Create(width, height, 96, 96, format ?? PixelFormats.Pbgra32, null, pixels, width * 4);
        bitmap.Freeze();
        return bitmap;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, uint message, nint wParam, nint lParam);
}

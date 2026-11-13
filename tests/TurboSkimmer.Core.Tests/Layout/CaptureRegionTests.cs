using TurboSkimmer.Geometry;
using TurboSkimmer.Layout;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Core.Tests.Layout;

public sealed class CaptureRegionTests
{
    private static readonly PixelRect Primary = new(0, 0, 2560, 1440);

    /// <summary>A monitor left of and above the primary monitor: negative coordinates.</summary>
    private static readonly PixelRect LeftUpper = new(-1920, -300, 1920, 1080);

    public static TheoryData<PixelRect, PixelRect?> AnyWindow => new()
    {
        { Primary, null },
        { Primary, new PixelRect(100, 100, 800, 600) },
        { Primary, new PixelRect(10, 10, 5, 5) },
        { LeftUpper, new PixelRect(-1000, -200, 800, 600) },
        { LeftUpper, null },
    };

    [Theory]
    [MemberData(nameof(AnyWindow))]
    public void Choose_MonitorUnderMouse_GivesTheMonitor(PixelRect monitor, PixelRect? window)
    {
        Assert.Equal(monitor, CaptureRegion.Choose(CaptureScope.MonitorUnderMouse, monitor, window));
    }

    public static TheoryData<PixelRect, PixelRect?, PixelRect> ActiveWindowCases => new()
    {
        // No foreground window: the monitor.
        { Primary, null, Primary },
        { LeftUpper, null, LeftUpper },

        // A window inside the monitor: the window.
        { Primary, new PixelRect(100, 100, 800, 600), new PixelRect(100, 100, 800, 600) },

        // Exactly 64 x 64 is enough; 63 in one direction is too small.
        { Primary, new PixelRect(500, 500, 64, 64), new PixelRect(500, 500, 64, 64) },
        { Primary, new PixelRect(500, 500, 63, 400), Primary },
        { Primary, new PixelRect(500, 500, 400, 63), Primary },
        { Primary, new PixelRect(500, 500, 0, 0), Primary },

        // A window across two monitors: only the part on this monitor.
        { Primary, new PixelRect(2000, 300, 1200, 700), PixelRect.FromLTRB(2000, 300, 2560, 1000) },
        { Primary, new PixelRect(-600, 200, 1000, 500), PixelRect.FromLTRB(0, 200, 400, 700) },

        // Most of the window on the other monitor: the part here is too small, so the whole monitor.
        { Primary, new PixelRect(2510, 300, 1200, 700), Primary },
        { Primary, new PixelRect(200, -950, 800, 1000), Primary },

        // A window fully on another monitor, or minimised (Windows moves it to -32000).
        { Primary, new PixelRect(3000, 100, 800, 600), Primary },
        { Primary, new PixelRect(-32000, -32000, 160, 28), Primary },

        // A maximised window is a few px larger than the monitor: the monitor.
        { Primary, new PixelRect(-8, -8, 2576, 1456), Primary },

        // Negative monitor coordinates.
        { LeftUpper, new PixelRect(-1000, -200, 800, 600), new PixelRect(-1000, -200, 800, 600) },
        { LeftUpper, new PixelRect(-500, 100, 1500, 400), PixelRect.FromLTRB(-500, 100, 0, 500) },
        { LeftUpper, new PixelRect(-2200, -400, 600, 500), PixelRect.FromLTRB(-1920, -300, -1600, 100) },
        { LeftUpper, new PixelRect(-30, 100, 800, 600), LeftUpper },
        { LeftUpper, new PixelRect(100, 100, 800, 600), LeftUpper },
    };

    [Theory]
    [MemberData(nameof(ActiveWindowCases))]
    public void Choose_ActiveWindow_GivesTheWindowPartOnTheMonitorOrTheMonitor(PixelRect monitor, PixelRect? window, PixelRect expected)
    {
        Assert.Equal(expected, CaptureRegion.Choose(CaptureScope.ActiveWindow, monitor, window));
    }

    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(0, 0, 2560, 0)]
    [InlineData(-1920, 0, -5, 1080)]
    public void Choose_EmptyMonitor_Throws(int x, int y, int width, int height)
    {
        Assert.Throws<ArgumentException>("monitor", () =>
            CaptureRegion.Choose(CaptureScope.MonitorUnderMouse, new PixelRect(x, y, width, height), null));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(99)]
    public void Choose_UnknownScope_Throws(int scope)
    {
        Assert.Throws<ArgumentOutOfRangeException>("scope", () =>
            CaptureRegion.Choose((CaptureScope)scope, Primary, new PixelRect(100, 100, 800, 600)));
    }
}

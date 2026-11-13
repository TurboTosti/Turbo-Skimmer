using TurboSkimmer.Geometry;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Layout;

/// <summary>Chooses the screen rectangle that the hotkey captures (R2). All rectangles are physical screen
/// pixels (D3); monitors left of or above the primary monitor have negative coordinates.</summary>
public static class CaptureRegion
{
    /// <summary>A window part smaller than this in width or height is not worth an overlay: the whole monitor
    /// is captured instead.</summary>
    public const int MinWindowSize = 64;

    /// <summary>Chooses the capture rectangle.</summary>
    /// <param name="scope">The scope setting.</param>
    /// <param name="monitor">The monitor rectangle. For <see cref="CaptureScope.MonitorUnderMouse"/> it is the
    /// monitor under the mouse; for <see cref="CaptureScope.ActiveWindow"/> it is the monitor that holds most of
    /// the window (MonitorFromWindow).</param>
    /// <param name="foregroundWindow">The bounds of the foreground window (DWM frame bounds, without the
    /// shadow), or null when there is no foreground window.</param>
    /// <returns><see cref="CaptureScope.MonitorUnderMouse"/>: the monitor.
    /// <see cref="CaptureScope.ActiveWindow"/>: the part of the window on the monitor, if it is at least
    /// <see cref="MinWindowSize"/> × <see cref="MinWindowSize"/>; otherwise the monitor.</returns>
    /// <exception cref="ArgumentException">The monitor rectangle is empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scope is not a defined value.</exception>
    public static PixelRect Choose(CaptureScope scope, PixelRect monitor, PixelRect? foregroundWindow)
    {
        if (monitor.IsEmpty)
        {
            throw new ArgumentException($"The monitor rectangle {monitor} is empty.", nameof(monitor));
        }

        return scope switch
        {
            CaptureScope.MonitorUnderMouse => monitor,
            CaptureScope.ActiveWindow => WindowOnMonitor(monitor, foregroundWindow),
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "The capture scope is not known."),
        };
    }

    private static PixelRect WindowOnMonitor(PixelRect monitor, PixelRect? window)
    {
        if (window is not { } bounds)
        {
            return monitor;
        }

        PixelRect visible = bounds.Intersect(monitor);
        return visible.Width >= MinWindowSize && visible.Height >= MinWindowSize ? visible : monitor;
    }
}

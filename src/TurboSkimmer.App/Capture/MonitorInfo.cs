using System.Globalization;
using TurboSkimmer.Geometry;

namespace TurboSkimmer.Capture;

/// <summary>One monitor, in physical pixels of the virtual screen (D3).</summary>
/// <param name="Handle">The HMONITOR handle.</param>
/// <param name="Bounds">The whole monitor. Monitors left of or above the primary monitor have negative coordinates.</param>
/// <param name="WorkArea">The monitor without the taskbar and docked app bars.</param>
/// <param name="Dpi">The effective DPI: 96 at 100% scale, 144 at 150%.</param>
/// <param name="IsPrimary">True for the primary monitor; its top-left corner is (0, 0).</param>
/// <param name="DeviceName">The device name, for example <c>\\.\DISPLAY1</c>.</param>
internal sealed record MonitorInfo(nint Handle, PixelRect Bounds, PixelRect WorkArea, int Dpi, bool IsPrimary, string DeviceName)
{
    /// <summary>The scale factor: 1.0 at 100%, 1.5 at 150%.</summary>
    public double Scale => Dpi / 96.0;

    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"MonitorInfo {{ {DeviceName}, Bounds = {Bounds}, WorkArea = {WorkArea}, Dpi = {Dpi}, Primary = {IsPrimary} }}");
}

/// <summary>The window the user works in.</summary>
/// <param name="Handle">The HWND.</param>
/// <param name="Bounds">The visible window frame in physical pixels (DWM extended frame bounds), without the
/// invisible resize borders.</param>
internal sealed record ForegroundWindowInfo(nint Handle, PixelRect Bounds);

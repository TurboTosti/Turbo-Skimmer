namespace TurboSkimmer.Settings;

/// <summary>What the hotkey captures (R2).</summary>
public enum CaptureScope
{
    /// <summary>The whole monitor under the mouse pointer.</summary>
    MonitorUnderMouse,

    /// <summary>Only the active (foreground) window.</summary>
    ActiveWindow,
}

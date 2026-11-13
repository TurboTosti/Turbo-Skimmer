namespace TurboSkimmer.Interop;

/// <summary>
/// Switches the calling thread to per-monitor DPI awareness v2 and back on Dispose (D3). In this scope, Win32
/// gives and takes physical pixels, also in a process that is not DPI aware (for example a test host).
/// </summary>
/// <remarks>A window keeps the DPI awareness of the thread that created it. So create a window and place it
/// in this scope.</remarks>
internal readonly struct DpiScope : IDisposable
{
    private readonly nint _previous;

    private DpiScope(nint previous) => _previous = previous;

    /// <summary>Switches the calling thread to per-monitor DPI awareness v2.</summary>
    public static DpiScope PerMonitorV2() =>
        new(Native.SetThreadDpiAwarenessContext(Native.DpiAwarenessContextPerMonitorAwareV2));

    /// <summary>Restores the earlier DPI awareness of the thread.</summary>
    public void Dispose()
    {
        if (_previous != 0)
        {
            Native.SetThreadDpiAwarenessContext(_previous);
        }
    }
}

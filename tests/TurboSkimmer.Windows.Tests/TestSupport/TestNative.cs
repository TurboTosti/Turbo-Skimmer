using System.Runtime.InteropServices;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>Win32 functions that only the tests need.</summary>
internal static class TestNative
{
    /// <summary>Calls the window procedure of <paramref name="window"/> directly when the window belongs to the
    /// calling thread. Tests use it to send WM_HOTKEY without a key press.</summary>
    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    public static extern nint SendMessage(nint window, int message, nint wParam, nint lParam);
}

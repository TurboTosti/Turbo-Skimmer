using System.Runtime.InteropServices;

namespace TurboSkimmer.Interop;

/// <summary>Console functions. A WinExe has no console of its own.</summary>
internal static partial class Native
{
    /// <summary>Attach to the console of the parent process (cmd.exe or PowerShell).</summary>
    internal const int AttachParentProcess = -1;

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AttachConsole(int processId);
}

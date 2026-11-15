using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace TurboSkimmer.Interop;

internal static partial class Native
{
    [DllImport("ktmw32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern SafeFileHandle CreateTransaction(nint attributes, nint unitOfWork,
        uint options, uint isolationLevel, uint isolationFlags, uint timeout, string description);

    [DllImport("ktmw32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CommitTransaction(SafeFileHandle transaction);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    internal static extern int RegCreateKeyTransacted(SafeRegistryHandle key, string subKey, uint reserved,
        string? keyClass, uint options, int access, nint attributes, out SafeRegistryHandle result,
        out uint disposition, SafeFileHandle transaction, nint extendedParameter);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    internal static extern int RegOpenKeyTransacted(SafeRegistryHandle key, string subKey, uint options,
        int access, out SafeRegistryHandle result, SafeFileHandle transaction, nint extendedParameter);
}

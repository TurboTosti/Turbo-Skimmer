using System.Runtime.InteropServices;

namespace TurboSkimmer.Interop;

/// <summary>
/// Hotkey, low-level hook and WinEvent functions (T7). <c>GetModuleHandle</c> is in <c>Native.Window.cs</c> (T6).
/// </summary>
/// <remarks>Keep every delegate that native code calls (<see cref="LowLevelHookProc"/>,
/// <see cref="WinEventProc"/>) in a field. If the garbage collector collects it, the app crashes.</remarks>
internal static partial class Native
{
    /// <summary>WM_HOTKEY: a registered hotkey was pressed. wParam is the hotkey ID.</summary>
    internal const int WmHotkey = 0x0312;

    /// <summary>RegisterHotKey: no new WM_HOTKEY while the user keeps the keys down (auto-repeat).</summary>
    internal const uint ModNoRepeat = 0x4000;

    /// <summary>RegisterHotKey error: another window (of any program) registered the same hotkey.</summary>
    internal const int ErrorHotkeyAlreadyRegistered = 1409;

    /// <summary>SetWindowsHookEx: the low-level keyboard hook.</summary>
    internal const int WhKeyboardLl = 13;

    /// <summary>SetWindowsHookEx: the low-level mouse hook.</summary>
    internal const int WhMouseLl = 14;

    /// <summary>Hook code: the hook procedure must handle the event. Below 0: pass it on without a look.</summary>
    internal const int HcAction = 0;

    /// <summary>WM_KEYDOWN.</summary>
    internal const int WmKeyDown = 0x0100;

    /// <summary>WM_KEYUP.</summary>
    internal const int WmKeyUp = 0x0101;

    /// <summary>WM_SYSKEYDOWN: a key down while Alt is down, or F10.</summary>
    internal const int WmSysKeyDown = 0x0104;

    /// <summary>WM_SYSKEYUP.</summary>
    internal const int WmSysKeyUp = 0x0105;

    /// <summary>WM_MOUSEMOVE.</summary>
    internal const int WmMouseMove = 0x0200;

    /// <summary>WM_LBUTTONDOWN.</summary>
    internal const int WmLButtonDown = 0x0201;

    /// <summary>WM_LBUTTONUP.</summary>
    internal const int WmLButtonUp = 0x0202;

    /// <summary>WM_RBUTTONDOWN.</summary>
    internal const int WmRButtonDown = 0x0204;

    /// <summary>WM_RBUTTONUP.</summary>
    internal const int WmRButtonUp = 0x0205;

    /// <summary>WM_MBUTTONDOWN.</summary>
    internal const int WmMButtonDown = 0x0207;

    /// <summary>WM_MBUTTONUP.</summary>
    internal const int WmMButtonUp = 0x0208;

    /// <summary>WM_MOUSEWHEEL: the vertical wheel.</summary>
    internal const int WmMouseWheel = 0x020A;

    /// <summary>WM_XBUTTONDOWN: the side buttons (back and forward).</summary>
    internal const int WmXButtonDown = 0x020B;

    /// <summary>WM_XBUTTONUP.</summary>
    internal const int WmXButtonUp = 0x020C;

    /// <summary>WM_MOUSEHWHEEL: the horizontal wheel (tilt).</summary>
    internal const int WmMouseHWheel = 0x020E;

    /// <summary>WinEvent: another window became the foreground window.</summary>
    internal const uint EventSystemForeground = 0x0003;

    /// <summary>WinEvent: a window starts to minimise.</summary>
    internal const uint EventSystemMinimizeStart = 0x0016;

    /// <summary>WinEvent: an object moved or changed its size. For a window, idObject is OBJID_WINDOW.</summary>
    internal const uint EventObjectLocationChange = 0x800B;

    /// <summary>SetWinEventHook: call the procedure in this process, through the message loop of the thread that
    /// set the hook.</summary>
    internal const uint WinEventOutOfContext = 0x0000;

    /// <summary>SetWinEventHook: no events from the windows of this process.</summary>
    internal const uint WinEventSkipOwnProcess = 0x0002;

    /// <summary>WinEvent idObject: the window itself (not its caret, cursor or a child object).</summary>
    internal const int ObjIdWindow = 0;

    /// <summary>WinEvent idChild: the object itself.</summary>
    internal const int ChildIdSelf = 0;

    /// <summary>GetAsyncKeyState: the high bit is set while the key is down.</summary>
    internal const short KeyDownBit = unchecked((short)0x8000);

    /// <summary>A low-level hook procedure (WH_KEYBOARD_LL, WH_MOUSE_LL). Return a non-zero value to swallow
    /// the event; return CallNextHookEx to pass it on.</summary>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate nint LowLevelHookProc(int code, nint wParam, nint lParam);

    /// <summary>A WinEvent procedure.</summary>
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    internal delegate void WinEventProc(
        nint hook, uint eventType, nint window, int objectId, int childId, uint eventThreadId, uint eventTimeMs);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint virtualKey);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(nint window, int id);

    [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int hookType, LowLevelHookProc procedure, nint module, uint threadId);

    [DllImport("user32.dll")]
    internal static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hook);

    /// <summary>Returns 0 when Windows could not set the hook. It does not set a last error.</summary>
    [DllImport("user32.dll")]
    internal static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint module, WinEventProc procedure, uint processId, uint threadId, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWinEvent(nint hook);

    [DllImport("user32.dll")]
    internal static extern short GetAsyncKeyState(int virtualKey);

    /// <summary>KBDLLHOOKSTRUCT: the data of a low-level keyboard event.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct KbdLlHookStruct
    {
        public uint VirtualKey;
        public uint ScanCode;
        public uint Flags;
        public uint Time;
        public nuint ExtraInfo;
    }
}

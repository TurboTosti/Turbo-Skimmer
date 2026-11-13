using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Overlay;

/// <summary>
/// Watches the close triggers of the overlay (R8, R9, D4) with a low-level mouse hook, a low-level keyboard hook
/// and WinEvent hooks. The hooks exist only between <see cref="Start"/> and <see cref="Stop"/>: while a capture
/// runs and while the overlay is visible. In live mode (<see cref="StartEscapeOnly"/>), only the keyboard hook
/// exists, and only Esc stops live mode.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>Mouse: any button down, the wheel and the horizontal wheel close the overlay. The event still
/// reaches the app below.</description></item>
/// <item><description>Keyboard: <see cref="DismissRules.ForKey"/>. Esc is swallowed; other keys pass through.
/// A key that was already down at <see cref="Start"/> (for example the B of Ctrl+Alt+B) is ignored until it goes
/// up, so its auto-repeat does not close the overlay.</description></item>
/// <item><description>WinEvents: a new foreground window, a window that starts to minimise, and in "active window"
/// scope a move or size change of the captured window.</description></item>
/// </list>
/// <para>Thread rules: create and use the watcher on the UI thread. That thread must run a message loop: Windows
/// calls the hooks through it. The callbacks only decide and post the event to the dispatcher, so they return
/// within microseconds. A low-level hook that is too slow is skipped by Windows, and can be removed without a
/// message.</para>
/// </remarks>
internal sealed class DismissWatcher : IDismissWatcher, IDisposable
{
    private const int VkShift = 0x10;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;
    private const int VkLWin = 0x5B;
    private const int VkRWin = 0x5C;

    private readonly Dispatcher _dispatcher;
    private readonly Func<IReadOnlyList<HotkeyGesture>> _registeredHotkeys;
    private readonly Action<string> _log;
    private readonly Func<int, bool> _isKeyDown;
    private readonly bool _installHooks;

    // Native code calls these delegates. The fields keep them alive while a hook exists (AGENTS.md).
    private readonly Native.LowLevelHookProc _keyboardProcedure;
    private readonly Native.LowLevelHookProc _mouseProcedure;
    private readonly Native.WinEventProc _winEventProcedure;

    private readonly List<nint> _winEventHooks = [];
    private readonly HashSet<int> _heldAtStart = [];
    private nint _keyboardHook;
    private nint _mouseHook;
    private nint _targetWindow;
    private int _session;
    private bool _dismissPosted;

    /// <summary>Makes the watcher on the UI thread. It does not watch yet.</summary>
    /// <param name="dispatcher">The dispatcher of the UI thread.</param>
    /// <param name="registeredHotkeys">Gives the hotkeys that Windows registered now. Keys of these hotkeys do not
    /// close the overlay: WM_HOTKEY handles them.</param>
    /// <param name="log">Gets a plain-English line when Windows refuses a hook. Null:
    /// <see cref="Trace.TraceWarning(string)"/>.</param>
    public DismissWatcher(Dispatcher dispatcher, Func<IReadOnlyList<HotkeyGesture>> registeredHotkeys, Action<string>? log = null)
        : this(dispatcher, registeredHotkeys, log, IsKeyDownNow, installHooks: true)
    {
    }

    /// <summary>Makes the watcher with a custom key state. Tests use <paramref name="installHooks"/> false to run
    /// the rules without hooks.</summary>
    internal DismissWatcher(Dispatcher dispatcher, Func<IReadOnlyList<HotkeyGesture>> registeredHotkeys, Action<string>? log,
        Func<int, bool> isKeyDown, bool installHooks)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _registeredHotkeys = registeredHotkeys ?? throw new ArgumentNullException(nameof(registeredHotkeys));
        _log = log ?? (line => Trace.TraceWarning(line));
        _isKeyDown = isKeyDown ?? throw new ArgumentNullException(nameof(isKeyDown));
        _installHooks = installHooks;
        _keyboardProcedure = KeyboardCallback;
        _mouseProcedure = MouseCallback;
        _winEventProcedure = WinEventCallback;
    }

    /// <inheritdoc />
    public event EventHandler<DismissReason>? DismissRequested;

    /// <inheritdoc />
    public bool IsWatching { get; private set; }

    /// <summary>True while the low-level keyboard hook exists.</summary>
    internal bool HasKeyboardHook => _keyboardHook != 0;

    /// <summary>True while the low-level mouse hook exists.</summary>
    internal bool HasMouseHook => _mouseHook != 0;

    /// <summary>The number of WinEvent hooks that exist now.</summary>
    internal int WinEventHookCount => _winEventHooks.Count;

    /// <summary>True while the watch reacts only to Esc (live mode).</summary>
    internal bool IsEscapeOnly { get; private set; }

    /// <inheritdoc />
    /// <remarks>A second Start first stops the earlier watch.</remarks>
    public void Start(nint targetWindow) => Begin(targetWindow, escapeOnly: false);

    /// <inheritdoc />
    /// <remarks>Only the low-level keyboard hook exists: no mouse hook and no WinEvent hook. A second Start first
    /// stops the earlier watch.</remarks>
    public void StartEscapeOnly() => Begin(0, escapeOnly: true);

    /// <inheritdoc />
    /// <remarks>It removes every hook at once. An event that a callback posted before is dropped.</remarks>
    public void Stop()
    {
        _dispatcher.VerifyAccess();
        IsWatching = false;
        IsEscapeOnly = false;
        RemoveHooks();
        _heldAtStart.Clear();
        _targetWindow = 0;
    }

    /// <summary>Stops the watch. Call it on the UI thread.</summary>
    public void Dispose() => Stop();

    /// <summary>Decides about one key event and posts the close event. The keyboard hook calls it.</summary>
    /// <returns>The action. <see cref="DismissAction.DismissAndSwallow"/>: the hook swallows the key.</returns>
    internal DismissAction OnKey(int virtualKey, bool isKeyDown)
    {
        if (!IsWatching)
        {
            return DismissAction.None;
        }

        if (_heldAtStart.Contains(virtualKey))
        {
            // Down before the watch started: an auto-repeat is not new input. Its key up ends that.
            if (!isKeyDown)
            {
                _heldAtStart.Remove(virtualKey);
            }

            return DismissAction.None;
        }

        DismissAction action = DismissRules.ForKey(virtualKey, isKeyDown, HeldModifiers(), _registeredHotkeys());
        if (IsEscapeOnly && action != DismissAction.DismissAndSwallow)
        {
            // Live mode: typing and other keys do not stop it.
            return DismissAction.None;
        }

        if (action != DismissAction.None)
        {
            Post(action == DismissAction.DismissAndSwallow ? DismissReason.Escape : DismissReason.Key);
        }

        return action;
    }

    /// <summary>Decides about one low-level mouse message and posts the close event. The mouse hook calls it.</summary>
    internal DismissAction OnMouse(int message)
    {
        if (!IsWatching || IsEscapeOnly)
        {
            return DismissAction.None;
        }

        DismissAction action = DismissRules.ForMouse(message);
        if (action != DismissAction.None)
        {
            Post(DismissReason.Mouse);
        }

        return action;
    }

    /// <summary>Decides about one WinEvent and posts the close event. The WinEvent hooks call it.</summary>
    internal void OnWinEvent(uint eventType, nint window, int objectId, int childId)
    {
        if (!IsWatching || IsEscapeOnly)
        {
            return;
        }

        DismissReason? reason = eventType switch
        {
            Native.EventSystemForeground => DismissReason.Foreground,
            Native.EventSystemMinimizeStart => DismissReason.Minimize,
            Native.EventObjectLocationChange when IsTargetWindow(window, objectId, childId) => DismissReason.TargetMoved,
            _ => null,
        };
        if (reason is { } found)
        {
            Post(found);
        }
    }

    private void Begin(nint targetWindow, bool escapeOnly)
    {
        _dispatcher.VerifyAccess();
        Stop();
        _session++;
        _dismissPosted = false;
        _targetWindow = targetWindow;
        RememberHeldKeys();
        IsWatching = true;
        IsEscapeOnly = escapeOnly;
        if (_installHooks)
        {
            InstallHooks(targetWindow, escapeOnly);
        }
    }

    private static bool IsKeyDownNow(int virtualKey) => (Native.GetAsyncKeyState(virtualKey) & Native.KeyDownBit) != 0;

    private bool IsTargetWindow(nint window, int objectId, int childId) =>
        _targetWindow != 0 && window == _targetWindow && objectId == Native.ObjIdWindow && childId == Native.ChildIdSelf;

    private HotkeyModifiers HeldModifiers()
    {
        HotkeyModifiers held = HotkeyModifiers.None;
        held |= _isKeyDown(VkControl) ? HotkeyModifiers.Ctrl : HotkeyModifiers.None;
        held |= _isKeyDown(VkMenu) ? HotkeyModifiers.Alt : HotkeyModifiers.None;
        held |= _isKeyDown(VkShift) ? HotkeyModifiers.Shift : HotkeyModifiers.None;
        held |= _isKeyDown(VkLWin) || _isKeyDown(VkRWin) ? HotkeyModifiers.Win : HotkeyModifiers.None;
        return held;
    }

    /// <summary>Remembers the keys (not modifiers, not mouse buttons) that are down now.</summary>
    private void RememberHeldKeys()
    {
        _heldAtStart.Clear();
        for (int virtualKey = 0x08; virtualKey <= 0xFE; virtualKey++)
        {
            if (!DismissRules.IsModifierKey(virtualKey) && _isKeyDown(virtualKey))
            {
                _heldAtStart.Add(virtualKey);
            }
        }
    }

    /// <summary>Posts one close event per watch. The event is raised only if the same watch still runs then.</summary>
    private void Post(DismissReason reason)
    {
        if (_dismissPosted)
        {
            return;
        }

        _dismissPosted = true;
        int session = _session;
        _dispatcher.InvokeAsync(() =>
        {
            if (IsWatching && session == _session)
            {
                DismissRequested?.Invoke(this, reason);
            }
        });
    }

    private void InstallHooks(nint targetWindow, bool escapeOnly)
    {
        nint module = Native.GetModuleHandle(null);
        _keyboardHook = Native.SetWindowsHookEx(Native.WhKeyboardLl, _keyboardProcedure, module, 0);
        if (_keyboardHook == 0)
        {
            _log($"Windows did not set the keyboard hook (error {Marshal.GetLastWin32Error()}). Esc and other keys do not close the overlay; the hotkey does.");
        }

        if (escapeOnly)
        {
            return;
        }

        _mouseHook = Native.SetWindowsHookEx(Native.WhMouseLl, _mouseProcedure, module, 0);
        if (_mouseHook == 0)
        {
            _log($"Windows did not set the mouse hook (error {Marshal.GetLastWin32Error()}). Clicks and scrolls do not close the overlay; the hotkey and Esc do.");
        }

        const uint Flags = Native.WinEventOutOfContext | Native.WinEventSkipOwnProcess;
        AddWinEventHook(Native.EventSystemForeground, 0, 0, Flags);
        AddWinEventHook(Native.EventSystemMinimizeStart, 0, 0, Flags);
        if (targetWindow != 0)
        {
            uint threadId = Native.GetWindowThreadProcessId(targetWindow, out uint processId);
            if (threadId != 0)
            {
                // Only the target's thread: a location hook on all threads would get every caret and window move.
                AddWinEventHook(Native.EventObjectLocationChange, processId, threadId, Native.WinEventOutOfContext);
            }
        }
    }

    private void AddWinEventHook(uint eventType, uint processId, uint threadId, uint flags)
    {
        nint hook = Native.SetWinEventHook(eventType, eventType, 0, _winEventProcedure, processId, threadId, flags);
        if (hook == 0)
        {
            _log($"Windows did not set the WinEvent hook 0x{eventType:X4}. A window switch or move may not close the overlay.");
            return;
        }

        _winEventHooks.Add(hook);
    }

    private void RemoveHooks()
    {
        if (_keyboardHook != 0)
        {
            Native.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
        }

        if (_mouseHook != 0)
        {
            Native.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = 0;
        }

        foreach (nint hook in _winEventHooks)
        {
            Native.UnhookWinEvent(hook);
        }

        _winEventHooks.Clear();
    }

    // The callbacks below run on the UI thread, from its message loop. An exception must not reach native code
    // (it would end the process), so each callback catches everything and passes the event on.

    private nint KeyboardCallback(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code == Native.HcAction)
            {
                // KBDLLHOOKSTRUCT starts with vkCode (a DWORD).
                int virtualKey = Marshal.ReadInt32(lParam);
                bool isKeyDown = (int)wParam is Native.WmKeyDown or Native.WmSysKeyDown;
                if (OnKey(virtualKey, isKeyDown) == DismissAction.DismissAndSwallow)
                {
                    return 1;
                }
            }
        }
        catch (Exception exception)
        {
            _log($"The keyboard hook failed: {exception.GetType().Name}: {exception.Message}");
        }

        return Native.CallNextHookEx(0, code, wParam, lParam);
    }

    private nint MouseCallback(int code, nint wParam, nint lParam)
    {
        try
        {
            if (code == Native.HcAction)
            {
                OnMouse((int)wParam);
            }
        }
        catch (Exception exception)
        {
            _log($"The mouse hook failed: {exception.GetType().Name}: {exception.Message}");
        }

        return Native.CallNextHookEx(0, code, wParam, lParam);
    }

    private void WinEventCallback(nint hook, uint eventType, nint window, int objectId, int childId, uint eventThreadId, uint eventTimeMs)
    {
        try
        {
            OnWinEvent(eventType, window, objectId, childId);
        }
        catch (Exception exception)
        {
            _log($"The WinEvent hook failed: {exception.GetType().Name}: {exception.Message}");
        }
    }
}

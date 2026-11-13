using System.Runtime.InteropServices;
using System.Windows.Interop;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Hotkeys;

/// <summary>The result of one hotkey registration.</summary>
internal enum HotkeyStatus
{
    /// <summary>Windows registered the hotkey. Turbo Skimmer gets it from any app.</summary>
    Ok,

    /// <summary>Another program (or another window) already uses the hotkey (Win32 error 1409).</summary>
    Conflict,

    /// <summary>Windows refused the hotkey for another reason. <see cref="HotkeyRegistration.ErrorCode"/> says why.</summary>
    Failed,
}

/// <summary>One hotkey and the result of its registration.</summary>
/// <param name="Gesture">The hotkey.</param>
/// <param name="Status">The result.</param>
/// <param name="ErrorCode">The Win32 error code when <paramref name="Status"/> is not <see cref="HotkeyStatus.Ok"/>; else 0.</param>
internal readonly record struct HotkeyRegistration(HotkeyGesture Gesture, HotkeyStatus Status, int ErrorCode)
{
    /// <summary>True when Windows registered the hotkey.</summary>
    public bool IsOk => Status == HotkeyStatus.Ok;
}

/// <summary>The result of <see cref="HotkeyService.Apply"/>: one registration for each hotkey.</summary>
/// <param name="Main">The overlay hotkey (R1).</param>
/// <param name="Live">The live-mode hotkey (R20).</param>
internal sealed record HotkeyApplyResult(HotkeyRegistration Main, HotkeyRegistration Live)
{
    /// <summary>True when Windows registered both hotkeys.</summary>
    public bool AllOk => Main.IsOk && Live.IsOk;
}

/// <summary>
/// The global hotkeys (R1, R14). A message-only window receives WM_HOTKEY and raises <see cref="MainPressed"/> or
/// <see cref="LivePressed"/>. Both hotkeys use MOD_NOREPEAT, so a key that the user keeps down gives one event.
/// </summary>
/// <remarks>
/// <para>Create and use the service on a thread with a WPF dispatcher (in the app: the UI thread). The events come
/// on that thread. Each method throws <see cref="InvalidOperationException"/> on another thread.</para>
/// <para>Registered hotkeys never reach other apps, and also not the settings window. <see cref="Suspend"/> and
/// <see cref="Resume"/> let the hotkey box of the settings window (T8) see the keys.</para>
/// </remarks>
internal sealed class HotkeyService : IDisposable
{
    /// <summary>The hotkey ID of the overlay hotkey. Apps may use 0x0000 to 0xBFFF.</summary>
    internal const int MainId = 0x7B01;

    /// <summary>The hotkey ID of the live-mode hotkey.</summary>
    internal const int LiveId = 0x7B02;

    /// <summary>HWND_MESSAGE: the parent of a message-only window. Such a window is never visible.</summary>
    private static readonly nint MessageOnlyParent = -3;

    private readonly HwndSource _source;

    /// <summary>The window procedure hook. The field keeps the delegate alive while the window exists.</summary>
    private readonly HwndSourceHook _hook;

    private HotkeyGesture? _main;
    private HotkeyGesture? _live;
    private bool _mainRegistered;
    private bool _liveRegistered;

    /// <summary>Creates the message-only window on the calling thread. No hotkey is registered yet.</summary>
    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("Turbo Skimmer hotkeys")
        {
            ParentWindow = MessageOnlyParent,
            WindowStyle = 0,
            Width = 0,
            Height = 0,
        });
        _hook = WindowProcedure;
        _source.AddHook(_hook);
    }

    /// <summary>Raised on the UI thread when the user presses the overlay hotkey.</summary>
    public event EventHandler? MainPressed;

    /// <summary>Raised on the UI thread when the user presses the live-mode hotkey.</summary>
    public event EventHandler? LivePressed;

    /// <summary>The handle of the message-only window, or 0 after <see cref="Dispose"/>.</summary>
    public nint Handle => _source.IsDisposed ? 0 : _source.Handle;

    /// <summary>The result of the last <see cref="Apply"/> or <see cref="Resume"/>, or null when no hotkey is
    /// applied (before the first Apply, or after <see cref="UnregisterAll"/>).</summary>
    public HotkeyApplyResult? Current { get; private set; }

    /// <summary>True between <see cref="Suspend"/> and <see cref="Resume"/>.</summary>
    public bool IsSuspended { get; private set; }

    /// <summary>The hotkeys that Windows registered now. While suspended, none.</summary>
    public IReadOnlyList<HotkeyGesture> RegisteredGestures
    {
        get
        {
            var gestures = new List<HotkeyGesture>(2);
            if (_mainRegistered && _main is { } main)
            {
                gestures.Add(main);
            }

            if (_liveRegistered && _live is { } live)
            {
                gestures.Add(live);
            }

            return gestures;
        }
    }

    /// <summary>Registers both hotkeys with MOD_NOREPEAT. Hotkeys of an earlier call are unregistered first. A
    /// suspension ends.</summary>
    /// <param name="main">The overlay hotkey.</param>
    /// <param name="live">The live-mode hotkey. It must differ from <paramref name="main"/>.</param>
    /// <returns>For each hotkey: Ok, Conflict (another program uses it) or Failed.</returns>
    /// <exception cref="ArgumentException">A gesture is not valid, or both are the same.</exception>
    public HotkeyApplyResult Apply(HotkeyGesture main, HotkeyGesture live)
    {
        CheckUsable();
        if (!main.IsValid || !live.IsValid)
        {
            throw new ArgumentException("Both hotkeys must be valid gestures, for example Ctrl+Alt+B.");
        }

        if (main == live)
        {
            throw new ArgumentException($"The overlay hotkey and the live-mode hotkey are both {main}. They must differ.", nameof(live));
        }

        UnregisterBoth();
        _main = main;
        _live = live;
        IsSuspended = false;
        return RegisterBoth();
    }

    /// <summary>Unregisters both hotkeys and forgets them (the user disabled Turbo Skimmer).</summary>
    public void UnregisterAll()
    {
        CheckUsable();
        UnregisterBoth();
        _main = null;
        _live = null;
        IsSuspended = false;
        Current = null;
    }

    /// <summary>Unregisters both hotkeys for a moment, so the hotkey box of the settings window gets the keys.
    /// <see cref="Resume"/> registers them again.</summary>
    public void Suspend()
    {
        CheckUsable();
        UnregisterBoth();
        IsSuspended = true;
    }

    /// <summary>Registers the hotkeys of the last <see cref="Apply"/> again after <see cref="Suspend"/>.</summary>
    /// <returns>The new result; <see cref="Current"/> when the service was not suspended; null when no hotkey
    /// is applied.</returns>
    public HotkeyApplyResult? Resume()
    {
        CheckUsable();
        if (!IsSuspended)
        {
            return Current;
        }

        IsSuspended = false;
        return _main is null || _live is null ? null : RegisterBoth();
    }

    /// <summary>Unregisters both hotkeys and destroys the window. Call it on the thread that created the service.</summary>
    public void Dispose()
    {
        if (_source.IsDisposed)
        {
            return;
        }

        _source.VerifyAccess();
        UnregisterBoth();
        _source.RemoveHook(_hook);
        _source.Dispose();
    }

    private HotkeyApplyResult RegisterBoth()
    {
        HotkeyRegistration main = Register(MainId, _main!.Value);
        _mainRegistered = main.IsOk;
        HotkeyRegistration live = Register(LiveId, _live!.Value);
        _liveRegistered = live.IsOk;
        Current = new HotkeyApplyResult(main, live);
        return Current;
    }

    private HotkeyRegistration Register(int id, HotkeyGesture gesture)
    {
        uint modifiers = (uint)gesture.Modifiers | Native.ModNoRepeat;
        if (Native.RegisterHotKey(_source.Handle, id, modifiers, (uint)gesture.VirtualKey))
        {
            return new HotkeyRegistration(gesture, HotkeyStatus.Ok, 0);
        }

        int error = Marshal.GetLastWin32Error();
        HotkeyStatus status = error == Native.ErrorHotkeyAlreadyRegistered ? HotkeyStatus.Conflict : HotkeyStatus.Failed;
        return new HotkeyRegistration(gesture, status, error);
    }

    private void UnregisterBoth()
    {
        if (_mainRegistered)
        {
            Native.UnregisterHotKey(_source.Handle, MainId);
            _mainRegistered = false;
        }

        if (_liveRegistered)
        {
            Native.UnregisterHotKey(_source.Handle, LiveId);
            _liveRegistered = false;
        }
    }

    /// <summary>Turns WM_HOTKEY into <see cref="MainPressed"/> or <see cref="LivePressed"/>.</summary>
    private nint WindowProcedure(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message != Native.WmHotkey)
        {
            return 0;
        }

        switch ((int)wParam)
        {
            case MainId when _mainRegistered:
                handled = true;
                MainPressed?.Invoke(this, EventArgs.Empty);
                break;
            case LiveId when _liveRegistered:
                handled = true;
                LivePressed?.Invoke(this, EventArgs.Empty);
                break;
        }

        return 0;
    }

    private void CheckUsable()
    {
        ObjectDisposedException.ThrowIf(_source.IsDisposed, this);
        _source.VerifyAccess();
    }
}

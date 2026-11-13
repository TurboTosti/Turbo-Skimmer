using System.Windows.Threading;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;
using TurboSkimmer.Overlay;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>
/// The close-trigger watcher. Most tests run the hook logic without hooks (installHooks false) and a fake key
/// state. One test installs the real hooks and removes them at once: the hooks pass every event on, so the user's
/// input is not changed.
/// </summary>
public sealed class DismissWatcherTests
{
    private const int VkB = 0x42;
    private const int VkA = 0x41;
    private const int VkControl = 0x11;
    private const int VkMenu = 0x12;

    private static readonly HotkeyGesture[] Hotkeys = [HotkeyGesture.Parse("Ctrl+Alt+B")];

    [Fact]
    public void OnKey_EscWhileWatching_SwallowsAndRaisesEscapeOnce()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            Assert.Equal(DismissAction.DismissAndSwallow, watcher.OnKey(DismissRules.VkEscape, isKeyDown: true));
            Assert.Equal(DismissAction.DismissAndSwallow, watcher.OnKey(DismissRules.VkEscape, isKeyDown: true));
        });

        Assert.Equal([DismissReason.Escape], reasons);
    }

    [Fact]
    public void OnKey_NotWatching_DoesNothing()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            Assert.Equal(DismissAction.None, watcher.OnKey(DismissRules.VkEscape, isKeyDown: true));
            Assert.Equal(DismissAction.None, watcher.OnMouse(Native.WmLButtonDown));
            watcher.OnWinEvent(Native.EventSystemForeground, 0x10, 0, 0);
        });

        Assert.Empty(reasons);
    }

    [Fact]
    public void OnKey_HotkeyKeyHeldAtStart_IgnoresItsRepeatsUntilItGoesUp()
    {
        var down = new HashSet<int> { VkB, VkControl, VkMenu };
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            down.Remove(VkControl);
            down.Remove(VkMenu);

            // Auto-repeat of B after the user released Ctrl and Alt: not new input.
            Assert.Equal(DismissAction.None, watcher.OnKey(VkB, isKeyDown: true));
            Assert.Equal(DismissAction.None, watcher.OnKey(VkB, isKeyDown: false));
            down.Remove(VkB);
            DispatcherThread.DoEvents();
            Assert.Equal(DismissAction.Dismiss, watcher.OnKey(VkB, isKeyDown: true));
        }, down);

        Assert.Equal([DismissReason.Key], reasons);
    }

    [Fact]
    public void OnKey_HotkeyWithHeldModifiers_PassesThroughForWmHotkey()
    {
        var down = new HashSet<int>();
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            down.UnionWith([VkControl, VkMenu]);

            Assert.Equal(DismissAction.None, watcher.OnKey(VkB, isKeyDown: true));
        }, down);

        Assert.Empty(reasons);
    }

    [Fact]
    public void OnKey_OtherKey_PassesThroughAndRaisesKey()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            Assert.Equal(DismissAction.Dismiss, watcher.OnKey(VkA, isKeyDown: true));
        });

        Assert.Equal([DismissReason.Key], reasons);
    }

    [Theory]
    [InlineData(Native.WmLButtonDown)]
    [InlineData(Native.WmRButtonDown)]
    [InlineData(Native.WmMouseWheel)]
    [InlineData(Native.WmMouseHWheel)]
    public void OnMouse_ButtonOrWheel_PassesThroughAndRaisesMouse(int message)
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            watcher.OnMouse(Native.WmMouseMove);
            Assert.Equal(DismissAction.Dismiss, watcher.OnMouse(message));
        });

        Assert.Equal([DismissReason.Mouse], reasons);
    }

    [Fact]
    public void OnMouse_MoveOnly_RaisesNothing()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            Assert.Equal(DismissAction.None, watcher.OnMouse(Native.WmMouseMove));
            Assert.Equal(DismissAction.None, watcher.OnMouse(Native.WmLButtonUp));
        });

        Assert.Empty(reasons);
    }

    [Theory]
    [InlineData(Native.EventSystemForeground, (int)DismissReason.Foreground)]
    [InlineData(Native.EventSystemMinimizeStart, (int)DismissReason.Minimize)]
    public void OnWinEvent_ForegroundOrMinimize_RaisesIt(uint eventType, int expected)
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            watcher.OnWinEvent(eventType, 0x5678, Native.ObjIdWindow, Native.ChildIdSelf);
        });

        Assert.Equal([(DismissReason)expected], reasons);
    }

    [Fact]
    public void OnWinEvent_LocationChange_OnlyTheTargetWindowItselfCounts()
    {
        const int ObjIdCaret = -8;
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0x1234);
            watcher.OnWinEvent(Native.EventObjectLocationChange, 0x9999, Native.ObjIdWindow, Native.ChildIdSelf);
            watcher.OnWinEvent(Native.EventObjectLocationChange, 0x1234, ObjIdCaret, Native.ChildIdSelf);
            watcher.OnWinEvent(Native.EventObjectLocationChange, 0x1234, Native.ObjIdWindow, 3);
            DispatcherThread.DoEvents();
            watcher.OnWinEvent(Native.EventObjectLocationChange, 0x1234, Native.ObjIdWindow, Native.ChildIdSelf);
        });

        Assert.Equal([DismissReason.TargetMoved], reasons);
    }

    [Fact]
    public void OnWinEvent_LocationChangeWithoutTarget_RaisesNothing()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            watcher.OnWinEvent(Native.EventObjectLocationChange, 0, Native.ObjIdWindow, Native.ChildIdSelf);
        });

        Assert.Empty(reasons);
    }

    [Fact]
    public void Stop_AfterAPostedEvent_DropsTheEvent()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            watcher.OnMouse(Native.WmLButtonDown);
            watcher.Stop();
        });

        Assert.Empty(reasons);
    }

    [Fact]
    public void Start_Again_DropsTheEventOfTheEarlierWatchAndAllowsANewOne()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.Start(0);
            watcher.OnMouse(Native.WmLButtonDown);
            watcher.Start(0);
            DispatcherThread.DoEvents();
            watcher.OnKey(VkA, isKeyDown: true);
        });

        Assert.Equal([DismissReason.Key], reasons);
    }

    [Fact]
    public void StartStop_RealHooks_ExistOnlyWhileWatching()
    {
        StaRunner.Run(() =>
        {
            var log = new List<string>();
            using var watcher = new DismissWatcher(Dispatcher.CurrentDispatcher, () => Hotkeys, log.Add);
            using var target = new OverlayWindow(log.Add);
            Assert.False(watcher.HasKeyboardHook || watcher.HasMouseHook || watcher.WinEventHookCount > 0);

            // Install and remove at once: the hooks pass every event on, and no event waits for this thread.
            watcher.Start(target.Handle);
            (bool keyboard, bool mouse, int winEvents, bool watching) =
                (watcher.HasKeyboardHook, watcher.HasMouseHook, watcher.WinEventHookCount, watcher.IsWatching);
            watcher.Stop();

            Assert.True(keyboard);
            Assert.True(mouse);
            Assert.Equal(3, winEvents);
            Assert.True(watching);
            Assert.False(watcher.HasKeyboardHook || watcher.HasMouseHook || watcher.WinEventHookCount > 0);
            Assert.False(watcher.IsWatching);
            Assert.Empty(log);
        });
    }

    [Fact]
    public void StartEscapeOnly_Esc_SwallowsAndRaisesEscape()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.StartEscapeOnly();
            Assert.True(watcher.IsEscapeOnly);
            Assert.Equal(DismissAction.DismissAndSwallow, watcher.OnKey(DismissRules.VkEscape, isKeyDown: true));
        });

        Assert.Equal([DismissReason.Escape], reasons);
    }

    [Fact]
    public void StartEscapeOnly_TypingClicksScrollsAndWindowSwitches_DoNothing()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.StartEscapeOnly();
            Assert.Equal(DismissAction.None, watcher.OnKey(VkA, isKeyDown: true));
            Assert.Equal(DismissAction.None, watcher.OnMouse(Native.WmLButtonDown));
            Assert.Equal(DismissAction.None, watcher.OnMouse(Native.WmMouseWheel));
            watcher.OnWinEvent(Native.EventSystemForeground, 0x10, 0, 0);
            watcher.OnWinEvent(Native.EventSystemMinimizeStart, 0x10, 0, 0);
        });

        Assert.Empty(reasons);
    }

    [Fact]
    public void StartEscapeOnly_CtrlEsc_PassesThroughAndRaisesNothing()
    {
        // Ctrl+Esc opens the Start menu: in live mode it does not stop live mode either.
        List<DismissReason> reasons = Run(
            watcher =>
            {
                watcher.StartEscapeOnly();
                Assert.Equal(DismissAction.None, watcher.OnKey(DismissRules.VkEscape, isKeyDown: true));
            },
            keysDown: [VkControl]);

        Assert.Empty(reasons);
    }

    [Fact]
    public void Start_AfterEscapeOnly_WatchesEverythingAgain()
    {
        List<DismissReason> reasons = Run(watcher =>
        {
            watcher.StartEscapeOnly();
            watcher.Start(0);
            Assert.False(watcher.IsEscapeOnly);
            Assert.Equal(DismissAction.Dismiss, watcher.OnMouse(Native.WmLButtonDown));
        });

        Assert.Equal([DismissReason.Mouse], reasons);
    }

    [Fact]
    public void StartEscapeOnlyStop_RealHooks_OnlyTheKeyboardHookExists()
    {
        StaRunner.Run(() =>
        {
            var log = new List<string>();
            using var watcher = new DismissWatcher(Dispatcher.CurrentDispatcher, () => Hotkeys, log.Add);

            // Install and remove at once: the hook passes every key on, and no event waits for this thread.
            watcher.StartEscapeOnly();
            (bool keyboard, bool mouse, int winEvents) = (watcher.HasKeyboardHook, watcher.HasMouseHook, watcher.WinEventHookCount);
            watcher.Stop();

            Assert.True(keyboard);
            Assert.False(mouse);
            Assert.Equal(0, winEvents);
            Assert.False(watcher.HasKeyboardHook);
            Assert.False(watcher.IsEscapeOnly);
            Assert.Empty(log);
        });
    }

    [Fact]
    public void Start_OtherThread_Throws()
    {
        DismissWatcher watcher = StaRunner.Run(() => new DismissWatcher(Dispatcher.CurrentDispatcher, () => Hotkeys));

        Assert.Throws<InvalidOperationException>(() => watcher.Start(0));
    }

    /// <summary>Runs <paramref name="body"/> with a watcher without hooks on an STA thread, then runs the posted
    /// events and returns the reasons that the watcher raised.</summary>
    private static List<DismissReason> Run(Action<DismissWatcher> body, HashSet<int>? keysDown = null)
    {
        return StaRunner.Run(() =>
        {
            var reasons = new List<DismissReason>();
            HashSet<int> down = keysDown ?? [];
            var watcher = new DismissWatcher(Dispatcher.CurrentDispatcher, () => Hotkeys, null, down.Contains, installHooks: false);
            watcher.DismissRequested += (_, reason) => reasons.Add(reason);
            body(watcher);
            DispatcherThread.DoEvents();
            return reasons;
        });
    }
}

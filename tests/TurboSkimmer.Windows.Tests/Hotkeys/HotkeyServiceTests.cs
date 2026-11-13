using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Hotkeys;

/// <summary>
/// The global hotkeys. Safety (AGENTS.md): the tests use unusual combinations (Ctrl+Alt+Shift or Ctrl+Alt+Win with F13 to F23) that no
/// common program uses, never press keys, and unregister every hotkey. Each test uses its own keys, so tests in
/// parallel do not see each other's registrations. <c>SettingsHotkeyTests</c> also uses Ctrl+Alt+Win+F13..F16, so both
/// classes share <see cref="HotkeyCollection"/> and run one after another.
/// </summary>
[Collection(HotkeyCollection.Name)]
public sealed class HotkeyServiceTests
{
    [Fact]
    public void Apply_FreeGestures_RegistersBothWithOk()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();

            HotkeyApplyResult result = service.Apply(Gesture("F23"), Gesture("F22"));

            Assert.True(result.AllOk);
            Assert.Equal(new HotkeyRegistration(Gesture("F23"), HotkeyStatus.Ok, 0), result.Main);
            Assert.Equal(new HotkeyRegistration(Gesture("F22"), HotkeyStatus.Ok, 0), result.Live);
            Assert.Same(result, service.Current);
            Assert.Equal([Gesture("F23"), Gesture("F22")], service.RegisteredGestures);
            Assert.NotEqual(0, service.Handle);
        });
    }

    [Fact]
    public void Apply_GestureOfAnotherWindow_ReportsConflict()
    {
        StaRunner.Run(() =>
        {
            using var first = new HotkeyService();
            using var second = new HotkeyService();
            Assert.True(first.Apply(Gesture("F21"), Gesture("F20")).AllOk);

            HotkeyApplyResult result = second.Apply(Gesture("F21"), Gesture("F19"));

            Assert.Equal(HotkeyStatus.Conflict, result.Main.Status);
            Assert.Equal(Native.ErrorHotkeyAlreadyRegistered, result.Main.ErrorCode);
            Assert.Equal(HotkeyStatus.Ok, result.Live.Status);
            Assert.False(result.AllOk);
            Assert.Equal([Gesture("F19")], second.RegisteredGestures);
        });
    }

    [Fact]
    public void Dispose_RegisteredGestures_UnregistersThemForOtherWindows()
    {
        StaRunner.Run(() =>
        {
            var first = new HotkeyService();
            first.Apply(Gesture("F18"), Gesture("F17"));

            first.Dispose();

            using var second = new HotkeyService();
            Assert.True(second.Apply(Gesture("F18"), Gesture("F17")).AllOk);
            Assert.Equal(0, first.Handle);
        });
    }

    [Fact]
    public void Apply_Again_UnregistersTheOldGestures()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();
            using var other = new HotkeyService();
            service.Apply(Gesture("F16"), Gesture("F15"));

            service.Apply(Gesture("F14"), Gesture("F13"));

            Assert.True(other.Apply(Gesture("F16"), Gesture("F15")).AllOk);
        });
    }

    [Fact]
    public void SuspendResume_FreesTheGesturesAndRegistersThemAgain()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();
            service.Apply(Gesture("F13", "Ctrl+Alt+Win"), Gesture("F14", "Ctrl+Alt+Win"));

            service.Suspend();
            Assert.True(service.IsSuspended);
            Assert.Empty(service.RegisteredGestures);
            using (var other = new HotkeyService())
            {
                // While suspended, the gesture is free: the settings window's hotkey box gets the keys.
                Assert.True(other.Apply(Gesture("F13", "Ctrl+Alt+Win"), Gesture("F15", "Ctrl+Alt+Win")).AllOk);
            }

            HotkeyApplyResult? result = service.Resume();

            Assert.False(service.IsSuspended);
            Assert.NotNull(result);
            Assert.True(result.AllOk);
            Assert.Equal(2, service.RegisteredGestures.Count);
        });
    }

    [Fact]
    public void UnregisterAll_ForgetsTheGestures()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();
            service.Apply(Gesture("F16", "Ctrl+Alt+Win"), Gesture("F17", "Ctrl+Alt+Win"));

            service.UnregisterAll();

            Assert.Null(service.Current);
            Assert.Empty(service.RegisteredGestures);
            Assert.Null(service.Resume());
            using var other = new HotkeyService();
            Assert.True(other.Apply(Gesture("F16", "Ctrl+Alt+Win"), Gesture("F17", "Ctrl+Alt+Win")).AllOk);
        });
    }

    [Fact]
    public void WmHotkey_RegisteredIds_RaiseMainPressedAndLivePressed()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();
            service.Apply(Gesture("F18", "Ctrl+Alt+Win"), Gesture("F19", "Ctrl+Alt+Win"));
            var events = new List<string>();
            service.MainPressed += (_, _) => events.Add("main");
            service.LivePressed += (_, _) => events.Add("live");

            TestNative.SendMessage(service.Handle, Native.WmHotkey, HotkeyService.MainId, 0);
            TestNative.SendMessage(service.Handle, Native.WmHotkey, HotkeyService.LiveId, 0);
            TestNative.SendMessage(service.Handle, Native.WmHotkey, 0x1234, 0);

            Assert.Equal(["main", "live"], events);
        });
    }

    [Fact]
    public void WmHotkey_WhileSuspended_RaisesNothing()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();
            service.Apply(Gesture("F20", "Ctrl+Alt+Win"), Gesture("F21", "Ctrl+Alt+Win"));
            int pressed = 0;
            service.MainPressed += (_, _) => pressed++;
            service.Suspend();

            TestNative.SendMessage(service.Handle, Native.WmHotkey, HotkeyService.MainId, 0);

            Assert.Equal(0, pressed);
        });
    }

    [Fact]
    public void Apply_SameGestureTwice_Throws()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();

            Assert.Throws<ArgumentException>(() => service.Apply(Gesture("F22", "Ctrl+Alt+Win"), Gesture("F22", "Ctrl+Alt+Win")));
            Assert.Empty(service.RegisteredGestures);
        });
    }

    [Fact]
    public void Apply_OtherThread_Throws()
    {
        StaRunner.Run(() =>
        {
            using var service = new HotkeyService();

            // The creating thread stays alive: when its dispatcher ends, WPF disposes the HwndSource.
            Exception? error = Task.Run(() => Record.Exception(
                () => service.Apply(Gesture("F13", "Ctrl+Alt+Win"), Gesture("F14", "Ctrl+Alt+Win")))).GetAwaiter().GetResult();

            Assert.IsType<InvalidOperationException>(error);
            Assert.Empty(service.RegisteredGestures);
        });
    }

    private static HotkeyGesture Gesture(string key, string modifiers = "Ctrl+Alt+Shift") => HotkeyGesture.Parse($"{modifiers}+{key}");
}

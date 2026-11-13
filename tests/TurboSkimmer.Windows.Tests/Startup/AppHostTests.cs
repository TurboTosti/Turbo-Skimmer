using System.IO;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Startup;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.Startup;

/// <summary>
/// The running app with a hidden tray icon, real hotkeys, a temp settings file and an overlay controller with fakes.
/// Safety (AGENTS.md): no icon or window appears, the settings file is in a temp folder, and the hotkeys are unusual
/// combinations (Ctrl+Shift+Win with F13 to F20) that every test unregisters. Another program on one test PC already
/// holds Ctrl+Shift+Win+F21 and +F22. The settings never use the default Ctrl+Alt+B.
/// </summary>
public sealed class AppHostTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private string SettingsPath => _folder.Combine("TurboSkimmer", SettingsStore.FileName);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Start_FreeHotkeys_RegistersThemAndTheTooltipShowsTheHotkey()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);

            rig.Host.Start();

            Assert.Equal([HotkeyGesture.Parse(Key("F13")), HotkeyGesture.Parse(Key("F14"))], rig.Hotkeys.RegisteredGestures);
            Assert.Equal($"Turbo Skimmer – {Key("F13")}", rig.Tray.TooltipText);
            Assert.Empty(rig.MessageBoxes);
            Assert.Equal(1, rig.WarmUps);
            Assert.True(rig.Tray.Item("Enabled").Checked);
        });
    }

    [Fact]
    public void Start_HotkeyUsedByAnotherWindow_ShowsTheMessageWithTheRealHotkeyText()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16") });
        StaRunner.Run(() =>
        {
            using var other = new HotkeyService();
            other.Apply(HotkeyGesture.Parse(Key("F15")), HotkeyGesture.Parse(Key("F20")));
            using Rig rig = new(SettingsPath);

            rig.Host.Start();

            Assert.Equal(
                [$"{Key("F15")} is already used by another program, so Turbo Skimmer can't use it. Right-click the Turbo Skimmer icon in the tray and choose Settings to pick another hotkey."],
                rig.MessageBoxes);
            Assert.Equal("Turbo Skimmer – hotkey in use", rig.Tray.TooltipText);
            Assert.Contains(rig.Log.Entries, entry => entry.Message.Contains("Conflict", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void TrayEnabledItem_Disable_UnregistersClosesTheOverlaySavesAndEnableUndoesIt()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F17"), LiveHotkey = Key("F18") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            rig.Controller.Controller.Toggle();
            Assert.Equal(OverlayState.Showing, rig.Controller.Controller.State);
            var enabledItem = rig.Tray.Item("Enabled");

            enabledItem.PerformClick();

            Assert.Empty(rig.Hotkeys.RegisteredGestures);
            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Surface.IsVisible);
            Assert.False(enabledItem.Checked);
            Assert.StartsWith("Turbo Skimmer – off", rig.Tray.TooltipText, StringComparison.Ordinal);
            Assert.False(new SettingsStore(SettingsPath).Load().Settings.Enabled);

            enabledItem.PerformClick();

            Assert.Equal(2, rig.Hotkeys.RegisteredGestures.Count);
            Assert.True(enabledItem.Checked);
            Assert.True(new SettingsStore(SettingsPath).Load().Settings.Enabled);
        });
    }

    [Fact]
    public void Start_DisabledInSettings_RegistersNoHotkey()
    {
        WriteSettings(new AppSettings { Enabled = false, Hotkey = Key("F19"), LiveHotkey = Key("F20") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);

            rig.Host.Start();

            Assert.Empty(rig.Hotkeys.RegisteredGestures);
            Assert.Equal("Turbo Skimmer – off", rig.Tray.TooltipText);
        });
    }

    [Fact]
    public void Hotkeys_MainAndLive_ToggleTheOverlayAndLiveMode()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            Assert.True(rig.Hotkeys.Current!.AllOk, $"{rig.Hotkeys.Current} {string.Join("; ", rig.MessageBoxes)}");
            TestNative.SendMessage(rig.Hotkeys.Handle, Native.WmHotkey, HotkeyService.MainId, 0);

            Assert.Equal(OverlayState.Showing, rig.Controller.Controller.State);
            Assert.Matches(@"^Turbo Skimmer – Ctrl\+Shift\+Win\+F13\nLast overlay: \d+ ms$", rig.Tray.TooltipText);

            // The live hotkey closes the static overlay and starts live mode.
            TestNative.SendMessage(rig.Hotkeys.Handle, Native.WmHotkey, HotkeyService.LiveId, 0);

            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.StartsWith("Turbo Skimmer – live mode on", rig.Tray.TooltipText, StringComparison.Ordinal);
            Assert.True(rig.Tray.Item("Live mode").Checked);

            // The main hotkey stops live mode and shows no static overlay.
            TestNative.SendMessage(rig.Hotkeys.Handle, Native.WmHotkey, HotkeyService.MainId, 0);

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Surface.IsVisible);
            Assert.False(rig.Tray.Item("Live mode").Checked);
            Assert.StartsWith($"Turbo Skimmer – {Key("F13")}", rig.Tray.TooltipText, StringComparison.Ordinal);
            Assert.Empty(rig.Controller.Notifier.Messages);
        });
    }

    [Fact]
    public void TrayLiveModeItem_Click_StartsAndStopsLiveMode()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            rig.Tray.Item("Live mode").PerformClick();

            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.True(rig.Controller.Watcher.IsEscapeOnly);

            rig.Tray.Item("Live mode").PerformClick();

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
        });
    }

    [Fact]
    public void TrayEnabledItem_DisableWhileLive_StopsLiveMode()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F17"), LiveHotkey = Key("F18") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            rig.Controller.Controller.ToggleLive();

            rig.Tray.Item("Enabled").PerformClick();

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
            Assert.False(rig.Controller.Surface.IsVisible);
            Assert.False(rig.Tray.Item("Live mode").Checked);
            Assert.False(rig.Tray.Item("Live mode").Enabled);

            // Off: the Live mode item cannot start live mode.
            rig.Tray.Item("Live mode").PerformClick();
            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
        });
    }

    [Fact]
    public void Dispose_WhileLive_StopsLiveMode()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F19"), LiveHotkey = Key("F20") });
        StaRunner.Run(() =>
        {
            var rig = new Rig(SettingsPath);
            rig.Host.Start();
            rig.Controller.Controller.ToggleLive();

            rig.Dispose();

            Assert.False(rig.Controller.Controller.Live.IsRunning);
            Assert.False(rig.Controller.Surface.IsVisible);
        });
    }

    [Fact]
    public void Start_SettingsWithProblems_ShowsTheWarningsInOneBalloon()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath,
            $$"""{ "enabled": false, "hotkey": "{{Key("F13")}}", "liveHotkey": "{{Key("F14")}}", "boldRatio": 5, "dimOpacity": 0 }""");
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);

            rig.Host.Start();

            Assert.NotNull(rig.Tray.LastBalloonText);
            string all = rig.Tray.BalloonDetails ?? rig.Tray.LastBalloonText;
            Assert.Contains("bold ratio", all, StringComparison.Ordinal);
            Assert.Contains("dim strength", all, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void SettingsItem_RequestedTwice_ReusesTheWindowWithoutShowingIt()
    {
        WriteSettings(new AppSettings { Enabled = false, Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            var windows = new List<SettingsWindow>();
            rig.Host.PresentSettings = windows.Add;
            rig.Host.Start();

            rig.Tray.Item("Settings…").PerformClick();
            rig.Tray.Item("Settings…").PerformClick();

            Assert.Equal(2, windows.Count);
            Assert.Same(windows[0], windows[1]);
            Assert.False(windows[0].IsVisible);
            windows[0].Close();
            rig.Tray.Item("Settings…").PerformClick();
            Assert.NotSame(windows[0], windows[2]);
        });
    }

    [Fact]
    public void SettingsItem_WhileLive_StopsLiveModeBeforePresentingSettings()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            bool presented = false;
            rig.Host.PresentSettings = window =>
            {
                Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
                Assert.False(rig.Controller.Controller.Live.IsRunning);
                Assert.False(rig.Controller.Surface.IsVisible);
                Assert.False(rig.Tray.Item("Live mode").Checked);
                Assert.False(window.IsVisible);
                presented = true;
            };
            rig.Host.Start();
            rig.Tray.Item("Live mode").PerformClick();
            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);

            rig.Tray.Item("Settings…").PerformClick();

            Assert.True(presented);
        });
    }

    [Fact]
    public void ExitItem_Click_EndsTheApp()
    {
        WriteSettings(new AppSettings { Enabled = false, Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            rig.Tray.Item("Exit").PerformClick();

            Assert.Equal(1, rig.Shutdowns);
        });
    }

    [Fact]
    public void Dispose_Started_UnregistersTheHotkeys()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F19"), LiveHotkey = Key("F20") });
        StaRunner.Run(() =>
        {
            var rig = new Rig(SettingsPath);
            rig.Host.Start();

            rig.Dispose();

            using var other = new HotkeyService();
            Assert.True(other.Apply(HotkeyGesture.Parse(Key("F19")), HotkeyGesture.Parse(Key("F20"))).AllOk);
        });
    }

    private static string Key(string key) => $"Ctrl+Shift+Win+{key}";

    private void WriteSettings(AppSettings settings) => new SettingsStore(SettingsPath).Save(settings);

    /// <summary>The host with its parts. Create it on the test's STA thread.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(string settingsPath)
        {
            Settings = new SettingsService(new SettingsStore(settingsPath), Log, _ => { });
            Hotkeys = new HotkeyService();
            Tray = new TrayIcon(Settings, visible: false);
            Controller = new ControllerRig();
            Controller.Settings = Settings.Current;
            Host = new AppHost(Settings, Hotkeys, Controller.Controller, Tray, Log, MessageBoxes.Add, () => Shutdowns++,
                _ =>
                {
                    WarmUps++;
                    return Task.CompletedTask;
                });
        }

        public FakeLog Log { get; } = new();

        public SettingsService Settings { get; }

        public HotkeyService Hotkeys { get; }

        public TrayIcon Tray { get; }

        public ControllerRig Controller { get; }

        public AppHost Host { get; }

        public List<string> MessageBoxes { get; } = [];

        public int Shutdowns { get; private set; }

        public int WarmUps { get; private set; }

        public void Dispose() => Host.Dispose();
    }
}

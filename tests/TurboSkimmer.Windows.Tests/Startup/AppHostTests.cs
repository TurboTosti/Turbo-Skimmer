using System.IO;
using System.Windows.Controls;
using System.Windows.Documents;
using TurboSkimmer.Bolding;
using TurboSkimmer.Geometry;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Startup;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.Startup;

/// <summary>
/// The running app with a hidden tray icon, real hotkeys, a temp settings file and an overlay controller with fakes.
/// Safety (AGENTS.md): no icon or window appears, the settings file is in a temp folder, and the hotkeys are unusual
/// combinations (Ctrl+Shift+Win with F13 to F20) that every test unregisters. Another program on one test PC already
/// holds Ctrl+Shift+Win+F21 and +F22. The settings never use the default Ctrl+Alt+B.
/// The settings item tests load the SettingsWindow XAML, so the class is in <see cref="XamlCollection"/>.
/// </summary>
[Collection(XamlCollection.Name)]
public sealed class AppHostTests(ITestOutputHelper output) : IDisposable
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
    public void Hotkeys_LiveHotkeyTurnsTheSwitchOnAndOff_TheMainHotkeyFollowsTheSwitch()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            Assert.True(rig.Hotkeys.Current!.AllOk, $"{rig.Hotkeys.Current} {string.Join("; ", rig.MessageBoxes)}");

            // Switch off: the main hotkey shows one still overlay, as in 0.1.0.
            PressMain(rig);

            Assert.Equal(OverlayState.Showing, rig.Controller.Controller.State);
            Assert.Matches(@"^Turbo Skimmer – Ctrl\+Shift\+Win\+F13\nLast overlay: \d+ ms$", rig.Tray.TooltipText);

            // The live hotkey turns the switch on, saves it, closes the still overlay and starts live mode at once.
            PressLive(rig);

            AssertSwitch(rig, on: true);
            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.Equal(["hide", "capture", "ocr", "render", "show", "capture"], rig.Controller.Journal.TakeLast(6));

            // The main hotkey stops the live session. The switch stays on.
            PressMain(rig);

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Surface.IsVisible);
            AssertSwitch(rig, on: true);

            // The next main hotkey starts a live session again.
            PressMain(rig);
            Pump(() => rig.Controller.Surface.ShowsPixels);

            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.True(rig.Controller.Surface.ShowsPixels);

            // The live hotkey turns the switch off and stops the session.
            PressLive(rig);

            AssertSwitch(rig, on: false);
            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
            Assert.False(rig.Controller.Surface.IsVisible);
            Assert.StartsWith($"Turbo Skimmer – {Key("F13")}", rig.Tray.TooltipText, StringComparison.Ordinal);

            // Switch off again: the main hotkey shows a still overlay.
            PressMain(rig);

            Assert.Equal(OverlayState.Showing, rig.Controller.Controller.State);
            Assert.Empty(rig.Controller.Notifier.Messages);
        });
    }

    [Fact]
    public void Escape_InALiveSession_StopsItAndKeepsTheSwitchOn()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16"), LiveMode = true });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            PressMain(rig);
            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);

            rig.Controller.Watcher.Raise(DismissReason.Escape);

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Surface.IsVisible);
            AssertSwitch(rig, on: true);

            PressMain(rig);
            Pump(() => rig.Controller.Surface.ShowsPixels);

            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
        });
    }

    [Fact]
    public void TrayLiveModeItem_Click_TurnsTheSwitchOnAndStartsLiveModeAfterTheMenuDelay()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            rig.Tray.Item("Live mode").PerformClick();

            AssertSwitch(rig, on: true);
            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.True(rig.Controller.Watcher.IsEscapeOnly);
            // The tray menu is still on the screen during the click: the first capture waits for it to close.
            Assert.Empty(rig.Controller.Screen.Captured);

            rig.Controller.Clock.Advance(AppHost.TrayMenuCloseDelay - TimeSpan.FromMilliseconds(1));
            Assert.Empty(rig.Controller.Screen.Captured);
            rig.Controller.Clock.AdvanceMs(1);

            // The first capture and the look after the first show (T17).
            Assert.Equal(2, rig.Controller.Screen.Captured.Count);
            Assert.True(rig.Controller.Surface.ShowsPixels);

            rig.Tray.Item("Live mode").PerformClick();

            AssertSwitch(rig, on: false);
            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
            Assert.False(rig.Controller.Surface.IsVisible);
        });
    }

    [Fact]
    public void TrayLiveModeItem_ClickTwiceBeforeTheMenuDelay_NeverCaptures()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F17"), LiveHotkey = Key("F18") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            rig.Tray.Item("Live mode").PerformClick();
            rig.Tray.Item("Live mode").PerformClick();
            rig.Controller.Clock.AdvanceMs(1000);

            AssertSwitch(rig, on: false);
            Assert.Empty(rig.Controller.Screen.Captured);
            Assert.Equal(0, rig.Controller.Clock.PendingDelays);
            Assert.True(rig.Controller.Controller.Live.LoopTask.IsCompletedSuccessfully);
        });
    }

    [Fact]
    public void Start_WithTheSwitchOn_StartsNoSessionUntilTheMainHotkey()
    {
        // A restart of the app with the switch on (for example at sign-in with Start with Windows).
        WriteSettings(new AppSettings { Hotkey = Key("F19"), LiveHotkey = Key("F20"), LiveMode = true });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);

            rig.Host.Start();

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.Empty(rig.Controller.Screen.Captured);
            Assert.True(rig.Tray.Item("Live mode").Checked);
            Assert.Equal("Turbo Skimmer – live mode on", rig.Tray.TooltipText);

            PressMain(rig);

            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);
            Assert.Equal(["capture", "ocr", "render", "show", "capture"], rig.Controller.Journal);
        });
    }

    [Fact]
    public void SettingsSave_SwitchOffDuringALiveSession_StopsTheSession()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F13"), LiveHotkey = Key("F14"), LiveMode = true });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            PressMain(rig);

            rig.Settings.Save(rig.Settings.Current with { LiveMode = false });

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
            AssertSwitch(rig, on: false);
        });
    }

    [Fact]
    public void SettingsSave_SwitchOn_StartsNoSession()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F15"), LiveHotkey = Key("F16") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();

            // The settings window saves the switch while it is open: live mode starts at the next main hotkey.
            rig.Settings.Save(rig.Settings.Current with { LiveMode = true });

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            AssertSwitch(rig, on: true);
        });
    }

    /// <summary>T28: "Bold whole syllables" turned on starts a new warm-up, so the first overlay does not load the
    /// syllable patterns. Other bold changes and the switch turned off need no warm-up.</summary>
    [Fact]
    public void SettingsSave_BoldSyllablesTurnedOn_WarmsUpAgain()
    {
        WriteSettings(new AppSettings { Enabled = false, Hotkey = Key("F13"), LiveHotkey = Key("F14") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            Assert.Equal(1, rig.WarmUps);
            Assert.False(rig.WarmedUp[^1].BoldSyllables);

            rig.Settings.Save(rig.Settings.Current with { BoldRatio = 0.6 });
            Assert.Equal(1, rig.WarmUps);

            rig.Settings.Save(rig.Settings.Current with { BoldSyllables = true });
            Assert.Equal(2, rig.WarmUps);
            Assert.True(rig.WarmedUp[^1].BoldSyllables);

            rig.Settings.Save(rig.Settings.Current with { BoldSyllables = false });
            Assert.Equal(2, rig.WarmUps);
        });
    }

    /// <summary>T28: the settings window resolves "auto" with the OCR of the overlay. The rig gives the host the fake OCR
    /// of the controller, as AppHost.Create gives it the one OcrService of the overlay. When that OCR reads another
    /// language for "auto", the next overlay and the window follow it together: the "Not available" line, the preview
    /// sentence and the bold parts of the preview.</summary>
    [Fact]
    public void SettingsItem_AutoOcrLanguage_FollowsTheLanguageThatTheOverlayReads()
    {
        WriteSettings(new AppSettings
        {
            Hotkey = Key("F15"), LiveHotkey = Key("F16"), OcrLanguage = AppSettings.AutoOcrLanguage, BoldRatio = 0.5,
            BoldSyllables = true,
        });
        var english = new OcrLanguageOption("en-US", "English (United States)");
        var dutch = new OcrLanguageOption("nl-NL", "Dutch (Netherlands)");
        var german = new OcrLanguageOption("de-DE", "German (Germany)");
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            FakeOcr ocr = rig.Controller.Ocr;
            ocr.InstalledLanguages.AddRange([english, dutch, german]);
            ocr.Page = pixels => new OcrPage(pixels.Width, pixels.Height,
                [new OcrLineBox([new OcrWordBox("lettertype", new PixelRect(10, 10, 80, 12))])]) { LanguageTag = ocr.AutoLanguage?.Tag };
            var windows = new List<SettingsWindow>();
            rig.Host.PresentSettings = windows.Add;
            rig.Host.Start();

            // The OCR of the overlay reads Dutch for "auto".
            ocr.AutoLanguage = dutch;
            PressMain(rig);
            Assert.Equal("nl-NL", rig.Controller.Renderer.Pages[^1].LanguageTag);
            int queries = ocr.LanguageQueries;
            rig.Tray.Item("Settings…").PerformClick();
            Assert.True(ocr.LanguageQueries > queries, "The window did not ask the OCR of the overlay.");
            AssertSyllablePreview(windows[^1], "", SyllableLanguage.Dutch);
            windows[^1].Close();

            // The same OCR reads German for "auto" now: the next overlay and the window both follow it.
            ocr.AutoLanguage = german;
            PressMain(rig);
            Assert.Equal("de-DE", rig.Controller.Renderer.Pages[^1].LanguageTag);
            rig.Tray.Item("Settings…").PerformClick();
            AssertSyllablePreview(windows[^1], "Not available for German (Germany): the normal bold ratio is used.", SyllableLanguage.None);
            windows[^1].Close();

            // And English again.
            ocr.AutoLanguage = english;
            rig.Tray.Item("Settings…").PerformClick();
            AssertSyllablePreview(windows[^1], "", SyllableLanguage.English);
            windows[^1].Close();
            Assert.All(ocr.Languages, language => Assert.Equal(AppSettings.AutoOcrLanguage, language));
        });
    }

    [Fact]
    public void TrayEnabledItem_DisableWhileLive_StopsLiveModeAndKeepsTheSwitch()
    {
        WriteSettings(new AppSettings { Hotkey = Key("F17"), LiveHotkey = Key("F18") });
        StaRunner.Run(() =>
        {
            using Rig rig = new(SettingsPath);
            rig.Host.Start();
            PressLive(rig);
            Assert.Equal(OverlayState.Live, rig.Controller.Controller.State);

            rig.Tray.Item("Enabled").PerformClick();

            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.False(rig.Controller.Controller.Live.IsRunning);
            Assert.False(rig.Controller.Surface.IsVisible);
            Assert.False(rig.Tray.Item("Live mode").Enabled);
            Assert.StartsWith("Turbo Skimmer – off", rig.Tray.TooltipText, StringComparison.Ordinal);

            // Off: the Live mode item cannot change the switch.
            rig.Tray.Item("Live mode").PerformClick();
            Assert.Equal(OverlayState.Idle, rig.Controller.Controller.State);
            Assert.True(rig.Settings.Current.LiveMode);

            // On again: the switch is still on, and no session starts by itself.
            rig.Tray.Item("Enabled").PerformClick();
            AssertSwitch(rig, on: true);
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
            rig.Controller.Controller.StartLive();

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
                // The session stops, but the switch stays on (T17).
                Assert.True(rig.Tray.Item("Live mode").Checked);
                Assert.False(window.IsVisible);
                presented = true;
            };
            rig.Host.Start();
            rig.Tray.Item("Live mode").PerformClick();
            rig.Controller.Clock.Advance(AppHost.TrayMenuCloseDelay);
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

    private static void PressMain(Rig rig) => TestNative.SendMessage(rig.Hotkeys.Handle, Native.WmHotkey, HotkeyService.MainId, 0);

    private static void PressLive(Rig rig) => TestNative.SendMessage(rig.Hotkeys.Handle, Native.WmHotkey, HotkeyService.LiveId, 0);

    /// <summary>Runs posted work until <paramref name="done"/> is true. The tray menu puts a WinForms synchronization
    /// context on the test thread, so an await that does not end at once (the stopped session that a new session
    /// waits for) continues through the message queue, as in the app.</summary>
    private static void Pump(Func<bool> done)
    {
        for (int round = 0; round < 20 && !done(); round++)
        {
            DispatcherThread.DoEvents();
        }

        Assert.True(done(), "The posted work did not run.");
    }

    /// <summary>The live mode switch is <paramref name="on"/> in memory, in the settings file, in the tray check mark
    /// and in the tooltip.</summary>
    private void AssertSwitch(Rig rig, bool on)
    {
        Assert.Equal(on, rig.Settings.Current.LiveMode);
        Assert.Equal(on, new SettingsStore(SettingsPath).Load().Settings.LiveMode);
        Assert.Equal(on, rig.Tray.Item("Live mode").Checked);
        Assert.Equal(on, rig.Tray.TooltipText.StartsWith("Turbo Skimmer – live mode on", StringComparison.Ordinal));
    }

    /// <summary>The window shows <paramref name="note"/> below the syllable hint, and its preview has the sentence and
    /// the bold parts of <paramref name="rules"/> at the bold ratio 0.5 with the box checked. Three runs per word: lead,
    /// bold part, rest.</summary>
    private void AssertSyllablePreview(SettingsWindow window, string note, SyllableLanguage rules)
    {
        Assert.False(window.IsVisible);
        Run[] runs = [.. ((TextBlock)window.FindName("Preview")).Inlines.OfType<Run>()];
        string sentence = rules == SyllableLanguage.Dutch ? SettingsWindow.DutchPreviewText : SettingsWindow.PreviewText;
        output.WriteLine($"Rules {rules}: note \"{note}\".");
        Assert.True(((CheckBox)window.FindName("BoldSyllables")).IsChecked);
        Assert.Equal(note, ((TextBlock)window.FindName("SyllableNote")).Text);
        Assert.Equal(sentence + " ", string.Concat(runs.Select(run => run.Text)));
        Assert.Equal(sentence.Split(' ').Select(word => BoldSplitter.Split(word, 0.5, rules).Bold),
            runs.Where((_, index) => index % 3 == 1).Select(run => run.Text));
    }

    private void WriteSettings(AppSettings settings) => new SettingsStore(SettingsPath).Save(settings);

    /// <summary>The host with its parts. Create it on the test's STA thread.</summary>
    private sealed class Rig : IDisposable
    {
        public Rig(string settingsPath)
        {
            Settings = new SettingsService(new SettingsStore(settingsPath), Log, _ => { });
            Hotkeys = new HotkeyService();
            Tray = new TrayIcon(Settings, visible: false);
            Controller = new ControllerRig { SettingsSource = () => Settings.Current };
            // As in AppHost.Create, the settings window gets the OCR of the overlay.
            Host = new AppHost(Settings, Hotkeys, Controller.Controller, Tray, Log, MessageBoxes.Add, () => Shutdowns++,
                settings =>
                {
                    WarmedUp.Add(settings);
                    return Task.CompletedTask;
                }, Controller.Ocr);
        }

        public FakeLog Log { get; } = new();

        public SettingsService Settings { get; }

        public HotkeyService Hotkeys { get; }

        public TrayIcon Tray { get; }

        public ControllerRig Controller { get; }

        public AppHost Host { get; }

        public List<string> MessageBoxes { get; } = [];

        public int Shutdowns { get; private set; }

        public int WarmUps => WarmedUp.Count;

        /// <summary>The settings of each warm-up.</summary>
        public List<AppSettings> WarmedUp { get; } = [];

        public void Dispose() => Host.Dispose();
    }
}

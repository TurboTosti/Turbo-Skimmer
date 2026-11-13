using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.Tray;

/// <summary>The tray icon, always hidden (visible false): nothing appears in the notification area.</summary>
public sealed class TrayIconTests
{
    [Fact]
    public void Menu_Always_HasEnabledLiveModeSettingsSeparatorExit()
    {
        string[] items = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            return tray.MenuItems.Cast<Forms.ToolStripItem>()
                .Select(item => item is Forms.ToolStripSeparator ? "-" : item.Text ?? string.Empty).ToArray();
        });

        Assert.Equal(["Enabled", "Live mode", "Settings…", "-", "Exit"], items);
    }

    [Fact]
    public void Update_State_SetsTheTooltipAndTheCheckMark()
    {
        (string tooltip, bool isChecked) = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.Update(new TrayState(false, "Ctrl+Alt+B", false, 512));
            return (tray.TooltipText, tray.Item("Enabled").Checked);
        });

        Assert.Equal("Turbo Skimmer – off\nLast overlay: 512 ms", tooltip);
        Assert.False(isChecked);
    }

    [Fact]
    public void Update_LiveMode_ChecksTheLiveItemAndShowsItInTheTooltip()
    {
        (string tooltip, bool liveChecked, bool liveEnabled, bool afterStop) = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.Update(new TrayState(true, "Ctrl+Alt+B", false, 640, LiveMode: true));
            (string, bool, bool) live = (tray.TooltipText, tray.Item("Live mode").Checked, tray.Item("Live mode").Enabled);
            tray.Update(new TrayState(true, "Ctrl+Alt+B", false, 640, LiveMode: false));
            return (live.Item1, live.Item2, live.Item3, tray.Item("Live mode").Checked);
        });

        Assert.Equal("Turbo Skimmer – live mode on\nLast overlay: 640 ms", tooltip);
        Assert.True(liveChecked);
        Assert.True(liveEnabled);
        Assert.False(afterStop);
    }

    [Fact]
    public void Update_Disabled_GreysOutTheLiveItem()
    {
        bool enabled = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.Update(new TrayState(false, "Ctrl+Alt+B", false, null));
            return tray.Item("Live mode").Enabled;
        });

        Assert.False(enabled);
    }

    [Fact]
    public void Notify_LongMessage_KeepsTheWholeTextForTheClick()
    {
        string message = string.Join(' ', Enumerable.Repeat("Windows has no text recognition for this language.", 8));

        (string? balloon, string? details) = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.Notify(message, NoticeKind.Warning);
            return (tray.LastBalloonText, tray.BalloonDetails);
        });

        Assert.NotNull(balloon);
        Assert.EndsWith(TrayText.DetailsHint, balloon, StringComparison.Ordinal);
        Assert.Equal(message, details);
    }

    [Fact]
    public void Events_LiveModeSettingsAndExitItems_RaiseTheirEvents()
    {
        List<string> raised = StaRunner.Run(() =>
        {
            var events = new List<string>();
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.LiveModeRequested += (_, _) => events.Add("live");
            tray.SettingsRequested += (_, _) => events.Add("settings");
            tray.ExitRequested += (_, _) => events.Add("exit");
            tray.Item("Live mode").PerformClick();
            tray.Item("Settings…").PerformClick();
            tray.Item("Exit").PerformClick();
            return events;
        });

        Assert.Equal(["live", "settings", "exit"], raised);
    }

    /// <summary>A service that never writes: the tests here do not click Enabled.</summary>
    private static SettingsService Settings() =>
        new(new SettingsStore(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TurboSkimmer.Windows.Tests", Guid.NewGuid().ToString("N"), "settings.json")), new FakeLog());
}

using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.Tray;

/// <summary>The tray icon, always hidden (visible false): nothing appears in the notification area.</summary>
public sealed class TrayIconTests
{
    [Fact]
    public void Menu_Always_HasEnabledSettingsSeparatorExit()
    {
        string[] items = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            return tray.MenuItems.Cast<Forms.ToolStripItem>()
                .Select(item => item is Forms.ToolStripSeparator ? "-" : item.Text ?? string.Empty).ToArray();
        });

        Assert.Equal(["Enabled", "Settings…", "-", "Exit"], items);
    }

    [Fact]
    public void Update_State_SetsTheTooltipAndTheCheckMark()
    {
        (string tooltip, bool isChecked) = StaRunner.Run(() =>
        {
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.Update(new TrayState(false, "Ctrl+Alt+B", false, 512));
            return (tray.TooltipText, ((Forms.ToolStripMenuItem)tray.MenuItems[0]).Checked);
        });

        Assert.Equal("Turbo Skimmer – off\nLast overlay: 512 ms", tooltip);
        Assert.False(isChecked);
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
    public void Events_SettingsAndExitItems_RaiseTheirEvents()
    {
        List<string> raised = StaRunner.Run(() =>
        {
            var events = new List<string>();
            using var tray = new TrayIcon(Settings(), visible: false);
            tray.SettingsRequested += (_, _) => events.Add("settings");
            tray.ExitRequested += (_, _) => events.Add("exit");
            tray.MenuItems[1].PerformClick();
            tray.MenuItems[3].PerformClick();
            return events;
        });

        Assert.Equal(["settings", "exit"], raised);
    }

    /// <summary>A service that never writes: the tests here do not click Enabled.</summary>
    private static SettingsService Settings() =>
        new(new SettingsStore(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TurboSkimmer.Windows.Tests", Guid.NewGuid().ToString("N"), "settings.json")), new FakeLog());
}

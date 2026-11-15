using TurboSkimmer.Tray;

namespace TurboSkimmer.Windows.Tests.Tray;

/// <summary>The tooltip and balloon texts of the tray icon.</summary>
public sealed class TrayTextTests
{
    [Theory]
    [InlineData(true, "Ctrl+Alt+B", false, null, "Turbo Skimmer – Ctrl+Alt+B")]
    [InlineData(true, "Win+F2", false, null, "Turbo Skimmer – Win+F2")]
    [InlineData(false, "Ctrl+Alt+B", false, null, "Turbo Skimmer – off")]
    [InlineData(false, "Ctrl+Alt+B", true, null, "Turbo Skimmer – off")]
    [InlineData(true, "Ctrl+Alt+B", true, null, "Turbo Skimmer – hotkey in use")]
    [InlineData(true, "Ctrl+Alt+B", false, 640.4, "Turbo Skimmer – Ctrl+Alt+B\nLast overlay: 640 ms")]
    [InlineData(false, "Ctrl+Alt+B", false, 1234.6, "Turbo Skimmer – off\nLast overlay: 1235 ms")]
    public void Tooltip_State_GivesTheText(bool enabled, string hotkey, bool inUse, double? lastMs, string expected)
    {
        Assert.Equal(expected, TrayText.Tooltip(new TrayState(enabled, hotkey, inUse, lastMs)));
    }

    [Theory]
    [InlineData(true, false, null, "Turbo Skimmer – live mode on")]
    [InlineData(true, false, 512.0, "Turbo Skimmer – live mode on\nLast overlay: 512 ms")]
    [InlineData(false, false, null, "Turbo Skimmer – off")]
    [InlineData(false, true, null, "Turbo Skimmer – off")]
    public void Tooltip_LiveMode_SaysLiveModeOn(bool enabled, bool inUse, double? lastMs, string expected)
    {
        Assert.Equal(expected, TrayText.Tooltip(new TrayState(enabled, "Ctrl+Alt+B", inUse, lastMs, LiveMode: true)));
    }

    /// <summary>T19: the switch stays on, also after a restart. If another program holds the overlay hotkey, the
    /// tooltip must say so, as the README entry "The hotkey is in use" tells the user.</summary>
    [Theory]
    [InlineData(null, "Turbo Skimmer – hotkey in use")]
    [InlineData(512.0, "Turbo Skimmer – hotkey in use\nLast overlay: 512 ms")]
    public void Tooltip_LiveModeOnAndHotkeyInUse_SaysHotkeyInUse(double? lastMs, string expected)
    {
        Assert.Equal(expected, TrayText.Tooltip(new TrayState(true, "Ctrl+Alt+B", true, lastMs, LiveMode: true)));
    }

    [Fact]
    public void Tooltip_LongestHotkey_FitsTheWindowsLimit()
    {
        string text = TrayText.Tooltip(new TrayState(true, "Ctrl+Alt+Shift+Win+PageDown", false, 99999));

        Assert.True(text.Length <= TrayText.MaxTooltipLength);
    }

    [Fact]
    public void Balloon_ShortText_IsUnchanged()
    {
        Assert.Equal("Turbo Skimmer found no text to redraw on the screen.", TrayText.Balloon("Turbo Skimmer found no text to redraw on the screen.", out bool cut));
        Assert.False(cut);
    }

    [Fact]
    public void Balloon_LongText_IsCutAfterAWholeSentenceWithAHint()
    {
        string text = string.Join(' ', Enumerable.Range(1, 20).Select(i => $"This is sentence number {i}."));

        string balloon = TrayText.Balloon(text, out bool cut);

        Assert.True(cut);
        Assert.True(balloon.Length <= TrayText.MaxBalloonLength, $"{balloon.Length} characters");
        Assert.EndsWith("." + TrayText.DetailsHint, balloon, StringComparison.Ordinal);
        Assert.StartsWith("This is sentence number 1. This is sentence number 2.", balloon, StringComparison.Ordinal);
    }

    [Fact]
    public void Balloon_LongTextWithoutSentences_IsCutWithAnEllipsis()
    {
        string balloon = TrayText.Balloon(new string('a', 400), out bool cut);

        Assert.True(cut);
        Assert.Equal(TrayText.MaxBalloonLength, balloon.Length);
        Assert.EndsWith("…" + TrayText.DetailsHint, balloon, StringComparison.Ordinal);
    }
}

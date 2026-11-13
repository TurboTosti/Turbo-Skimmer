using TurboSkimmer.Hotkeys;

namespace TurboSkimmer.Windows.Tests.Hotkeys;

/// <summary>The plain-English hotkey messages (R14).</summary>
public sealed class HotkeyMessagesTests
{
    private static readonly HotkeyGesture Main = HotkeyGesture.Parse("Ctrl+Alt+B");
    private static readonly HotkeyGesture Live = HotkeyGesture.Parse("Ctrl+Alt+Shift+B");

    [Fact]
    public void Problem_BothOk_IsNull()
    {
        Assert.Null(HotkeyMessages.Problem(Result(HotkeyStatus.Ok, HotkeyStatus.Ok)));
    }

    [Fact]
    public void Problem_MainConflict_IsTheMessageWithTheRealHotkeyText()
    {
        Assert.Equal(
            "Ctrl+Alt+B is already used by another program, so Turbo Skimmer can't use it. Right-click the Turbo " +
            "Skimmer icon in the tray and choose Settings to pick another hotkey.",
            HotkeyMessages.Problem(Result(HotkeyStatus.Conflict, HotkeyStatus.Ok)));
    }

    [Fact]
    public void Problem_OtherHotkey_UsesItsText()
    {
        var result = new HotkeyApplyResult(
            new HotkeyRegistration(HotkeyGesture.Parse("Win+E"), HotkeyStatus.Conflict, 1409),
            new HotkeyRegistration(Live, HotkeyStatus.Ok, 0));

        Assert.StartsWith("Win+E is already used by another program", HotkeyMessages.Problem(result), StringComparison.Ordinal);
    }

    [Fact]
    public void Problem_LiveConflict_NamesLiveMode()
    {
        Assert.Equal(
            "Ctrl+Alt+Shift+B is already used by another program, so Turbo Skimmer can't use it for live mode. " +
            "Right-click the Turbo Skimmer icon in the tray and choose Settings to pick another hotkey.",
            HotkeyMessages.Problem(Result(HotkeyStatus.Ok, HotkeyStatus.Conflict)));
    }

    [Fact]
    public void Problem_BothConflict_IsOneSentenceForBoth()
    {
        Assert.Equal(
            "Ctrl+Alt+B and Ctrl+Alt+Shift+B (live mode) are already used by another program, so Turbo Skimmer can't " +
            "use them. Right-click the Turbo Skimmer icon in the tray and choose Settings to pick another hotkey.",
            HotkeyMessages.Problem(Result(HotkeyStatus.Conflict, HotkeyStatus.Conflict)));
    }

    [Fact]
    public void Problem_Failed_GivesTheErrorCode()
    {
        Assert.Equal(
            "Windows did not let Turbo Skimmer use Ctrl+Alt+B (error 5). Right-click the Turbo Skimmer icon in the " +
            "tray and choose Settings to pick another hotkey.",
            HotkeyMessages.Problem(Result(HotkeyStatus.Failed, HotkeyStatus.Ok)));
    }

    private static HotkeyApplyResult Result(HotkeyStatus main, HotkeyStatus live) => new(
        new HotkeyRegistration(Main, main, Code(main)),
        new HotkeyRegistration(Live, live, Code(live)));

    private static int Code(HotkeyStatus status) => status switch
    {
        HotkeyStatus.Conflict => 1409,
        HotkeyStatus.Failed => 5,
        _ => 0,
    };
}

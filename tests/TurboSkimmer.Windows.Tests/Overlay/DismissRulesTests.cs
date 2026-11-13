using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;
using TurboSkimmer.Overlay;

namespace TurboSkimmer.Windows.Tests.Overlay;

/// <summary>The close rules of the overlay (R8, R9, D4). Pure: no hooks.</summary>
public sealed class DismissRulesTests
{
    private const int VkB = 0x42;
    private const int VkA = 0x41;
    private const int VkTab = 0x09;
    private const int VkLeft = 0x25;
    private const int VkF4 = 0x73;
    private const int VkSpace = 0x20;

    private static readonly HotkeyGesture[] Hotkeys =
    [
        HotkeyGesture.Parse("Ctrl+Alt+B"),
        HotkeyGesture.Parse("Ctrl+Alt+Shift+B"),
    ];

    public static TheoryData<int, bool, HotkeyModifiers, int> KeyCases() => new()
    {
        // Esc closes the overlay and is swallowed.
        { DismissRules.VkEscape, true, HotkeyModifiers.None, (int)DismissAction.DismissAndSwallow },
        { DismissRules.VkEscape, true, HotkeyModifiers.Shift, (int)DismissAction.DismissAndSwallow },
        // Windows shortcuts with Esc still reach Windows (Ctrl+Shift+Esc, Alt+Esc, Ctrl+Esc).
        { DismissRules.VkEscape, true, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, (int)DismissAction.Dismiss },
        { DismissRules.VkEscape, true, HotkeyModifiers.Alt, (int)DismissAction.Dismiss },
        { DismissRules.VkEscape, true, HotkeyModifiers.Ctrl, (int)DismissAction.Dismiss },
        // Key ups never close the overlay.
        { DismissRules.VkEscape, false, HotkeyModifiers.None, (int)DismissAction.None },
        { VkA, false, HotkeyModifiers.None, (int)DismissAction.None },
        // Modifier keys alone do nothing, also the left and right variants.
        { 0x10, true, HotkeyModifiers.None, (int)DismissAction.None },
        { 0x11, true, HotkeyModifiers.Alt, (int)DismissAction.None },
        { 0x12, true, HotkeyModifiers.Ctrl, (int)DismissAction.None },
        { 0xA0, true, HotkeyModifiers.None, (int)DismissAction.None },
        { 0xA3, true, HotkeyModifiers.None, (int)DismissAction.None },
        { 0xA5, true, HotkeyModifiers.None, (int)DismissAction.None },
        { 0x5B, true, HotkeyModifiers.None, (int)DismissAction.None },
        { 0x5C, true, HotkeyModifiers.None, (int)DismissAction.None },
        // A registered hotkey: WM_HOTKEY handles it.
        { VkB, true, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, (int)DismissAction.None },
        { VkB, true, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, (int)DismissAction.None },
        // The hotkey key with other modifiers is a normal key.
        { VkB, true, HotkeyModifiers.Ctrl, (int)DismissAction.Dismiss },
        { VkB, true, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win, (int)DismissAction.Dismiss },
        { VkB, true, HotkeyModifiers.None, (int)DismissAction.Dismiss },
        // Other keys close the overlay and pass through: typing, arrows, Alt+Tab, Alt+F4.
        { VkA, true, HotkeyModifiers.None, (int)DismissAction.Dismiss },
        { VkSpace, true, HotkeyModifiers.None, (int)DismissAction.Dismiss },
        { VkLeft, true, HotkeyModifiers.None, (int)DismissAction.Dismiss },
        { VkTab, true, HotkeyModifiers.Alt, (int)DismissAction.Dismiss },
        { VkF4, true, HotkeyModifiers.Alt, (int)DismissAction.Dismiss },
    };

    [Theory]
    [MemberData(nameof(KeyCases))]
    public void ForKey_Table_GivesTheAction(int virtualKey, bool isKeyDown, HotkeyModifiers held, int expected)
    {
        Assert.Equal((DismissAction)expected, DismissRules.ForKey(virtualKey, isKeyDown, held, Hotkeys));
    }

    [Fact]
    public void ForKey_HotkeyNotRegistered_ClosesTheOverlay()
    {
        // While the hotkeys are suspended or taken by another program, Ctrl+Alt+B is an ordinary key.
        Assert.Equal(DismissAction.Dismiss, DismissRules.ForKey(VkB, true, HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, []));
    }

    [Theory]
    [InlineData(Native.WmLButtonDown, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmRButtonDown, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmMButtonDown, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmXButtonDown, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmMouseWheel, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmMouseHWheel, (int)DismissAction.Dismiss)]
    [InlineData(Native.WmMouseMove, (int)DismissAction.None)]
    [InlineData(Native.WmLButtonUp, (int)DismissAction.None)]
    [InlineData(Native.WmRButtonUp, (int)DismissAction.None)]
    [InlineData(Native.WmMButtonUp, (int)DismissAction.None)]
    [InlineData(Native.WmXButtonUp, (int)DismissAction.None)]
    public void ForMouse_Table_ButtonsDownAndWheelsCloseButNeverSwallow(int message, int expected)
    {
        Assert.Equal((DismissAction)expected, DismissRules.ForMouse(message));
    }

    [Theory]
    [InlineData(0x10, true)]
    [InlineData(0x11, true)]
    [InlineData(0x12, true)]
    [InlineData(0xA4, true)]
    [InlineData(0x5B, true)]
    [InlineData(0x14, false)] // Caps Lock
    [InlineData(0x1B, false)] // Esc
    [InlineData(0x42, false)]
    public void IsModifierKey_Table(int virtualKey, bool expected)
    {
        Assert.Equal(expected, DismissRules.IsModifierKey(virtualKey));
    }
}

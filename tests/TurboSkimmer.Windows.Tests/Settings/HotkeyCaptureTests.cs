using System.Windows.Input;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Windows.Tests.Settings;

public sealed class HotkeyCaptureTests
{
    [Theory]
    [InlineData(Key.B, ModifierKeys.Control | ModifierKeys.Alt, "Ctrl+Alt+B")]
    [InlineData(Key.F24, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift, "Ctrl+Alt+Shift+F24")]
    [InlineData(Key.D7, ModifierKeys.Windows, "Win+7")]
    [InlineData(Key.PageUp, ModifierKeys.Alt, "Alt+PageUp")]
    [InlineData(Key.Left, ModifierKeys.Control, "Ctrl+Left")]
    [InlineData(Key.Space, ModifierKeys.Control | ModifierKeys.Windows, "Ctrl+Win+Space")]
    public void TryCreate_SupportedCombination_ReturnsCanonicalText(Key key, ModifierKeys modifiers, string expected)
    {
        Assert.True(HotkeyCapture.TryCreate(key, modifiers, out HotkeyGesture gesture, out string error), error);
        Assert.Equal(expected, gesture.ToString());
        Assert.Empty(error);
    }

    [Theory]
    [InlineData(Key.B, ModifierKeys.None)]
    [InlineData(Key.B, ModifierKeys.Shift)]
    [InlineData(Key.LeftCtrl, ModifierKeys.Control)]
    [InlineData(Key.System, ModifierKeys.Alt)]
    [InlineData(Key.ImeProcessed, ModifierKeys.Control)]
    [InlineData(Key.None, ModifierKeys.Control)]
    [InlineData(Key.Tab, ModifierKeys.Control)]
    [InlineData(Key.Escape, ModifierKeys.Control)]
    [InlineData(Key.OemPlus, ModifierKeys.Control)]
    [InlineData((Key)9999, ModifierKeys.Control)]
    [InlineData(Key.B, (ModifierKeys)32)]
    public void TryCreate_UnsupportedCombination_ReturnsError(Key key, ModifierKeys modifiers)
    {
        Assert.False(HotkeyCapture.TryCreate(key, modifiers, out _, out string error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

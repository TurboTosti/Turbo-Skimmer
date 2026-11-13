using TurboSkimmer.Hotkeys;

namespace TurboSkimmer.Core.Tests.Hotkeys;

public sealed class HotkeyGestureTests
{
    [Theory]
    [InlineData("Ctrl+Alt+B", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x42, "Ctrl+Alt+B")]
    [InlineData("ctrl+alt+b", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x42, "Ctrl+Alt+B")]
    [InlineData("  Ctrl + Alt + B  ", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x42, "Ctrl+Alt+B")]
    [InlineData("B+Alt+Ctrl", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x42, "Ctrl+Alt+B")]
    [InlineData("Ctrl+Alt+Shift+B", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0x42, "Ctrl+Alt+Shift+B")]
    [InlineData("Control+Shift+F12", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x7B, "Ctrl+Shift+F12")]
    [InlineData("Windows+Space", HotkeyModifiers.Win, 0x20, "Win+Space")]
    [InlineData("Win+Shift+Alt+Ctrl+PageDown", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win, 0x22, "Ctrl+Alt+Shift+Win+PageDown")]
    [InlineData("alt + page up", HotkeyModifiers.Alt, 0x21, "Alt+PageUp")]
    [InlineData("Ctrl+Alt+Shift+F23", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift, 0x86, "Ctrl+Alt+Shift+F23")]
    [InlineData("Win+0", HotkeyModifiers.Win, 0x30, "Win+0")]
    [InlineData("Alt+9", HotkeyModifiers.Alt, 0x39, "Alt+9")]
    [InlineData("Ctrl+Pause", HotkeyModifiers.Ctrl, 0x13, "Ctrl+Pause")]
    [InlineData("CTRL+ALT+DELETE", HotkeyModifiers.Ctrl | HotkeyModifiers.Alt, 0x2E, "Ctrl+Alt+Delete")]
    public void TryParse_ValidText_GivesGestureAndCanonicalText(string text, HotkeyModifiers modifiers, int key, string canonical)
    {
        bool ok = HotkeyGesture.TryParse(text, out HotkeyGesture gesture, out string error);

        Assert.True(ok, error);
        Assert.Equal(string.Empty, error);
        Assert.Equal(new HotkeyGesture(modifiers, key), gesture);
        Assert.Equal(canonical, gesture.ToString());
        Assert.True(gesture.IsValid);
    }

    [Theory]
    [InlineData("A", 0x41)]
    [InlineData("Z", 0x5A)]
    [InlineData("0", 0x30)]
    [InlineData("9", 0x39)]
    [InlineData("F1", 0x70)]
    [InlineData("F24", 0x87)]
    [InlineData("Space", 0x20)]
    [InlineData("Insert", 0x2D)]
    [InlineData("Delete", 0x2E)]
    [InlineData("Home", 0x24)]
    [InlineData("End", 0x23)]
    [InlineData("PageUp", 0x21)]
    [InlineData("PageDown", 0x22)]
    [InlineData("Pause", 0x13)]
    [InlineData("Left", 0x25)]
    [InlineData("Up", 0x26)]
    [InlineData("Right", 0x27)]
    [InlineData("Down", 0x28)]
    public void TryParse_EachKey_GivesItsWin32VirtualKey(string key, int virtualKey)
    {
        Assert.True(HotkeyGesture.TryParse("Ctrl+" + key, out HotkeyGesture gesture, out _));
        Assert.Equal(virtualKey, gesture.VirtualKey);
    }

    [Fact]
    public void KeyNames_AllKeys_RoundTripThroughToStringWithEveryModifierSet()
    {
        HotkeyModifiers[] sets =
        [
            HotkeyModifiers.Ctrl,
            HotkeyModifiers.Alt | HotkeyModifiers.Shift,
            HotkeyModifiers.Win,
            HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Shift | HotkeyModifiers.Win,
        ];

        Assert.Equal(26 + 10 + 24 + 12, HotkeyGesture.KeyNames.Count);
        foreach (string name in HotkeyGesture.KeyNames)
        {
            foreach (HotkeyModifiers modifiers in sets)
            {
                HotkeyGesture gesture = HotkeyGesture.Parse(new HotkeyGesture(modifiers, HotkeyGesture.Parse("Ctrl+" + name).VirtualKey).ToString());
                Assert.Equal(modifiers, gesture.Modifiers);
                Assert.EndsWith("+" + name, gesture.ToString(), StringComparison.Ordinal);
            }
        }
    }

    [Theory]
    [InlineData("Shift+B", "Ctrl, Alt or Win")]
    [InlineData("B", "Ctrl, Alt or Win")]
    [InlineData("Ctrl+Alt", "one main key")]
    [InlineData("Shift", "one main key")]
    [InlineData("Ctrl+Ctrl+B", "Ctrl is in the shortcut twice")]
    [InlineData("Ctrl+Control+B", "Ctrl is in the shortcut twice")]
    [InlineData("Win+Windows+B", "Win is in the shortcut twice")]
    [InlineData("Ctrl+B+b", "B is in the shortcut twice")]
    [InlineData("Ctrl+B+C", "only one main key")]
    [InlineData("", "Type a shortcut")]
    [InlineData("   ", "Type a shortcut")]
    [InlineData("Ctrl++B", "empty part")]
    [InlineData("Ctrl+Alt+", "empty part")]
    [InlineData("Ctrl+Alt+F25", "\"F25\" is not a key")]
    [InlineData("Ctrl+Alt+Esc", "\"Esc\" is not a key")]
    [InlineData("Ctrl+Alt+ß", "is not a key")]
    [InlineData("Ctrl-Alt-B", "is not a key")]
    public void TryParse_InvalidText_FailsWithPlainEnglishSentence(string text, string expectedPart)
    {
        bool ok = HotkeyGesture.TryParse(text, out HotkeyGesture gesture, out string error);

        Assert.False(ok);
        Assert.Equal(default, gesture);
        Assert.Contains(expectedPart, error, StringComparison.Ordinal);
        AssertSentence(error);
    }

    [Fact]
    public void TryParse_Null_Fails()
    {
        Assert.False(HotkeyGesture.TryParse(null, out _, out string error));
        AssertSentence(error);
    }

    [Fact]
    public void Parse_InvalidText_ThrowsFormatExceptionWithTheSentence()
    {
        FormatException ex = Assert.Throws<FormatException>(() => HotkeyGesture.Parse("Shift+B"));

        Assert.Contains("Ctrl, Alt or Win", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HotkeyModifiers.Shift, 0x42, false)]
    [InlineData(HotkeyModifiers.None, 0x42, false)]
    [InlineData(HotkeyModifiers.Ctrl, 0x0D, false)]
    [InlineData(HotkeyModifiers.Alt, 0x42, true)]
    public void IsValid_Gesture_NeedsKnownKeyAndMainModifier(HotkeyModifiers modifiers, int key, bool expected)
    {
        Assert.Equal(expected, new HotkeyGesture(modifiers, key).IsValid);
    }

    [Fact]
    public void ToString_UnknownKey_ShowsHexCode()
    {
        Assert.Equal("Ctrl+0x0D", new HotkeyGesture(HotkeyModifiers.Ctrl, 0x0D).ToString());
    }

    [Fact]
    public void Modifiers_Values_AreTheWin32ModFlags()
    {
        Assert.Equal(0x0001, (int)HotkeyModifiers.Alt);
        Assert.Equal(0x0002, (int)HotkeyModifiers.Ctrl);
        Assert.Equal(0x0004, (int)HotkeyModifiers.Shift);
        Assert.Equal(0x0008, (int)HotkeyModifiers.Win);
    }

    [Fact]
    public void Equality_AliasAndCase_GiveEqualGestures()
    {
        Assert.Equal(HotkeyGesture.Parse("Ctrl+Alt+B"), HotkeyGesture.Parse("control + ALT + b"));
        Assert.NotEqual(HotkeyGesture.Parse("Ctrl+Alt+B"), HotkeyGesture.Parse("Ctrl+Alt+Shift+B"));
    }

    private static void AssertSentence(string text)
    {
        Assert.False(string.IsNullOrWhiteSpace(text));
        Assert.True(char.IsUpper(text[0]) || text[0] == '"', $"'{text}' does not start like a sentence.");
        Assert.EndsWith(".", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", text, StringComparison.Ordinal);
    }
}

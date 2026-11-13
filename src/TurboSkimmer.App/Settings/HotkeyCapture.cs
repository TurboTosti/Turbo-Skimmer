using System.Windows.Input;
using TurboSkimmer.Hotkeys;

namespace TurboSkimmer.Settings;

/// <summary>Converts event data without reading keyboard state or registering a hotkey.</summary>
internal static class HotkeyCapture
{
    public static bool TryCreate(Key key, ModifierKeys modifiers, out HotkeyGesture gesture, out string error)
    {
        gesture = default;
        if (!Enum.IsDefined(key) || key is Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed ||
            (modifiers & ~(ModifierKeys.Alt | ModifierKeys.Control | ModifierKeys.Shift | ModifierKeys.Windows)) != 0)
        {
            error = "Press a letter, digit, function key or navigation key with Ctrl, Alt or Win.";
            return false;
        }

        // WPF modifier flags differ from the Win32 flags.
        var flags = HotkeyModifiers.None;
        if (modifiers.HasFlag(ModifierKeys.Control)) flags |= HotkeyModifiers.Ctrl;
        if (modifiers.HasFlag(ModifierKeys.Alt)) flags |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(ModifierKeys.Shift)) flags |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(ModifierKeys.Windows)) flags |= HotkeyModifiers.Win;
        var candidate = new HotkeyGesture(flags, KeyInterop.VirtualKeyFromKey(key));
        return HotkeyGesture.TryParse(candidate.ToString(), out gesture, out error);
    }
}

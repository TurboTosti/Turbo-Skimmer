using TurboSkimmer.Hotkeys;
using TurboSkimmer.Interop;

namespace TurboSkimmer.Overlay;

/// <summary>What an input event does to the visible overlay (D4).</summary>
internal enum DismissAction
{
    /// <summary>The overlay stays. The event goes on to the app below.</summary>
    None,

    /// <summary>The overlay closes. The event goes on to the app below (a click, a scroll, typing).</summary>
    Dismiss,

    /// <summary>The overlay closes. The event does not reach any app (Esc).</summary>
    DismissAndSwallow,
}

/// <summary>
/// The close rules of the overlay for keys and mouse events (R8, R9, D4). Pure: the hooks of
/// <see cref="DismissWatcher"/> ask these rules what to do.
/// </summary>
internal static class DismissRules
{
    /// <summary>VK_ESCAPE.</summary>
    public const int VkEscape = 0x1B;

    /// <summary>The modifier keys: Shift, Ctrl, Alt (VK_MENU) and Win, also the left and right variants.</summary>
    private static readonly HashSet<int> ModifierKeys =
    [
        0x10, 0x11, 0x12, // VK_SHIFT, VK_CONTROL, VK_MENU
        0xA0, 0xA1,       // VK_LSHIFT, VK_RSHIFT
        0xA2, 0xA3,       // VK_LCONTROL, VK_RCONTROL
        0xA4, 0xA5,       // VK_LMENU, VK_RMENU
        0x5B, 0x5C,       // VK_LWIN, VK_RWIN
    ];

    /// <summary>The rule for a key event.</summary>
    /// <param name="virtualKey">The Win32 virtual-key code.</param>
    /// <param name="isKeyDown">True for a key down (also an auto-repeat), false for a key up.</param>
    /// <param name="heldModifiers">The modifier keys that are down, apart from the key itself.</param>
    /// <param name="registeredHotkeys">The hotkeys that Windows registered for Turbo Skimmer now.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description>A key up or a modifier key: <see cref="DismissAction.None"/>.</description></item>
    /// <item><description>A key that forms a registered hotkey with exactly the held modifiers:
    /// <see cref="DismissAction.None"/>. WM_HOTKEY handles it (the hotkey closes the overlay).</description></item>
    /// <item><description>Esc alone or with Shift: <see cref="DismissAction.DismissAndSwallow"/>.</description></item>
    /// <item><description>Esc with Ctrl, Alt or Win: <see cref="DismissAction.Dismiss"/>, so Windows shortcuts such
    /// as Ctrl+Shift+Esc (Task Manager) and Alt+Esc still work.</description></item>
    /// <item><description>Any other key: <see cref="DismissAction.Dismiss"/>. Typing, arrow keys and Alt+Tab
    /// change the content under the overlay.</description></item>
    /// </list>
    /// </returns>
    public static DismissAction ForKey(int virtualKey, bool isKeyDown, HotkeyModifiers heldModifiers,
        IReadOnlyCollection<HotkeyGesture> registeredHotkeys)
    {
        ArgumentNullException.ThrowIfNull(registeredHotkeys);
        if (!isKeyDown || IsModifierKey(virtualKey))
        {
            return DismissAction.None;
        }

        if (registeredHotkeys.Contains(new HotkeyGesture(heldModifiers, virtualKey)))
        {
            return DismissAction.None;
        }

        if (virtualKey == VkEscape)
        {
            const HotkeyModifiers SystemModifiers = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win;
            return (heldModifiers & SystemModifiers) == 0 ? DismissAction.DismissAndSwallow : DismissAction.Dismiss;
        }

        return DismissAction.Dismiss;
    }

    /// <summary>The rule for a low-level mouse message: any button down, the wheel and the horizontal wheel close
    /// the overlay, and the event still reaches the app below. Moves and button ups do nothing.</summary>
    /// <param name="message">The WM_* message of the WH_MOUSE_LL hook.</param>
    public static DismissAction ForMouse(int message) => message switch
    {
        Native.WmLButtonDown or Native.WmRButtonDown or Native.WmMButtonDown or Native.WmXButtonDown
            or Native.WmMouseWheel or Native.WmMouseHWheel => DismissAction.Dismiss,
        _ => DismissAction.None,
    };

    /// <summary>True for Shift, Ctrl, Alt and Win (left, right or either).</summary>
    public static bool IsModifierKey(int virtualKey) => ModifierKeys.Contains(virtualKey);
}

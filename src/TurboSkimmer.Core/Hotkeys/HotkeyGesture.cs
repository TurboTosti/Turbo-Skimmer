using System.Globalization;

namespace TurboSkimmer.Hotkeys;

/// <summary>Modifier keys of a global hotkey. The values are the Win32 MOD_* flags of RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    /// <summary>No modifier.</summary>
    None = 0,

    /// <summary>MOD_ALT.</summary>
    Alt = 1,

    /// <summary>MOD_CONTROL.</summary>
    Ctrl = 2,

    /// <summary>MOD_SHIFT.</summary>
    Shift = 4,

    /// <summary>MOD_WIN.</summary>
    Win = 8,
}

/// <summary>
/// A global hotkey such as Ctrl+Alt+B: modifier flags and a Win32 virtual-key code. <see cref="ToString"/> gives
/// the canonical text (Ctrl+Alt+Shift+Win+Key), and <see cref="TryParse"/> reads it back.
/// </summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    private const string Example = "for example Ctrl+Alt+B";

    /// <summary>The supported keys and their Win32 virtual-key codes, in the order the settings window lists them.</summary>
    private static readonly (string Name, int Code)[] Keys = BuildKeys();

    private static readonly Dictionary<string, int> CodeByName =
        Keys.ToDictionary(key => key.Name, key => key.Code, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<int, string> NameByCode = Keys.ToDictionary(key => key.Code, key => key.Name);

    private static readonly Dictionary<string, HotkeyModifiers> ModifierByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = HotkeyModifiers.Ctrl,
        ["Control"] = HotkeyModifiers.Ctrl,
        ["Alt"] = HotkeyModifiers.Alt,
        ["Shift"] = HotkeyModifiers.Shift,
        ["Win"] = HotkeyModifiers.Win,
        ["Windows"] = HotkeyModifiers.Win,
    };

    /// <summary>The names of all supported keys (A–Z, 0–9, F1–F24, Space, Insert, Delete, Home, End, PageUp,
    /// PageDown, Pause and the arrow keys).</summary>
    public static IReadOnlyList<string> KeyNames { get; } = [.. Keys.Select(key => key.Name)];

    /// <summary>True when the key is supported and Ctrl, Alt or Win is part of the gesture.</summary>
    public bool IsValid => NameByCode.ContainsKey(VirtualKey) && HasMainModifier(Modifiers);

    /// <summary>Reads a hotkey text such as "Ctrl+Alt+B".</summary>
    /// <param name="text">Parts separated by '+', in any order. Case and spaces do not matter. Control is the
    /// same as Ctrl, and Windows is the same as Win.</param>
    /// <param name="gesture">The hotkey, or default when the text is not valid.</param>
    /// <param name="error">A plain-English sentence for the settings window, or an empty string.</param>
    /// <returns>True when the text is a valid hotkey: exactly one key, at least one of Ctrl, Alt or Win, and no
    /// part twice.</returns>
    public static bool TryParse(string? text, out HotkeyGesture gesture, out string error)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            error = $"Type a shortcut, {Example}.";
            return false;
        }

        HotkeyModifiers modifiers = HotkeyModifiers.None;
        string? keyName = null;
        int key = 0;
        foreach (string rawPart in text.Split('+'))
        {
            // "Page Up" and "PageUp" are the same key.
            string part = string.Concat(rawPart.Where(c => !char.IsWhiteSpace(c)));
            error = AddPart(part, ref modifiers, ref keyName, ref key);
            if (error.Length > 0)
            {
                return false;
            }
        }

        error = Complete(modifiers, keyName);
        if (error.Length > 0)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    /// <summary>Reads a hotkey text. Use it for texts that must be valid, such as the defaults.</summary>
    /// <exception cref="FormatException">The text is not a valid hotkey. The message says why.</exception>
    public static HotkeyGesture Parse(string text) =>
        TryParse(text, out HotkeyGesture gesture, out string error) ? gesture : throw new FormatException(error);

    /// <summary>The canonical text, for example "Ctrl+Alt+Shift+B". An unknown key shows as its hex code.</summary>
    public override string ToString()
    {
        var parts = new List<string>(5);
        AddIf(parts, HotkeyModifiers.Ctrl, "Ctrl");
        AddIf(parts, HotkeyModifiers.Alt, "Alt");
        AddIf(parts, HotkeyModifiers.Shift, "Shift");
        AddIf(parts, HotkeyModifiers.Win, "Win");
        parts.Add(NameByCode.TryGetValue(VirtualKey, out string? name)
            ? name
            : string.Create(CultureInfo.InvariantCulture, $"0x{VirtualKey:X2}"));
        return string.Join('+', parts);
    }

    private void AddIf(List<string> parts, HotkeyModifiers flag, string name)
    {
        if (Modifiers.HasFlag(flag))
        {
            parts.Add(name);
        }
    }

    /// <summary>Adds one part. Returns an error sentence, or an empty string.</summary>
    private static string AddPart(string part, ref HotkeyModifiers modifiers, ref string? keyName, ref int key)
    {
        if (part.Length == 0)
        {
            return $"The shortcut has an empty part. Put one key between the + signs, {Example}.";
        }

        if (ModifierByName.TryGetValue(part, out HotkeyModifiers modifier))
        {
            if (modifiers.HasFlag(modifier))
            {
                return $"{modifier} is in the shortcut twice. Use each key only once.";
            }

            modifiers |= modifier;
            return string.Empty;
        }

        if (!CodeByName.TryGetValue(part, out int code))
        {
            return $"\"{part}\" is not a key you can use in a shortcut. Use a letter, a digit, F1 to F24, Space, " +
                   "Insert, Delete, Home, End, Page Up, Page Down, Pause or an arrow key.";
        }

        if (keyName is not null)
        {
            return code == key
                ? $"{keyName} is in the shortcut twice. Use each key only once."
                : $"A shortcut can have only one main key, but this one has {keyName} and {NameByCode[code]}.";
        }

        keyName = NameByCode[code];
        key = code;
        return string.Empty;
    }

    /// <summary>Checks the whole gesture. Returns an error sentence, or an empty string.</summary>
    private static string Complete(HotkeyModifiers modifiers, string? keyName)
    {
        if (keyName is null)
        {
            return $"The shortcut needs one main key after the modifier keys, {Example}.";
        }

        if (!HasMainModifier(modifiers))
        {
            return "The shortcut needs Ctrl, Alt or Win. A key alone, or with only Shift, would get in the way of normal typing.";
        }

        return string.Empty;
    }

    private static bool HasMainModifier(HotkeyModifiers modifiers) =>
        (modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Win)) != 0;

    private static (string Name, int Code)[] BuildKeys()
    {
        var keys = new List<(string Name, int Code)>();
        for (char c = 'A'; c <= 'Z'; c++)
        {
            keys.Add((c.ToString(), c)); // VK_A..VK_Z = 0x41..0x5A
        }

        for (char c = '0'; c <= '9'; c++)
        {
            keys.Add((c.ToString(), c)); // VK_0..VK_9 = 0x30..0x39
        }

        for (int f = 1; f <= 24; f++)
        {
            keys.Add((string.Create(CultureInfo.InvariantCulture, $"F{f}"), 0x70 + f - 1)); // VK_F1..VK_F24 = 0x70..0x87
        }

        keys.AddRange(
        [
            ("Space", 0x20),    // VK_SPACE
            ("Insert", 0x2D),   // VK_INSERT
            ("Delete", 0x2E),   // VK_DELETE
            ("Home", 0x24),     // VK_HOME
            ("End", 0x23),      // VK_END
            ("PageUp", 0x21),   // VK_PRIOR
            ("PageDown", 0x22), // VK_NEXT
            ("Pause", 0x13),    // VK_PAUSE
            ("Left", 0x25),     // VK_LEFT
            ("Up", 0x26),       // VK_UP
            ("Right", 0x27),    // VK_RIGHT
            ("Down", 0x28),     // VK_DOWN
        ]);
        return [.. keys];
    }
}

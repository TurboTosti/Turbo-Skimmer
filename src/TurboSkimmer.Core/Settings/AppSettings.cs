using System.Globalization;
using System.Text.RegularExpressions;
using TurboSkimmer.Bolding;
using TurboSkimmer.Hotkeys;

namespace TurboSkimmer.Settings;

/// <summary>
/// All user settings (R19), saved as JSON by <see cref="SettingsStore"/>. This file defines every field, also
/// the ones that later tasks use (settings window, live mode, dim mask). Other code only reads it.
/// </summary>
public sealed partial record AppSettings
{
    /// <summary>The settings format version.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The default overlay hotkey (R1).</summary>
    public const string DefaultHotkey = "Ctrl+Alt+B";

    /// <summary>The default live-mode hotkey (D10).</summary>
    public const string DefaultLiveHotkey = "Ctrl+Alt+Shift+B";

    /// <summary>The default font (R15).</summary>
    public const string DefaultFontFamily = "Segoe UI";

    /// <summary>The OCR language value that means "use the user's Windows languages".</summary>
    public const string AutoOcrLanguage = "auto";

    /// <summary>The lowest dim opacity.</summary>
    public const double MinDimOpacity = 0.05;

    /// <summary>The highest dim opacity.</summary>
    public const double MaxDimOpacity = 0.6;

    /// <summary>The default dim opacity.</summary>
    public const double DefaultDimOpacity = 0.25;

    public const double MinFadeRestStrength = 0.1;
    public const double MaxFadeRestStrength = 0.8;
    public const double DefaultFadeRestStrength = 0.4;

    /// <summary>The shortest live-mode interval in milliseconds.</summary>
    public const int MinLiveIntervalMs = 250;

    /// <summary>The longest live-mode interval in milliseconds.</summary>
    public const int MaxLiveIntervalMs = 2000;

    /// <summary>The default live-mode interval in milliseconds (R20).</summary>
    public const int DefaultLiveIntervalMs = 500;

    /// <summary>The settings format version. Always <see cref="CurrentVersion"/> after <see cref="Validate"/>.</summary>
    public int Version { get; init; } = CurrentVersion;

    /// <summary>False when the user disabled Turbo Skimmer in the tray menu: the hotkey then does nothing (R18).</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>The overlay hotkey as text, for example "Ctrl+Alt+B" (see <see cref="HotkeyGesture"/>).</summary>
    public string Hotkey { get; init; } = DefaultHotkey;

    /// <summary>The live-mode hotkey as text (R20). It must differ from <see cref="Hotkey"/>.</summary>
    public string LiveHotkey { get; init; } = DefaultLiveHotkey;

    /// <summary>The bold part of words with 5 or more letters, 0.1 to 0.9 (R10, R11).</summary>
    public double BoldRatio { get; init; } = BoldSplitter.DefaultRatio;

    /// <summary>The switch "Bold whole syllables" (R31). When it is on, the bold part of a word ends at the syllable
    /// break closest to <see cref="BoldRatio"/>, with the rules of the OCR language that read the page (English or
    /// Dutch). Other languages keep the R10 rule. Old settings files without it load with false.</summary>
    public bool BoldSyllables { get; init; }

    /// <summary>The font family for the redrawn words (R15). Not empty.</summary>
    public string FontFamily { get; init; } = DefaultFontFamily;

    /// <summary>"auto", or a BCP-47 language tag such as "en-US" for the OCR engine.</summary>
    public string OcrLanguage { get; init; } = AutoOcrLanguage;

    /// <summary>What the hotkey captures (R2).</summary>
    public CaptureScope Scope { get; init; } = CaptureScope.MonitorUnderMouse;

    /// <summary>True when Turbo Skimmer starts when the user signs in to Windows.</summary>
    public bool StartWithWindows { get; init; }

    /// <summary>True when the overlay darkens the parts of the screen without text (R21).</summary>
    public bool DimEnabled { get; init; }

    /// <summary>How dark the dim mask is, 0.05 to 0.6.</summary>
    public double DimOpacity { get; init; } = DefaultDimOpacity;

    /// <summary>True when the non-bold rest of each word fades toward its background colour (R27).</summary>
    public bool FadeRestEnabled { get; init; }

    /// <summary>How far the rest colour moves toward the background, 0.1 to 0.8.</summary>
    public double FadeRestStrength { get; init; } = DefaultFadeRestStrength;

    /// <summary>The time between two live-mode captures in milliseconds, 250 to 2000 (R20).</summary>
    public int LiveIntervalMs { get; init; } = DefaultLiveIntervalMs;

    /// <summary>The live mode switch (R28). When it is on, the overlay hotkey starts live mode instead of one still
    /// overlay. The live-mode hotkey, the tray item and the settings window turn it on and off; closing the overlay
    /// does not. Old settings files without it load with false.</summary>
    public bool LiveMode { get; init; }

    /// <summary>
    /// Makes the settings safe to use: it clamps numbers that are out of range, and sets invalid hotkeys, two
    /// equal hotkeys, empty texts and unknown values back to their defaults. Valid hotkeys get their canonical
    /// text ("control+alt+b" becomes "Ctrl+Alt+B") without a warning.
    /// </summary>
    /// <param name="warnings">One plain-English sentence for each change the user should know about.</param>
    /// <returns>The corrected settings. This instance does not change.</returns>
    public AppSettings Validate(out IReadOnlyList<string> warnings)
    {
        var list = new List<string>();
        AppSettings result = this with
        {
            Version = ValidVersion(Version, list),
            BoldRatio = Clamp(BoldRatio, BoldSplitter.MinRatio, BoldSplitter.MaxRatio, BoldSplitter.DefaultRatio, "bold ratio", list),
            DimOpacity = Clamp(DimOpacity, MinDimOpacity, MaxDimOpacity, DefaultDimOpacity, "dim strength", list),
            FadeRestStrength = Clamp(FadeRestStrength, MinFadeRestStrength, MaxFadeRestStrength, DefaultFadeRestStrength, "fade strength", list),
            LiveIntervalMs = Clamp(LiveIntervalMs, MinLiveIntervalMs, MaxLiveIntervalMs, list),
            FontFamily = ValidFont(FontFamily, list),
            OcrLanguage = ValidLanguage(OcrLanguage, list),
            Scope = Enum.IsDefined(Scope) ? Scope : DefaultScope(list),
        };
        result = ValidHotkeys(result, list);
        warnings = list;
        return result;
    }

    private static int ValidVersion(int version, List<string> warnings)
    {
        if (version != CurrentVersion)
        {
            warnings.Add(Text($"The settings file has version {version}. This version of Turbo Skimmer uses version {CurrentVersion}, so it used only the settings it knows."));
        }

        return CurrentVersion;
    }

    private static double Clamp(double value, double min, double max, double fallback, string name, List<string> warnings)
    {
        if (double.IsNaN(value))
        {
            warnings.Add(Text($"The {name} is not a number. Turbo Skimmer uses the default value, {fallback}."));
            return fallback;
        }

        if (value < min)
        {
            warnings.Add(Text($"The {name} {value} is too low. Turbo Skimmer uses the lowest allowed value, {min}."));
            return min;
        }

        if (value > max)
        {
            warnings.Add(Text($"The {name} {value} is too high. Turbo Skimmer uses the highest allowed value, {max}."));
            return max;
        }

        return value;
    }

    private static int Clamp(int value, int min, int max, List<string> warnings)
    {
        if (value < min)
        {
            warnings.Add(Text($"The live mode interval of {value} ms is too short. Turbo Skimmer uses the shortest allowed interval, {min} ms."));
            return min;
        }

        if (value > max)
        {
            warnings.Add(Text($"The live mode interval of {value} ms is too long. Turbo Skimmer uses the longest allowed interval, {max} ms."));
            return max;
        }

        return value;
    }

    private static string ValidFont(string? font, List<string> warnings)
    {
        if (string.IsNullOrWhiteSpace(font))
        {
            warnings.Add($"No font was set. Turbo Skimmer uses {DefaultFontFamily}.");
            return DefaultFontFamily;
        }

        return font.Trim();
    }

    private static string ValidLanguage(string? language, List<string> warnings)
    {
        string trimmed = language?.Trim() ?? string.Empty;
        if (trimmed.Equals(AutoOcrLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return AutoOcrLanguage;
        }

        if (trimmed.Length == 0)
        {
            warnings.Add("No OCR language was set. Turbo Skimmer uses your Windows languages (auto).");
            return AutoOcrLanguage;
        }

        if (!LanguageTag().IsMatch(trimmed))
        {
            warnings.Add($"\"{trimmed}\" is not a language code such as en-US. Turbo Skimmer uses your Windows languages (auto).");
            return AutoOcrLanguage;
        }

        return trimmed;
    }

    private static CaptureScope DefaultScope(List<string> warnings)
    {
        warnings.Add("The capture area in the settings file is unknown. Turbo Skimmer captures the monitor under the mouse.");
        return CaptureScope.MonitorUnderMouse;
    }

    /// <summary>Parses both hotkeys, sets invalid ones back to their defaults and makes sure they differ.</summary>
    private static AppSettings ValidHotkeys(AppSettings settings, List<string> warnings)
    {
        HotkeyGesture main = ValidHotkey(settings.Hotkey, DefaultHotkey, "hotkey", warnings);
        HotkeyGesture live = ValidHotkey(settings.LiveHotkey, DefaultLiveHotkey, "live mode hotkey", warnings);
        if (main == live)
        {
            live = HotkeyGesture.Parse(DefaultLiveHotkey);
            if (main == live)
            {
                main = HotkeyGesture.Parse(DefaultHotkey);
                warnings.Add($"The hotkey and the live mode hotkey were the same. Turbo Skimmer uses {main} and {live}.");
            }
            else
            {
                warnings.Add($"The hotkey and the live mode hotkey were the same. Turbo Skimmer uses {live} for live mode.");
            }
        }

        return settings with { Hotkey = main.ToString(), LiveHotkey = live.ToString() };
    }

    private static HotkeyGesture ValidHotkey(string? text, string fallback, string name, List<string> warnings)
    {
        if (HotkeyGesture.TryParse(text, out HotkeyGesture gesture, out string error))
        {
            return gesture;
        }

        string shown = string.IsNullOrWhiteSpace(text) ? $"The {name} is empty." : $"The {name} \"{text.Trim()}\" cannot be used. {error}";
        warnings.Add($"{shown} Turbo Skimmer uses {fallback}.");
        return HotkeyGesture.Parse(fallback);
    }

    /// <summary>Formats numbers the same way on every PC (a dot as the decimal separator).</summary>
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    /// <summary>A BCP-47 tag: a 2- or 3-letter language, then subtags of 1 to 8 letters or digits.</summary>
    [GeneratedRegex("^[A-Za-z]{2,3}(-[A-Za-z0-9]{1,8})*$", RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTag();
}

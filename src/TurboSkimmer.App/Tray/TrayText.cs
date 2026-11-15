using System.Globalization;

namespace TurboSkimmer.Tray;

/// <summary>The state that the tray icon shows.</summary>
/// <param name="Enabled">False when the user disabled Turbo Skimmer.</param>
/// <param name="Hotkey">The overlay hotkey text, for example "Ctrl+Alt+B".</param>
/// <param name="HotkeyInUse">True when Windows did not register the overlay hotkey (another program uses it).</param>
/// <param name="LastOverlayMs">The time from the hotkey to the visible overlay of the last overlay, or null.</param>
/// <param name="LiveMode">True while the live mode switch is on (T17; in T10: while live mode ran).</param>
internal sealed record TrayState(bool Enabled, string Hotkey, bool HotkeyInUse, double? LastOverlayMs, bool LiveMode = false);

/// <summary>The texts of the tray icon: the tooltip and the balloons. Pure, so tests check them without an icon.</summary>
internal static class TrayText
{
    /// <summary>The longest tooltip that Windows shows (NOTIFYICONDATA.szTip has 128 characters).</summary>
    public const int MaxTooltipLength = 127;

    /// <summary>The longest balloon text that Windows shows (NOTIFYICONDATA.szInfo has 256 characters).</summary>
    public const int MaxBalloonLength = 255;

    /// <summary>The end of a balloon text that was cut. A click on the balloon shows the whole text.</summary>
    public const string DetailsHint = " Click here to read more.";

    /// <summary>The tooltip: "Turbo Skimmer – Ctrl+Alt+B", "Turbo Skimmer – off", "Turbo Skimmer – hotkey in use" or
    /// "Turbo Skimmer – live mode on", and on a second line "Last overlay: 640 ms" after the first overlay.</summary>
    /// <remarks>"hotkey in use" comes before "live mode on" (T19). The live mode switch stays on, also after a
    /// restart, so the other order would hide a missing overlay hotkey for as long as the switch is on.</remarks>
    public static string Tooltip(TrayState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string status = !state.Enabled ? "off" : state.HotkeyInUse ? "hotkey in use" : state.LiveMode ? "live mode on" : state.Hotkey;
        string text = $"{ProductInfo.DisplayName} – {status}";
        if (state.LastOverlayMs is { } ms)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"\nLast overlay: {ms:F0} ms");
        }

        return text.Length <= MaxTooltipLength ? text : text[..MaxTooltipLength];
    }

    /// <summary>The text for a balloon. A text longer than <see cref="MaxBalloonLength"/> is cut after its last
    /// whole sentence that fits, and gets <see cref="DetailsHint"/>.</summary>
    /// <param name="text">The whole message.</param>
    /// <param name="cut">True when the balloon does not show the whole message.</param>
    public static string Balloon(string text, out bool cut)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        string trimmed = text.Trim();
        cut = trimmed.Length > MaxBalloonLength;
        if (!cut)
        {
            return trimmed;
        }

        int room = MaxBalloonLength - DetailsHint.Length;
        int sentenceEnd = trimmed.LastIndexOf(". ", room - 1, StringComparison.Ordinal);
        string start = sentenceEnd > 0 ? trimmed[..(sentenceEnd + 1)] : trimmed[..(room - 1)].TrimEnd() + "…";
        return start + DetailsHint;
    }
}

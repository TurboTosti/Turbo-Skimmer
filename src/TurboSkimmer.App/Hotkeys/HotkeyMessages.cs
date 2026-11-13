using System.Globalization;

namespace TurboSkimmer.Hotkeys;

/// <summary>The plain-English messages for hotkeys that Windows did not register (R14). Pure, so tests check the
/// texts.</summary>
internal static class HotkeyMessages
{
    /// <summary>Where the user picks another hotkey.</summary>
    private const string HowToChange =
        "Right-click the Turbo Skimmer icon in the tray and choose Settings to pick another hotkey.";

    /// <summary>The message for the user, or null when Windows registered both hotkeys.</summary>
    /// <example>"Ctrl+Alt+B is already used by another program, so Turbo Skimmer can't use it. Right-click the
    /// Turbo Skimmer icon in the tray and choose Settings to pick another hotkey."</example>
    public static string? Problem(HotkeyApplyResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var sentences = new List<string>(3);
        HotkeyRegistration main = result.Main;
        HotkeyRegistration live = result.Live;
        if (main.Status == HotkeyStatus.Conflict && live.Status == HotkeyStatus.Conflict)
        {
            sentences.Add($"{main.Gesture} and {live.Gesture} (live mode) are already used by another program, so Turbo Skimmer can't use them.");
        }
        else
        {
            AddConflict(sentences, main, string.Empty);
            AddConflict(sentences, live, " for live mode");
        }

        AddFailure(sentences, main, string.Empty);
        AddFailure(sentences, live, " for live mode");
        if (sentences.Count == 0)
        {
            return null;
        }

        sentences.Add(HowToChange);
        return string.Join(' ', sentences);
    }

    private static void AddConflict(List<string> sentences, HotkeyRegistration registration, string purpose)
    {
        if (registration.Status == HotkeyStatus.Conflict)
        {
            sentences.Add($"{registration.Gesture} is already used by another program, so Turbo Skimmer can't use it{purpose}.");
        }
    }

    private static void AddFailure(List<string> sentences, HotkeyRegistration registration, string purpose)
    {
        if (registration.Status == HotkeyStatus.Failed)
        {
            sentences.Add(string.Create(CultureInfo.InvariantCulture,
                $"Windows did not let Turbo Skimmer use {registration.Gesture}{purpose} (error {registration.ErrorCode})."));
        }
    }
}

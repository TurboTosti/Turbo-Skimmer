using System.IO;
using System.Security;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Hotkeys;

namespace TurboSkimmer.Settings;

internal sealed record SettingsSaveResult(bool Success, string? MainError = null, string? LiveError = null,
    string? Error = null, bool NeedsOverwriteConfirmation = false);

/// <summary>Save workflow, independent of a visible window. Hotkey operations stay on the UI thread.</summary>
internal sealed class SettingsEditor(SettingsService settings,
    Func<HotkeyGesture, HotkeyGesture, HotkeyApplyResult> apply, Action unregister,
    Action<bool> setAutoStart, IErrorLog log)
{
    public bool IsSaving { get; private set; }

    public SettingsSaveResult Save(AppSettings draft, bool overwriteUnreadable = false)
    {
        bool mainValid = HotkeyGesture.TryParse(draft.Hotkey, out HotkeyGesture main, out string mainError);
        bool liveValid = HotkeyGesture.TryParse(draft.LiveHotkey, out HotkeyGesture live, out string liveError);
        if (!mainValid || !liveValid)
            return new(false, mainValid ? null : mainError, liveValid ? null : liveError);
        if (main == live)
            return new(false, LiveError: "Choose a different combination from the main hotkey.");

        AppSettings valid = draft.Validate(out IReadOnlyList<string> warnings);
        if (warnings.Count > 0)
            return new(false, Error: string.Join(' ', warnings));
        if (!settings.CanWriteFile && !overwriteUnreadable)
            return new(false, Error: "Turbo Skimmer could not read your settings at start. Saving will replace that file. Replace it?",
                NeedsOverwriteConfirmation: true);

        AppSettings previous = settings.Current;
        HotkeyApplyResult result = apply(main, live);
        if (!result.AllOk)
        {
            string? restoreError = RestoreHotkeys(previous);
            return new(false, RegistrationError(result.Main), RegistrationError(result.Live), restoreError);
        }

        if (!valid.Enabled) unregister();
        bool written;
        IsSaving = true;
        try
        {
            written = settings.Save(valid, overwriteUnreadable);
        }
        finally
        {
            IsSaving = false;
        }

        // SettingsService applies changes in memory even when its file write fails.
        if (!written)
            return new(false, Error: "These settings work until you exit, but could not be saved. Start with Windows was not changed. Check file access and try Save again.");

        try
        {
            setAutoStart(valid.StartWithWindows);
            return new(true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            log.Write("Could not change the start-with-Windows entry.", error);
            return new(false, Error: "Your settings were saved, but Start with Windows could not be changed. Check registry access and try Save again.");
        }
    }

    private string? RestoreHotkeys(AppSettings previous)
    {
        if (!previous.Enabled)
        {
            unregister();
            return null;
        }

        HotkeyApplyResult restored = apply(HotkeyGesture.Parse(previous.Hotkey), HotkeyGesture.Parse(previous.LiveHotkey));
        return restored.AllOk ? null : "The previous hotkey could not be restored. Another program may have taken it. Choose a free combination and save again.";
    }

    private static string? RegistrationError(HotkeyRegistration registration) => registration.Status switch
    {
        HotkeyStatus.Ok => null,
        HotkeyStatus.Conflict => "This hotkey is already in use. Choose another combination.",
        _ => "Windows could not register this hotkey. Choose another combination.",
    };
}

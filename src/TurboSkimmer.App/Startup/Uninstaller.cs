using System.IO;
using System.Security;
using System.ComponentModel;

namespace TurboSkimmer.Startup;

internal sealed record UninstallResult(bool Success, string Message);

/// <summary>Holds the instance mutex until cleanup finishes.</summary>
internal sealed class Uninstaller(string settingsFolder, Action disableAutoStart, string mutexName = SingleInstance.AppMutexName,
    Action? removeCrashExclusion = null)
{
    public const string PrivacyNotice = "The Windows privacy options stay. You can change them in Windows Settings, or clear the boxes in Turbo Skimmer before uninstalling.";

    public Uninstaller(string settingsFolder, AutoStart autoStart, string mutexName = SingleInstance.AppMutexName,
        Action? removeCrashExclusion = null)
        : this(settingsFolder, autoStart.Disable, mutexName, removeCrashExclusion)
    {
    }

    public UninstallResult Run()
    {
        using SingleInstance? instance = SingleInstance.TryAcquire(mutexName);
        if (instance is null)
        {
            return new(false, "Please exit Turbo Skimmer from its tray menu, then run --uninstall again.");
        }

        try
        {
            disableAutoStart();
            removeCrashExclusion?.Invoke();
            if (Directory.Exists(settingsFolder))
            {
                Directory.Delete(settingsFolder, recursive: true);
            }

            return new(true, "Turbo Skimmer removed its settings, its start-with-Windows entry and its crash report exclusion. You can now delete TurboSkimmer.exe."
                + Environment.NewLine + PrivacyNotice);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or Win32Exception)
        {
            return new(false, "Turbo Skimmer could not remove all settings, its start-with-Windows entry or its crash report exclusion. Close programs using these settings and try --uninstall again."
                + Environment.NewLine + PrivacyNotice);
        }
    }
}

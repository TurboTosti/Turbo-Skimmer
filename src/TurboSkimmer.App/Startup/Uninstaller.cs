using System.IO;
using System.Security;

namespace TurboSkimmer.Startup;

internal sealed record UninstallResult(bool Success, string Message);

/// <summary>Holds the instance mutex until both cleanup operations finish.</summary>
internal sealed class Uninstaller(string settingsFolder, Action disableAutoStart, string mutexName = SingleInstance.AppMutexName)
{
    public Uninstaller(string settingsFolder, AutoStart autoStart, string mutexName = SingleInstance.AppMutexName)
        : this(settingsFolder, autoStart.Disable, mutexName)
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
            if (Directory.Exists(settingsFolder))
            {
                Directory.Delete(settingsFolder, recursive: true);
            }

            return new(true, "Turbo Skimmer removed its settings and its start-with-Windows entry. You can now delete TurboSkimmer.exe.");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new(false, "Turbo Skimmer could not remove all settings or its start-with-Windows entry. Close programs using these settings and try --uninstall again.");
        }
    }
}

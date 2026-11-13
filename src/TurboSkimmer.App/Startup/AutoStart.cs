using Microsoft.Win32;

namespace TurboSkimmer.Startup;

/// <summary>The current user's start-with-Windows entry. Tests inject a private registry key.</summary>
internal sealed class AutoStart(string keyPath = AutoStart.DefaultKeyPath)
{
    public const string DefaultKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string ValueName = "TurboSkimmer";

    public void Enable(string exePath)
    {
        string command = Command(exePath);
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(keyPath, writable: true);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    public void Disable()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    public bool IsEnabled() => ReadCommand() is not null;

    public void Refresh(bool enabled, string exePath)
    {
        if (enabled && !string.Equals(ReadCommand(), Command(exePath), StringComparison.OrdinalIgnoreCase))
        {
            Enable(exePath);
        }
    }

    private string? ReadCommand()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue(ValueName) as string;
    }

    private static string Command(string exePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(exePath);
        if (!System.IO.Path.IsPathFullyQualified(exePath) || exePath.Contains('"'))
        {
            throw new ArgumentException("Use the full path of TurboSkimmer.exe.", nameof(exePath));
        }

        return $"\"{exePath}\" {Program.AutostartArgument}";
    }
}

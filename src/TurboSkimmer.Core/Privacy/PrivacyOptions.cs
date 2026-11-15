using System.Globalization;

namespace TurboSkimmer.Privacy;

/// <summary>Registry data without a dependency on Windows. Data is a JSON value; null means no registry value.</summary>
public sealed record PrivacyValue(int Kind, string Data)
{
    public static PrivacyValue DWord(int value) => new(4, value.ToString(CultureInfo.InvariantCulture));
}

public sealed record PrivacySetting(string KeyPath, string ValueName, int PrivateValue);
public sealed record PrivacyOption(string Id, IReadOnlyList<PrivacySetting> Settings);
public sealed record PrivacyWrite(PrivacySetting Setting, PrivacyValue? Value);

/// <summary>The account options and their save decisions. No registry or file access occurs here.</summary>
public static class PrivacyOptions
{
    public const string WerKey = @"Software\Microsoft\Windows\Windows Error Reporting";
    public static PrivacySetting CrashExclusion { get; } = new(WerKey + @"\ExcludedApplications", "TurboSkimmer.exe", 1);

    public static IReadOnlyList<PrivacyOption> All { get; } = Array.AsReadOnly<PrivacyOption>(
    [
        new("error-reports", Array.AsReadOnly<PrivacySetting>([new(WerKey, "Disabled", 1)])),
        new("diagnostic-tips", Array.AsReadOnly<PrivacySetting>(
        [
            new(@"Software\Microsoft\Windows\CurrentVersion\Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0),
        ])),
        new("typing-writing", Array.AsReadOnly<PrivacySetting>(
        [
            new(@"Software\Microsoft\Input\TIPC", "Enabled", 0),
            new(@"Software\Microsoft\InputPersonalization", "RestrictImplicitInkCollection", 1),
            new(@"Software\Microsoft\InputPersonalization", "RestrictImplicitTextCollection", 1),
            new(@"Software\Microsoft\InputPersonalization\TrainedDataStore", "HarvestContacts", 0),
        ])),
    ]);

    public static bool IsSelected(PrivacyOption option, IReadOnlyList<PrivacyValue?> current)
    {
        ValidateCount(option, current);
        return option.Settings.Select((setting, i) => current[i] == PrivacyValue.DWord(setting.PrivateValue)).All(value => value);
    }

    public static IReadOnlyList<PrivacyWrite> Plan(PrivacyOption option, bool initial, bool selected,
        IReadOnlyList<PrivacyValue?>? saved)
    {
        if (initial == selected) return [];
        if (saved is not null) ValidateCount(option, saved);
        return option.Settings.Select((setting, i) => new PrivacyWrite(setting,
            selected ? PrivacyValue.DWord(setting.PrivateValue) : saved?[i])).ToArray();
    }

    private static void ValidateCount(PrivacyOption option, IReadOnlyList<PrivacyValue?> values)
    {
        if (values.Count != option.Settings.Count)
            throw new ArgumentException("The privacy values do not match the option.", nameof(values));
    }
}

using TurboSkimmer.Privacy;

namespace TurboSkimmer.Core.Tests.Privacy;

public sealed class PrivacyOptionsTests
{
    [Fact]
    public void All_AccountOptions_ListsOnlyTheRequestedValues()
    {
        Assert.Equal(new[]
        {
            @"Software\Microsoft\Windows\Windows Error Reporting|Disabled|1",
            @"Software\Microsoft\Windows\CurrentVersion\Privacy|TailoredExperiencesWithDiagnosticDataEnabled|0",
            @"Software\Microsoft\Input\TIPC|Enabled|0",
            @"Software\Microsoft\InputPersonalization|RestrictImplicitInkCollection|1",
            @"Software\Microsoft\InputPersonalization|RestrictImplicitTextCollection|1",
            @"Software\Microsoft\InputPersonalization\TrainedDataStore|HarvestContacts|0",
        }, PrivacyOptions.All.SelectMany(option => option.Settings)
            .Select(setting => $"{setting.KeyPath}|{setting.ValueName}|{setting.PrivateValue}"));
        Assert.Equal(new PrivacySetting(@"Software\Microsoft\Windows\Windows Error Reporting\ExcludedApplications",
            "TurboSkimmer.exe", 1), PrivacyOptions.CrashExclusion);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void IsSelected_ExternalValues_RequiresEveryPrivateDword(int index)
    {
        PrivacyOption option = PrivacyOptions.All[index];
        PrivacyValue?[] values = option.Settings.Select(setting => (PrivacyValue?)PrivacyValue.DWord(setting.PrivateValue)).ToArray();
        Assert.True(PrivacyOptions.IsSelected(option, values));
        for (int i = 0; i < values.Length; i++)
        {
            PrivacyValue? expected = values[i];
            values[i] = null;
            Assert.False(PrivacyOptions.IsSelected(option, values));
            values[i] = new(1, expected!.Data);
            Assert.False(PrivacyOptions.IsSelected(option, values));
            values[i] = PrivacyValue.DWord(1 - option.Settings[i].PrivateValue);
            Assert.False(PrivacyOptions.IsSelected(option, values));
            values[i] = expected;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Plan_UnchangedOrToggledBack_WritesNothing(int index)
    {
        PrivacyOption option = PrivacyOptions.All[index];
        Assert.Empty(PrivacyOptions.Plan(option, false, false, null));
        Assert.Empty(PrivacyOptions.Plan(option, true, true, null));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Plan_Enable_WritesExactlyTheOption(int index)
    {
        PrivacyOption option = PrivacyOptions.All[index];
        IReadOnlyList<PrivacyWrite> plan = PrivacyOptions.Plan(option, false, true, null);
        Assert.Equal(option.Settings, plan.Select(write => write.Setting));
        Assert.All(plan, write => Assert.Equal(PrivacyValue.DWord(write.Setting.PrivateValue), write.Value));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Plan_Clear_RestoresSavedTypesAndMissingValuesOrDeletesWithoutBackup(int index)
    {
        PrivacyOption option = PrivacyOptions.All[index];
        PrivacyValue?[] saved = option.Settings.Select((_, i) => i % 2 == 0 ? new PrivacyValue(1, "\"old\"") : null).ToArray();
        Assert.Equal(saved, PrivacyOptions.Plan(option, true, false, saved).Select(write => write.Value));
        Assert.All(PrivacyOptions.Plan(option, true, false, null), write => Assert.Null(write.Value));
        Assert.Throws<ArgumentException>(() => PrivacyOptions.Plan(option, true, false, []));
        Assert.Throws<ArgumentException>(() => PrivacyOptions.IsSelected(option, []));
    }
}

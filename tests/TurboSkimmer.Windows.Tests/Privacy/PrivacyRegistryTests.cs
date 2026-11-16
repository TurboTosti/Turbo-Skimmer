using System.IO;
using Microsoft.Win32;
using TurboSkimmer.Privacy;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Privacy;

public sealed class PrivacyRegistryTests : IDisposable
{
    private readonly string _basePath = @"Software\TurboSkimmer.Tests\" + Guid.NewGuid().ToString("N");
    private readonly TempFolder _folder = new();
    private PrivacyRegistry RegistryAccess => new(_basePath);
    private PrivacyBackupStore Backup => new(_folder.Path);

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_basePath, throwOnMissingSubKey: false);
        _folder.Dispose();
    }

    [Fact]
    public void EnsureExcluded_StartupAndUninstall_OnlyChangesTheAppExclusion()
    {
        var registry = RegistryAccess;
        var crash = new CrashReportPrivacy(registry);
        var log = new FakeLog();
        Seed(PrivacyOptions.All[0].Settings[0], 1, RegistryValueKind.DWord);
        Seed(PrivacyOptions.CrashExclusion with { ValueName = "Another.exe" }, 1, RegistryValueKind.DWord);
        crash.EnsureExcluded(log);
        crash.EnsureExcluded(log);
        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.CrashExclusion));

        var uninstall = new Uninstaller(_folder.Combine("settings"), () => { },
            @"Local\TurboSkimmer.Tests." + Guid.NewGuid().ToString("N"), crash.RemoveExclusion);
        var result = uninstall.Run();
        Assert.True(result.Success, result.Message);
        Assert.Contains(Uninstaller.PrivacyNotice, result.Message, StringComparison.Ordinal);
        Assert.Null(registry.Read(PrivacyOptions.CrashExclusion));
        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.CrashExclusion with { ValueName = "Another.exe" }));
        Assert.True(uninstall.Run().Success);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Save_EnableRestartAndClear_RestoresValuesAndPreservesOtherOptions(int index)
    {
        PrivacyRegistry registry = RegistryAccess;
        PrivacyOption option = PrivacyOptions.All[index];
        Seed(option.Settings[0], "%USERPROFILE%\\old", RegistryValueKind.ExpandString);
        Seed(option.Settings[0] with { ValueName = "Unrelated" }, 42, RegistryValueKind.DWord);
        PrivacyValue?[] original = option.Settings.Select(registry.Read).ToArray();
        var session = new PrivacySession(registry, Backup, new FakeLog());
        bool[] selected = session.Load();
        Assert.All(selected, value => Assert.False(value));
        selected[index] = true;
        Assert.Null(session.Save(selected));
        Assert.True(PrivacyOptions.IsSelected(option, option.Settings.Select(registry.Read).ToArray()));
        Assert.Equal(original, Backup.Load(option));
        Assert.Equal(PrivacyValue.DWord(42), registry.Read(option.Settings[0] with { ValueName = "Unrelated" }));
        Assert.All(PrivacyOptions.All.Where(other => other != option).SelectMany(other => other.Settings),
            setting => Assert.Null(registry.Read(setting)));

        session = new PrivacySession(registry, Backup, new FakeLog());
        selected = session.Load();
        Assert.True(selected[index]);
        selected[index] = false;
        Assert.Null(session.Save(selected));
        Assert.Equal(original, option.Settings.Select(registry.Read));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Save_ExternallySelectedWithoutBackup_ClearDeletesAllOptionValues(int index)
    {
        var option = PrivacyOptions.All[index];
        foreach (var setting in option.Settings) Seed(setting, setting.PrivateValue, RegistryValueKind.DWord);
        var session = new PrivacySession(RegistryAccess, Backup, new FakeLog());
        bool[] selected = session.Load();
        Assert.True(selected[index]);
        Assert.Null(session.Save(selected));
        Assert.Empty(Directory.GetFiles(_folder.Path));
        selected[index] = false;
        Assert.Null(session.Save(selected));
        Assert.All(option.Settings, setting => Assert.Null(RegistryAccess.Read(setting)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Save_FailureAtEachWrite_RollsBackAllBoxes(int failure)
    {
        var registry = RegistryAccess;
        foreach (var setting in PrivacyOptions.All.SelectMany(option => option.Settings))
            Seed(setting, 3, RegistryValueKind.DWord);
        var session = new PrivacySession(new FailingPrivacyRegistry(registry, failure), Backup, new FakeLog());
        session.Load();
        Assert.Equal(PrivacySession.SaveError, session.Save([true, true, true]));
        Assert.All(PrivacyOptions.All.SelectMany(option => option.Settings),
            setting => Assert.Equal(PrivacyValue.DWord(3), registry.Read(setting)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Save_FailureWhileClearing_RollsBackDeletes(int failure)
    {
        var option = PrivacyOptions.All[2];
        foreach (var setting in option.Settings) Seed(setting, setting.PrivateValue, RegistryValueKind.DWord);
        var session = new PrivacySession(new FailingPrivacyRegistry(RegistryAccess, failure), Backup, new FakeLog());
        session.Load();
        Assert.Equal(PrivacySession.SaveError, session.Save([false, false, false]));
        Assert.True(PrivacyOptions.IsSelected(option, option.Settings.Select(RegistryAccess.Read).ToArray()));
    }

    [Fact]
    public void Save_PartialExternalState_ChecksFalseAndRestoresAllOriginalTypes()
    {
        var option = PrivacyOptions.All[2];
        Seed(option.Settings[0], 0, RegistryValueKind.DWord);
        Seed(option.Settings[1], new byte[] { 1, 2, 255 }, RegistryValueKind.Binary);
        Seed(option.Settings[2], new[] { "first", "second" }, RegistryValueKind.MultiString);
        Seed(option.Settings[3], long.MaxValue, RegistryValueKind.QWord);
        var before = option.Settings.Select(RegistryAccess.Read).ToArray();
        var session = new PrivacySession(RegistryAccess, Backup, new FakeLog());
        Assert.False(session.Load()[2]);
        Assert.Null(session.Save([false, false, true]));
        Assert.Null(session.Save([false, false, false]));
        Assert.Equal(before, option.Settings.Select(RegistryAccess.Read));
    }

    private void Seed(PrivacySetting setting, object value, RegistryValueKind kind)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(_basePath + "\\" + setting.KeyPath);
        key.SetValue(setting.ValueName, value, kind);
    }
}

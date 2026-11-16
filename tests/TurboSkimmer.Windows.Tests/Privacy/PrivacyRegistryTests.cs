using System.IO;
using Microsoft.Win32;
using TurboSkimmer.Privacy;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Privacy;

public sealed class PrivacyRegistryTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly TestRegistryKey _key;
    private readonly string _basePath;
    private readonly TempFolder _folder = new();
    private PrivacyRegistry RegistryAccess => new(_basePath);
    private PrivacyBackupStore Backup => new(_folder.Path);

    public PrivacyRegistryTests(ITestOutputHelper output) : this(output, new TestRegistryKey()) { }

    /// <summary>For <see cref="TestRegistryKeyTests"/>: a key with an injected creation.</summary>
    internal PrivacyRegistryTests(ITestOutputHelper output, TestRegistryKey key)
    {
        _output = output;
        _key = key;
        _basePath = key.Path;
    }

    public void Dispose()
    {
        _key.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void EnsureExcluded_StartupAndUninstall_OnlyChangesTheAppExclusion()
    {
        if (!_key.TryCreate(_output)) return;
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
        if (!_key.TryCreate(_output)) return;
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
        if (!_key.TryCreate(_output)) return;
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
        if (!_key.TryCreate(_output)) return;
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
        if (!_key.TryCreate(_output)) return;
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
        if (!_key.TryCreate(_output)) return;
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

    [Fact]
    public void Transactions_ManyCalls_UseOneOpenNonOwnedHkcuHandle()
    {
        if (!_key.TryCreate(_output)) return;
        var handle = PrivacyRegistry.CurrentUserHandle;
        Assert.Equal(unchecked((nint)(int)0x80000001), handle.DangerousGetHandle());
        var option = PrivacyOptions.All[2];
        var session = new PrivacySession(RegistryAccess, Backup, new FakeLog());
        session.Load();
        for (int round = 0; round < 3; round++)
        {
            Assert.Null(session.Save([false, false, true]));
            Assert.True(PrivacyOptions.IsSelected(option, option.Settings.Select(RegistryAccess.Read).ToArray()));
            Assert.Null(session.Save([false, false, false]));
        }

        Assert.Same(handle, PrivacyRegistry.CurrentUserHandle);
        Assert.False(handle.IsClosed);
        Assert.False(Registry.CurrentUser.Handle.IsClosed);
        Assert.All(option.Settings, setting => Assert.Null(RegistryAccess.Read(setting)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void Save_InvalidBackupFile_ClearDeletesAllOptionValuesTheFileAndLogsOneLine(int index)
    {
        if (!_key.TryCreate(_output)) return;
        const string content = "secret-backup-content: not JSON";
        var option = PrivacyOptions.All[index];
        foreach (var setting in option.Settings) Seed(setting, setting.PrivateValue, RegistryValueKind.DWord);
        Seed(option.Settings[0] with { ValueName = "Unrelated" }, 42, RegistryValueKind.DWord);
        string path = _folder.Combine("privacy-" + option.Id + ".json");
        File.WriteAllText(path, content);
        var log = new FakeLog();
        var session = new PrivacySession(RegistryAccess, Backup, log);
        bool[] selected = session.Load();
        Assert.True(selected[index]);
        selected[index] = false;

        Assert.Null(session.Save(selected));

        Assert.All(option.Settings, setting => Assert.Null(RegistryAccess.Read(setting)));
        Assert.Equal(PrivacyValue.DWord(42), RegistryAccess.Read(option.Settings[0] with { ValueName = "Unrelated" }));
        Assert.False(File.Exists(path));
        var entry = Assert.Single(log.Entries);
        Assert.Null(entry.Error);
        Assert.Contains(option.Id, entry.Message, StringComparison.Ordinal);
        Assert.Contains("JsonException", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain('\n', entry.Message);
        _output.WriteLine(entry.Message);
    }

    private void Seed(PrivacySetting setting, object value, RegistryValueKind kind)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(_basePath + "\\" + setting.KeyPath);
        key.SetValue(setting.ValueName, value, kind);
    }
}

using System.IO;
using TurboSkimmer.Privacy;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Privacy;

public sealed class PrivacySessionTests
{
    [Fact]
    public void Save_NoChangeOrToggledBack_DoesNotStartTransactionOrSaveBackup()
    {
        using var folder = new TempFolder();
        var registry = new MemoryPrivacyRegistry();
        var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), new FakeLog());
        var draft = session.Load();
        draft[0] = true;
        draft[0] = false;
        Assert.Null(session.Save(draft));
        Assert.Equal(0, registry.Transactions);
        Assert.Empty(Directory.GetFiles(folder.Path));
    }

    [Fact]
    public void Save_BackupCannotBeWritten_ChangesNoRegistryValues()
    {
        using var folder = new TempFolder();
        string blockedFolder = folder.Combine("file");
        File.WriteAllText(blockedFolder, "not a directory");
        var registry = new MemoryPrivacyRegistry();
        var session = new PrivacySession(registry, new PrivacyBackupStore(blockedFolder), new FakeLog());
        session.Load();
        Assert.Equal(PrivacySession.SaveError, session.Save([true, true, true]));
        Assert.Empty(registry.Values);
        Assert.Equal(0, registry.Commits);
    }

    [Fact]
    public void Save_CorruptBackup_LeavesPrivateValuesAndBackupIntact()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-error-reports.json");
        File.WriteAllText(path, "not json");
        var registry = new MemoryPrivacyRegistry();
        registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(1);
        var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), new FakeLog());
        Assert.True(session.Load()[0]);
        Assert.Equal(PrivacySession.SaveError, session.Save([false, false, false]));
        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal("not json", File.ReadAllText(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_FailedWriteOrCommit_RetryKeepsOriginalBackup(bool failCommit)
    {
        using var folder = new TempFolder();
        var registry = new MemoryPrivacyRegistry { FailWrite = failCommit ? null : 3, FailCommit = failCommit };
        var backup = new PrivacyBackupStore(folder.Path);
        var session = new PrivacySession(registry, backup, new FakeLog());
        session.Load();
        Assert.Equal(PrivacySession.SaveError, session.Save([true, true, true]));
        Assert.Empty(registry.Values);
        registry.FailWrite = null;
        registry.FailCommit = false;
        Assert.Null(session.Save([true, true, true]));
        Assert.Null(session.Save([false, false, false]));
        Assert.All(registry.Values.Values, Assert.Null);
        Assert.Equal(2, registry.Commits);
    }

    [Fact]
    public void Save_ReenableAfterExternalChange_ReplacesOldBackupWithCurrentValues()
    {
        using var folder = new TempFolder();
        var registry = new MemoryPrivacyRegistry();
        var backup = new PrivacyBackupStore(folder.Path);
        var session = new PrivacySession(registry, backup, new FakeLog());
        session.Load();
        Assert.Null(session.Save([true, false, false]));
        Assert.Null(session.Save([false, false, false]));
        registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(8);
        Assert.Null(session.Save([true, false, false]));
        Assert.Equal(PrivacyValue.DWord(8), Assert.Single(backup.Load(PrivacyOptions.All[0])!));
        Assert.Null(session.Save([false, false, false]));
        Assert.Equal(PrivacyValue.DWord(8), registry.Read(PrivacyOptions.All[0].Settings[0]));
    }

    [Fact]
    public void EnsureExcluded_Failure_LogsAndDoesNotThrow()
    {
        var registry = new MemoryPrivacyRegistry { FailWrite = 1 };
        var log = new FakeLog();
        new CrashReportPrivacy(registry).EnsureExcluded(log);
        Assert.Single(log.Entries);
        Assert.Empty(registry.Values);
        registry.FailWrite = null;
        new CrashReportPrivacy(registry).EnsureExcluded(log);
        new CrashReportPrivacy(registry).EnsureExcluded(log);
        Assert.Equal(1, registry.Commits);
    }
}

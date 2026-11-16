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

    /// <summary>Each content is not a valid backup for the error-reports option, which has one value.</summary>
    public static TheoryData<string, string> InvalidBackups => new()
    {
        { "secret not JSON", "JsonException" },
        { "", "JsonException" },
        { "{\"secret\":1}", "JsonException" },
        { "[1]", "JsonException" },
        { "null", "InvalidDataException" },
        { "[]", "InvalidDataException" },
        { "[null,null]", "InvalidDataException" },
        { "[{\"Kind\":4}]", "InvalidDataException" },
        { "[{\"Data\":\"1\"}]", "InvalidDataException" },
        { "[{\"Kind\":99,\"Data\":\"1\"}]", "InvalidDataException" },
        { "[{\"Kind\":4,\"Data\":\"\\\"secret\\\"\"}]", "JsonException" },
        { "[{\"Kind\":1,\"Data\":\"null\"}]", "InvalidDataException" },
        { "[{\"Kind\":7,\"Data\":\"[null]\"}]", "InvalidDataException" },
    };

    [Theory]
    [MemberData(nameof(InvalidBackups))]
    public void Save_InvalidBackup_ClearDeletesValuesAndFileAndLogsOnlyIdAndErrorType(string content, string errorType)
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-error-reports.json");
        File.WriteAllText(path, content);
        var registry = new MemoryPrivacyRegistry();
        registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(1);
        var log = new FakeLog();
        var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), log);
        Assert.True(session.Load()[0]);

        Assert.Null(session.Save([false, false, false]));

        Assert.Null(registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal(1, registry.Commits);
        Assert.False(File.Exists(path));
        var entry = Assert.Single(log.Entries);
        Assert.Null(entry.Error);
        Assert.Equal("The privacy backup of option error-reports was not valid (" + errorType + "). " +
            "Turbo Skimmer removed the option's values without it and deleted the file.", entry.Message);
    }

    [Fact]
    public void Save_LockedBackup_GivesTheSaveErrorAndKeepsValuesAndFile()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-error-reports.json");
        File.WriteAllText(path, "[{\"Kind\":4,\"Data\":\"0\"}]");
        var registry = new MemoryPrivacyRegistry();
        registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(1);
        var log = new FakeLog();
        var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), log);
        Assert.True(session.Load()[0]);
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(PrivacySession.SaveError, session.Save([false, false, false]));
        }

        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal(0, registry.Commits);
        Assert.Equal("[{\"Kind\":4,\"Data\":\"0\"}]", File.ReadAllText(path));
        var entry = Assert.Single(log.Entries);
        Assert.Equal("Could not save Windows privacy options.", entry.Message);
        Assert.IsType<IOException>(entry.Error);
        Assert.Null(session.Save([false, false, false]));
        Assert.Equal(PrivacyValue.DWord(0), registry.Read(PrivacyOptions.All[0].Settings[0]));
    }

    [Fact]
    public void Save_InvalidBackupAndCommitFails_KeepsTheFileUntilARetrySucceeds()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-error-reports.json");
        File.WriteAllText(path, "not json");
        var registry = new MemoryPrivacyRegistry { FailCommit = true };
        registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(1);
        var log = new FakeLog();
        var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), log);
        session.Load();

        Assert.Equal(PrivacySession.SaveError, session.Save([false, false, false]));
        Assert.True(File.Exists(path));
        Assert.Equal(PrivacyValue.DWord(1), registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal("Could not save Windows privacy options.", Assert.Single(log.Entries).Message);

        registry.FailCommit = false;
        Assert.Null(session.Save([false, false, false]));
        Assert.False(File.Exists(path));
        Assert.Null(registry.Read(PrivacyOptions.All[0].Settings[0]));
        Assert.Equal(2, log.Entries.Count);
    }

    [Fact]
    public void Save_InvalidBackupCannotBeDeleted_SavesAndLogsTheDeleteErrorType()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-error-reports.json");
        File.WriteAllText(path, "not json");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            var registry = new MemoryPrivacyRegistry();
            registry.Values[PrivacyOptions.All[0].Settings[0]] = PrivacyValue.DWord(1);
            var log = new FakeLog();
            var session = new PrivacySession(registry, new PrivacyBackupStore(folder.Path), log);
            session.Load();

            Assert.Null(session.Save([false, false, false]));

            Assert.Null(registry.Read(PrivacyOptions.All[0].Settings[0]));
            Assert.True(File.Exists(path));
            Assert.Equal("The privacy backup of option error-reports was not valid (JsonException). Turbo Skimmer " +
                "removed the option's values without it and could not delete the file (UnauthorizedAccessException).",
                Assert.Single(log.Entries).Message);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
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

using System.IO;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Settings;

/// <summary>The settings service. Every test uses its own temp folder, never the real %AppData%\TurboSkimmer.</summary>
public sealed class SettingsServiceTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeLog _log = new();

    private string SettingsPath => _folder.Combine("TurboSkimmer", SettingsStore.FileName);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Load_SavedFile_MakesItCurrent()
    {
        new SettingsStore(SettingsPath).Save(new AppSettings { BoldRatio = 0.7, Enabled = false });
        var service = Service();

        SettingsLoadResult result = service.Load();

        Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
        Assert.Equal(0.7, service.Current.BoldRatio);
        Assert.False(service.Current.Enabled);
        Assert.True(service.CanWriteFile);
    }

    [Fact]
    public void Load_MissingFile_GivesDefaultsAndAllowsSave()
    {
        var service = Service();

        service.Load();

        Assert.Equal(SettingsLoadStatus.Missing, service.LoadStatus);
        Assert.Equal(new AppSettings(), service.Current);
        Assert.True(service.Save(service.Current with { DimEnabled = true }));
        Assert.True(new SettingsStore(SettingsPath).Load().Settings.DimEnabled);
    }

    [Fact]
    public void Load_LockedTwice_UsesDefaultsInMemoryAndDoesNotSaveOverTheFile()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings { BoldRatio = 0.7 });
        string before = File.ReadAllText(SettingsPath);
        var waits = new List<TimeSpan>();
        var service = new SettingsService(store, _log, waits.Add);

        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            service.Load();
        }

        Assert.Equal([SettingsService.RetryDelay], waits);
        Assert.Equal(TimeSpan.FromMilliseconds(250), SettingsService.RetryDelay);
        Assert.Equal(SettingsLoadStatus.Unreadable, service.LoadStatus);
        Assert.False(service.CanWriteFile);
        Assert.Equal(new AppSettings(), service.Current);
        Assert.Contains(_log.Entries, entry => entry.Message.Contains("two times", StringComparison.Ordinal));

        bool written = service.Save(service.Current with { Enabled = false });

        Assert.False(written);
        Assert.False(service.Current.Enabled);
        Assert.Equal(before, File.ReadAllText(SettingsPath));
    }

    [Fact]
    public void Load_LockedOnlyForAMoment_ReadsTheFileOnTheSecondTry()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings { BoldRatio = 0.7 });
        var lockStream = new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        var service = new SettingsService(store, _log, _ => lockStream.Dispose());

        SettingsLoadResult result = service.Load();

        Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
        Assert.Equal(0.7, service.Current.BoldRatio);
        Assert.True(service.CanWriteFile);
        Assert.Empty(result.Warnings);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public void Save_AfterUnreadableLoad_WithOverwrite_WritesTheFile()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings { BoldRatio = 0.7 });
        var service = new SettingsService(store, _log, _ => { });
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            service.Load();
        }

        bool written = service.Save(new AppSettings { FontFamily = "Consolas" }, overwriteUnreadable: true);

        Assert.True(written);
        Assert.True(service.CanWriteFile);
        Assert.Equal("Consolas", store.Load().Settings.FontFamily);
    }

    [Fact]
    public void Load_DamagedFile_IsRecoveredAndSaveMayReplaceIt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{ broken");
        var service = Service();

        SettingsLoadResult result = service.Load();

        Assert.Equal(SettingsLoadStatus.Recovered, result.Status);
        Assert.Single(result.Warnings);
        Assert.True(service.Save(service.Current));
        Assert.Equal(SettingsLoadStatus.Loaded, new SettingsStore(SettingsPath).Load().Status);
    }

    [Fact]
    public void Save_Always_RaisesChangedWithPreviousAndValidatedCurrent()
    {
        var service = Service();
        service.Load();
        var changes = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => changes.Add(e);

        service.Save(new AppSettings { Enabled = false, BoldRatio = 5 });

        SettingsChangedEventArgs change = Assert.Single(changes);
        Assert.True(change.Previous.Enabled);
        Assert.False(change.Current.Enabled);
        Assert.Equal(0.9, change.Current.BoldRatio);
        Assert.Same(change.Current, service.Current);
    }

    [Fact]
    public void Save_WriteFails_KeepsTheChangeInMemoryLogsAndReturnsFalse()
    {
        var service = Service();
        service.Load();
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        // A folder with the name of the file makes the final move fail.
        Directory.CreateDirectory(SettingsPath);
        int changed = 0;
        service.Changed += (_, _) => changed++;

        bool written = service.Save(service.Current with { Enabled = false });

        Assert.False(written);
        Assert.False(service.Current.Enabled);
        Assert.Equal(1, changed);
        Assert.Contains(_log.Entries, entry => entry.Error is IOException or UnauthorizedAccessException);
    }

    /// <summary>T28: a settings.json of 0.2.3 or before has no boldSyllables. It loads with the switch off, and the
    /// first save adds it.</summary>
    [Fact]
    public void Load_OldFileWithoutBoldSyllables_LoadsOffAndSaveAddsIt()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, """{ "version": 1, "enabled": true, "boldRatio": 0.4, "ocrLanguage": "en-US" }""");
        var service = Service();

        SettingsLoadResult result = service.Load();

        Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
        Assert.Empty(result.Warnings);
        Assert.False(service.Current.BoldSyllables);
        Assert.Equal(0.4, service.Current.BoldRatio);
        Assert.True(service.Save(service.Current));
        Assert.Contains("\"boldSyllables\": false", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public void Save_BoldSyllablesOn_WritesItAndTheNextStartLoadsIt()
    {
        var service = Service();
        service.Load();
        var changes = new List<SettingsChangedEventArgs>();
        service.Changed += (_, e) => changes.Add(e);

        Assert.True(service.Save(service.Current with { BoldSyllables = true }));

        SettingsChangedEventArgs change = Assert.Single(changes);
        Assert.False(change.Previous.BoldSyllables);
        Assert.True(change.Current.BoldSyllables);
        Assert.Contains("\"boldSyllables\": true", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
        var next = Service();
        next.Load();
        Assert.True(next.Current.BoldSyllables);
    }

    private SettingsService Service() => new(new SettingsStore(SettingsPath), _log, _ => { });
}

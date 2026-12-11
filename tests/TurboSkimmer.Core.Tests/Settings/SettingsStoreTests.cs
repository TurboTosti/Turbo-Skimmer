using System.Reflection;
using TurboSkimmer.Core.Tests.TestSupport;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Core.Tests.Settings;

/// <summary>Every test uses its own temp folder, never the real %AppData%\TurboSkimmer.</summary>
public sealed class SettingsStoreTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private string SettingsPath => _folder.Combine("TurboSkimmer", "settings.json");

    public void Dispose() => _folder.Dispose();

    /// <summary>Settings where every field differs from its default.</summary>
    private static AppSettings AllChanged() => new()
    {
        Enabled = false,
        Hotkey = "Ctrl+Shift+F12",
        LiveHotkey = "Alt+Win+F9",
        BoldRatio = 0.65,
        BoldSyllables = true,
        FontFamily = "Consolas",
        OcrLanguage = "de-DE",
        Scope = CaptureScope.ActiveWindow,
        StartWithWindows = true,
        DimEnabled = true,
        DimOpacity = 0.4,
        FadeRestEnabled = true,
        FadeRestStrength = 0.7,
        LiveIntervalMs = 750,
        LiveMode = true,
    };

    [Fact]
    public void Load_MissingFile_GivesDefaultsWithoutWarningAndCreatesNothing()
    {
        var store = new SettingsStore(SettingsPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Empty(result.Warnings);
        Assert.False(Directory.Exists(Path.GetDirectoryName(SettingsPath)));
    }

    [Fact]
    public void SaveThenLoad_AllFieldsChanged_RoundTripsEveryField()
    {
        var store = new SettingsStore(SettingsPath);
        AppSettings settings = AllChanged();

        store.Save(settings);
        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(settings, result.Settings);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void AllChanged_EveryPublicProperty_DiffersFromDefault()
    {
        // Keeps the round-trip test complete: a new field without a changed value fails here.
        var defaults = new AppSettings();
        AppSettings changed = AllChanged();
        foreach (PropertyInfo property in typeof(AppSettings).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.Name == nameof(AppSettings.Version))
            {
                continue;
            }

            Assert.True(!Equals(property.GetValue(defaults), property.GetValue(changed)), $"{property.Name} has its default value.");
        }
    }

    [Fact]
    public void Save_Json_IsCamelCaseIndentedWithEnumNames()
    {
        new SettingsStore(SettingsPath).Save(AllChanged());

        string json = File.ReadAllText(SettingsPath);

        Assert.Contains("\"boldRatio\": 0.65", json, StringComparison.Ordinal);
        Assert.Contains("\"fadeRestEnabled\": true", json, StringComparison.Ordinal);
        Assert.Contains("\"fadeRestStrength\": 0.7", json, StringComparison.Ordinal);
        Assert.Contains("\"liveMode\": true", json, StringComparison.Ordinal);
        Assert.Contains("\"scope\": \"activeWindow\"", json, StringComparison.Ordinal);
        Assert.Contains("\"hotkey\": \"Ctrl+Shift+F12\"", json, StringComparison.Ordinal);
        Assert.Contains("\"version\": 1", json, StringComparison.Ordinal);
        Assert.Contains('\n', json);
        Assert.DoesNotContain("BoldRatio", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Save_MissingFolders_CreatesThem()
    {
        string deep = _folder.Combine("a", "b", "c", "settings.json");

        new SettingsStore(deep).Save(new AppSettings());

        Assert.True(File.Exists(deep));
    }

    [Fact]
    public void Save_ExistingFile_ReplacesItAndLeavesNoTempFile()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(new AppSettings());

        store.Save(AllChanged());

        Assert.Equal(AllChanged(), store.Load().Settings);
        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!).Select(Path.GetFileName));
    }

    [Fact]
    public void Save_SerializationFails_KeepsOldFileAndRemovesTempFile()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(AllChanged());
        string before = File.ReadAllText(SettingsPath);

        // JSON has no NaN, so the serializer throws while it writes the temp file.
        Assert.ThrowsAny<ArgumentException>(() => store.Save(new AppSettings { BoldRatio = double.NaN }));

        Assert.Equal(before, File.ReadAllText(SettingsPath));
        Assert.Equal(["settings.json"], Directory.GetFiles(Path.GetDirectoryName(SettingsPath)!).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[1, 2]")]
    [InlineData("{\"boldRatio\": \"high\"}")]
    [InlineData("{\"liveIntervalMs\": 99999999999}")]
    [InlineData("{\"enabled\": true} trailing")]
    public void Load_DamagedFile_GivesDefaultsBadCopyAndWarning(string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, content);
        var store = new SettingsStore(SettingsPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(new AppSettings(), result.Settings);
        string warning = Assert.Single(result.Warnings);
        Assert.Contains("default settings", warning, StringComparison.Ordinal);
        Assert.Contains("settings.json.bad", warning, StringComparison.Ordinal);
        Assert.Equal(content, File.ReadAllText(store.BadCopyPath));
    }

    [Fact]
    public void Load_DamagedFileTwice_OverwritesTheOldBadCopy()
    {
        var store = new SettingsStore(SettingsPath);
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(store.BadCopyPath, "old copy");
        File.WriteAllText(SettingsPath, "{ broken");

        store.Load();

        Assert.Equal("{ broken", File.ReadAllText(store.BadCopyPath));
    }

    [Fact]
    public void Load_DamagedJson_WarningGivesTheLine()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, "{\n  \"enabled\": true,\n  \"boldRatio\": oops\n}");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Contains("(line 3)", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_LockedFile_GivesDefaultsAndWarning()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(AllChanged());

        SettingsLoadResult result;
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = store.Load();
        }

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Contains("could not open the settings file", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_MissingFile_StatusIsMissingAndSafeToSave()
    {
        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(SettingsLoadStatus.Missing, result.Status);
        Assert.True(result.IsSafeToSave);
    }

    [Fact]
    public void Load_ReadableFile_StatusIsLoadedAlsoWithValidationWarnings()
    {
        WriteJson("""{ "boldRatio": 5 }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(SettingsLoadStatus.Loaded, result.Status);
        Assert.True(result.IsSafeToSave);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public void Load_DamagedFileWithCopy_StatusIsRecoveredAndSafeToSave()
    {
        WriteJson("{ broken");
        var store = new SettingsStore(SettingsPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(SettingsLoadStatus.Recovered, result.Status);
        Assert.True(result.IsSafeToSave);
        Assert.True(File.Exists(store.BadCopyPath));
    }

    [Fact]
    public void Load_DamagedFileWithoutCopy_StatusIsUnreadableAndNotSafeToSave()
    {
        WriteJson("{ broken");
        var store = new SettingsStore(SettingsPath);
        // A folder with the name of the copy makes the copy fail.
        Directory.CreateDirectory(store.BadCopyPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(SettingsLoadStatus.Unreadable, result.Status);
        Assert.False(result.IsSafeToSave);
        Assert.Contains("could not make a copy", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_LockedFile_StatusIsUnreadableAndNotSafeToSave()
    {
        var store = new SettingsStore(SettingsPath);
        store.Save(AllChanged());

        SettingsLoadResult result;
        using (new FileStream(SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = store.Load();
        }

        Assert.Equal(SettingsLoadStatus.Unreadable, result.Status);
        Assert.False(result.IsSafeToSave);
        Assert.Equal(AllChanged(), store.Load().Settings);
    }

    [Fact]
    public void Load_UnknownFields_AreIgnored()
    {
        WriteJson("""{ "boldRatio": 0.6, "futureFeature": { "x": [1, 2] }, "anotherOne": true }""");
        var store = new SettingsStore(SettingsPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(new AppSettings { BoldRatio = 0.6 }, result.Settings);
        Assert.Empty(result.Warnings);
        Assert.False(File.Exists(store.BadCopyPath));
    }

    [Fact]
    public void Load_PartialFile_KeepsDefaultsForMissingFields()
    {
        WriteJson("""{ "dimEnabled": true }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(new AppSettings { DimEnabled = true }, result.Settings);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Load_OldSettingsWithoutFade_UsesFadeDefaults()
    {
        WriteJson("""{ "version": 1, "boldRatio": 0.7, "dimEnabled": true, "dimOpacity": 0.3 }""");
        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();
        Assert.False(result.Settings.FadeRestEnabled);
        Assert.Equal(0.4, result.Settings.FadeRestStrength);
        Assert.Equal(0.7, result.Settings.BoldRatio);
        Assert.True(result.Settings.DimEnabled);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Load_OldSettingsWithoutLiveMode_LoadsWithTheSwitchOff()
    {
        // A settings.json of version 0.1.0 and 0.2.0 (T17 added liveMode).
        WriteJson("""{ "version": 1, "enabled": true, "hotkey": "Ctrl+Alt+B", "liveHotkey": "Ctrl+Alt+Shift+B", "liveIntervalMs": 750 }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.False(result.Settings.LiveMode);
        Assert.Equal(750, result.Settings.LiveIntervalMs);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Load_OldSettingsWithoutBoldSyllables_LoadsWithTheSwitchOff()
    {
        // A settings.json of version 0.2.3 and before (T28 added boldSyllables).
        WriteJson("""{ "version": 1, "boldRatio": 0.4, "ocrLanguage": "nl-NL", "liveMode": true }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.False(result.Settings.BoldSyllables);
        Assert.Equal(0.4, result.Settings.BoldRatio);
        Assert.Equal("nl-NL", result.Settings.OcrLanguage);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveThenLoad_BoldSyllables_RoundTripsAsBoldSyllables(bool on)
    {
        new SettingsStore(SettingsPath).Save(new AppSettings { BoldSyllables = on });

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(on, result.Settings.BoldSyllables);
        Assert.Contains($"\"boldSyllables\": {(on ? "true" : "false")}", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SaveThenLoad_LiveMode_RoundTrips(bool liveMode)
    {
        new SettingsStore(SettingsPath).Save(new AppSettings { LiveMode = liveMode });

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(liveMode, result.Settings.LiveMode);
        Assert.Contains($"\"liveMode\": {(liveMode ? "true" : "false")}", File.ReadAllText(SettingsPath), StringComparison.Ordinal);
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData(-1, 0.1)]
    [InlineData(2, 0.8)]
    public void Load_InvalidFadeStrength_ClampsWithWarning(int value, double expected)
    {
        WriteJson($$"""{ "fadeRestEnabled": true, "fadeRestStrength": {{value}} }""");
        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();
        Assert.True(result.Settings.FadeRestEnabled);
        Assert.Equal(expected, result.Settings.FadeRestStrength);
        Assert.Contains("fade strength", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public void Load_OutOfRangeValues_AreClampedWithWarnings()
    {
        WriteJson("""{ "boldRatio": 2, "dimOpacity": 0, "liveIntervalMs": 10 }""");
        var store = new SettingsStore(SettingsPath);

        SettingsLoadResult result = store.Load();

        Assert.Equal(0.9, result.Settings.BoldRatio);
        Assert.Equal(0.05, result.Settings.DimOpacity);
        Assert.Equal(250, result.Settings.LiveIntervalMs);
        Assert.Equal(3, result.Warnings.Count);
        Assert.False(File.Exists(store.BadCopyPath));
    }

    [Theory]
    [InlineData("\"activeWindow\"", CaptureScope.ActiveWindow, 0)]
    [InlineData("\"ACTIVEWINDOW\"", CaptureScope.ActiveWindow, 0)]
    [InlineData("\"MonitorUnderMouse\"", CaptureScope.MonitorUnderMouse, 0)]
    [InlineData("1", CaptureScope.ActiveWindow, 0)]
    [InlineData("\"everywhere\"", CaptureScope.MonitorUnderMouse, 1)]
    [InlineData("\"1\"", CaptureScope.MonitorUnderMouse, 1)]
    [InlineData("7", CaptureScope.MonitorUnderMouse, 1)]
    [InlineData("null", CaptureScope.MonitorUnderMouse, 1)]
    [InlineData("{ \"a\": 1 }", CaptureScope.MonitorUnderMouse, 1)]
    public void Load_ScopeValues_KnownNamesWorkAndUnknownOnesFallBack(string json, CaptureScope expected, int warningCount)
    {
        WriteJson($$"""{ "scope": {{json}}, "enabled": false }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(expected, result.Settings.Scope);
        Assert.False(result.Settings.Enabled);
        Assert.Equal(warningCount, result.Warnings.Count);
    }

    [Fact]
    public void Load_NullTexts_UseDefaultsWithWarnings()
    {
        WriteJson("""{ "hotkey": null, "fontFamily": null, "ocrLanguage": null }""");

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(new AppSettings(), result.Settings);
        Assert.Equal(3, result.Warnings.Count);
    }

    [Fact]
    public void Load_CommentsTrailingCommasAndOtherCase_AreAccepted()
    {
        WriteJson("""
            {
              // Edited by hand.
              "BoldRatio": 0.7,
              "fontfamily": "Arial",
            }
            """);

        SettingsLoadResult result = new SettingsStore(SettingsPath).Load();

        Assert.Equal(new AppSettings { BoldRatio = 0.7, FontFamily = "Arial" }, result.Settings);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void DefaultPath_Always_IsSettingsJsonInTurboSkimmerUnderAppData()
    {
        string expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurboSkimmer", "settings.json");

        Assert.Equal(expected, SettingsStore.DefaultPath());
    }

    [Fact]
    public void Constructor_RelativePath_BecomesFullPathWithBadCopyNextToIt()
    {
        var store = new SettingsStore("settings.json");

        Assert.True(Path.IsPathFullyQualified(store.FilePath));
        Assert.Equal(store.FilePath + ".bad", store.BadCopyPath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_NoPath_Throws(string? path)
    {
        Assert.ThrowsAny<ArgumentException>(() => new SettingsStore(path!));
    }

    private void WriteJson(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
        File.WriteAllText(SettingsPath, json);
    }
}

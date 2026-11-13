using System.IO;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Settings;

public sealed class SettingsEditorTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly FakeLog _log = new();
    private readonly List<(HotkeyGesture Main, HotkeyGesture Live)> _applied = [];
    private readonly List<bool> _autoStart = [];
    private int _unregistered;
    private string FilePath => _folder.Combine("settings.json");
    public void Dispose() => _folder.Dispose();

    [Theory]
    [InlineData("B", "Ctrl+Alt+L", 0.5, "main")]
    [InlineData("Ctrl+Alt+B", "Shift+L", 0.5, "live")]
    [InlineData("Ctrl+Alt+B", "control+alt+b", 0.5, "live")]
    [InlineData("Ctrl+Alt+B", "Ctrl+Alt+L", 1.0, "general")]
    public void Save_InvalidDraft_DoesNotChangeHotkeysOrFile(string main, string live, double ratio, string field)
    {
        SettingsService settings = Service();
        SettingsSaveResult result = Editor(settings).Save(settings.Current with { Hotkey = main, LiveHotkey = live, BoldRatio = ratio });
        Assert.False(result.Success);
        Assert.NotNull(field == "main" ? result.MainError : field == "live" ? result.LiveError : result.Error);
        Assert.Empty(_applied);
        Assert.Empty(_autoStart);
        Assert.False(File.Exists(FilePath));
        Assert.Equal(new AppSettings(), settings.Current);
    }

    [Fact]
    public void Save_ValidDraft_CanonicalizesPersistsAndAppliesAutostartAfterSave()
    {
        SettingsService settings = Service();
        var editor = new SettingsEditor(settings, ApplyOk, () => _unregistered++, enabled =>
        {
            Assert.True(File.Exists(FilePath));
            Assert.True(new SettingsStore(FilePath).Load().Settings.StartWithWindows);
            _autoStart.Add(enabled);
        }, _log);
        bool savingAtChanged = false;
        settings.Changed += (_, _) => savingAtChanged = editor.IsSaving;
        var draft = new AppSettings { Hotkey = "control+alt+k", BoldRatio = 0.7, FontFamily = "Arial",
            OcrLanguage = "en-US", Scope = CaptureScope.ActiveWindow, StartWithWindows = true, DimEnabled = true, DimOpacity = 0.4 };

        Assert.True(editor.Save(draft).Success);

        Assert.True(savingAtChanged);
        Assert.False(editor.IsSaving);
        Assert.Equal("Ctrl+Alt+K", settings.Current.Hotkey);
        Assert.Equal(settings.Current, new SettingsStore(FilePath).Load().Settings);
        Assert.Equal([true], _autoStart);
        Assert.Single(_applied);
    }

    [Fact]
    public void Save_Disabled_AppRemainsDisabledAfterCheckingHotkeys()
    {
        SettingsService settings = Service();
        Assert.True(Editor(settings).Save(new AppSettings { Enabled = false }).Success);
        Assert.Equal(1, _unregistered);
        Assert.False(settings.Current.Enabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_Conflict_RestoresBothOldGesturesAndKeepsFile(bool liveConflict)
    {
        SettingsService settings = Service();
        settings.Save(new AppSettings());
        string before = File.ReadAllText(FilePath);
        var editor = new SettingsEditor(settings, (main, live) =>
        {
            HotkeyApplyResult ok = ApplyOk(main, live);
            return _applied.Count == 1
                ? liveConflict ? ok with { Live = new(live, HotkeyStatus.Conflict, 1409) }
                    : ok with { Main = new(main, HotkeyStatus.Conflict, 1409) }
                : ok;
        }, () => _unregistered++, _autoStart.Add, _log);

        SettingsSaveResult result = editor.Save(new AppSettings { Hotkey = "Ctrl+Alt+K", LiveHotkey = "Ctrl+Alt+L" });

        Assert.False(result.Success);
        Assert.Contains("already in use", (liveConflict ? result.LiveError : result.MainError)!, StringComparison.Ordinal);
        Assert.Equal(2, _applied.Count);
        Assert.Equal(HotkeyGesture.Parse(AppSettings.DefaultHotkey), _applied[1].Main);
        Assert.Equal(HotkeyGesture.Parse(AppSettings.DefaultLiveHotkey), _applied[1].Live);
        Assert.Equal(before, File.ReadAllText(FilePath));
        Assert.Empty(_autoStart);
    }

    [Fact]
    public void Save_UnreadableAtLoad_RequiresConfirmationBeforeAnyChange()
    {
        File.WriteAllText(FilePath, "{\"boldRatio\":0.8}");
        SettingsService settings = Service();
        using (FileStream locked = File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            settings.Load();
        var editor = Editor(settings);

        SettingsSaveResult result = editor.Save(new AppSettings { BoldRatio = 0.6 });

        Assert.True(result.NeedsOverwriteConfirmation);
        Assert.Empty(_applied);
        Assert.Contains("0.8", File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.True(editor.Save(new AppSettings { BoldRatio = 0.6 }, overwriteUnreadable: true).Success);
        Assert.Equal(0.6, new SettingsStore(FilePath).Load().Settings.BoldRatio);
    }

    [Fact]
    public void Save_FileWriteFails_ReportsSessionOnlyAndDoesNotChangeAutostart()
    {
        SettingsService settings = Service();
        settings.Save(new AppSettings());
        using FileStream locked = File.Open(FilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        SettingsSaveResult result = Editor(settings).Save(new AppSettings { BoldRatio = 0.8 });

        Assert.False(result.Success);
        Assert.Contains("could not be saved", result.Error!, StringComparison.Ordinal);
        Assert.Equal(0.8, settings.Current.BoldRatio);
        Assert.Empty(_autoStart);
    }

    [Fact]
    public void Save_RegistryWriteFails_ReportsSavedFileAndAllowsRetry()
    {
        SettingsService settings = Service();
        var editor = new SettingsEditor(settings, ApplyOk, () => { }, _ => throw new UnauthorizedAccessException(), _log);
        SettingsSaveResult result = editor.Save(new AppSettings { StartWithWindows = true });
        Assert.False(result.Success);
        Assert.Contains("Start with Windows could not be changed", result.Error!, StringComparison.Ordinal);
        Assert.True(new SettingsStore(FilePath).Load().Settings.StartWithWindows);
        Assert.True(Editor(settings).Save(settings.Current).Success);
    }

    private SettingsService Service() => new(new SettingsStore(FilePath), _log, _ => { });
    private SettingsEditor Editor(SettingsService settings) => new(settings, ApplyOk, () => _unregistered++, _autoStart.Add, _log);
    private HotkeyApplyResult ApplyOk(HotkeyGesture main, HotkeyGesture live)
    {
        _applied.Add((main, live));
        return new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0));
    }
}

using System.IO;
using System.Windows;
using System.Windows.Controls;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Privacy;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Privacy;

[Collection(XamlCollection.Name)]
public sealed class PrivacyWindowTests
{
    [Fact]
    public void Open_PrivacySection_ShowsAccountWarningLabelsHintsAndCurrentState()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry();
            foreach (var setting in PrivacyOptions.All[2].Settings)
                registry.Values[setting] = PrivacyValue.DWord(setting.PrivateValue);
            using var rig = new WindowRig(folder, registry);
            var window = rig.Window;
            Assert.Equal("Privacy (Windows settings for your account)", Text(window, "PrivacyHeading"));
            string warning = Text(window, "PrivacyWarning");
            Assert.Contains("whole Windows account on this PC", warning, StringComparison.Ordinal);
            Assert.Contains("every program", warning, StringComparison.Ordinal);
            Assert.Contains("never sends anything", warning, StringComparison.Ordinal);
            Assert.Contains("your screen and its text always stay on this PC, with or without these options", warning, StringComparison.Ordinal);
            Assert.Contains("extra safety step", warning, StringComparison.Ordinal);
            Assert.Equal(Visibility.Visible, ((TextBlock)window.FindName("PrivacyWarning")).Visibility);
            Assert.Equal("Turn off Windows error reports for all programs", Box(window, "PrivacyErrorReports").Content);
            Assert.Equal("Do not let Windows use diagnostic data for tips and ads",
                ((TextBlock)Box(window, "PrivacyDiagnosticTips").Content).Text);
            Assert.Equal("Do not send what I type and write to Microsoft", Box(window, "PrivacyTypingWriting").Content);
            Assert.Contains("stops sending error reports", Text(window, "PrivacyErrorReportsHint"), StringComparison.Ordinal);
            Assert.Contains("stops using diagnostic data", Text(window, "PrivacyDiagnosticTipsHint"), StringComparison.Ordinal);
            Assert.Contains("stops collecting typing and handwriting", Text(window, "PrivacyTypingWritingHint"), StringComparison.Ordinal);
            Assert.Contains("administrator rights", Text(window, "DiagnosticSettingsHint"), StringComparison.Ordinal);
            Assert.Contains("Send optional diagnostic data", Text(window, "DiagnosticSettingsHint"), StringComparison.Ordinal);
            Assert.False(Box(window, "PrivacyErrorReports").IsChecked);
            Assert.False(Box(window, "PrivacyDiagnosticTips").IsChecked);
            Assert.True(Box(window, "PrivacyTypingWriting").IsChecked);
            Assert.False(window.IsVisible);
            Assert.Equal(0, registry.Transactions);
        });
    }

    [Fact]
    public void DefaultsAndCancel_ChangedPrivacyBoxes_WriteNothingAndKeepDraftUntilCancel()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry();
            using var rig = new WindowRig(folder, registry);
            Box(rig.Window, "PrivacyTypingWriting").IsChecked = true;
            ClickFooter(rig.Window, 0);
            Assert.True(Box(rig.Window, "PrivacyTypingWriting").IsChecked);
            Assert.Equal(0, registry.Transactions);
            ClickFooter(rig.Window, 2);
            Assert.True(rig.Closed);
            Assert.Equal(0, registry.Transactions);
            Assert.Empty(Directory.GetFiles(folder.Path, "privacy-*"));
        });
    }

    [Fact]
    public void Save_OneChangedBox_WritesOnlyThatBoxAndCloses()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry();
            using var rig = new WindowRig(folder, registry);
            Box(rig.Window, "PrivacyDiagnosticTips").IsChecked = true;
            ClickFooter(rig.Window, 1);
            Assert.True(rig.Closed);
            Assert.Equal(PrivacyOptions.All[1].Settings[0], Assert.Single(registry.Values).Key);
            Assert.Equal(PrivacyValue.DWord(0), Assert.Single(registry.Values).Value);
        });
    }

    [Fact]
    public void Save_WriteFails_ShowsErrorKeepsWindowOpenAndRetrySucceeds()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry { FailWrite = 3 };
            using var rig = new WindowRig(folder, registry);
            Box(rig.Window, "PrivacyTypingWriting").IsChecked = true;
            ClickFooter(rig.Window, 1);
            Assert.False(rig.Closed);
            Assert.Equal(PrivacySession.SaveError, Text(rig.Window, "SaveError"));
            Assert.Empty(registry.Values);
            registry.FailWrite = null;
            ClickFooter(rig.Window, 1);
            Assert.True(rig.Closed);
            Assert.Equal(4, registry.Values.Count);
        });
    }

    [Fact]
    public void Save_ClearedBoxWithInvalidBackupFile_ShowsNoErrorDeletesValuesAndFile()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-typing-writing.json");
        File.WriteAllText(path, "secret-backup-content: not JSON");
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry();
            foreach (var setting in PrivacyOptions.All[2].Settings)
                registry.Values[setting] = PrivacyValue.DWord(setting.PrivateValue);
            using var rig = new WindowRig(folder, registry);
            Assert.True(Box(rig.Window, "PrivacyTypingWriting").IsChecked);
            Box(rig.Window, "PrivacyTypingWriting").IsChecked = false;
            ClickFooter(rig.Window, 1);
            Assert.True(rig.Closed);
            Assert.Equal("", Text(rig.Window, "SaveError"));
            Assert.All(PrivacyOptions.All[2].Settings, setting => Assert.Null(registry.Read(setting)));
            Assert.False(File.Exists(path));
            var entry = Assert.Single(rig.Log.Entries);
            Assert.Contains("typing-writing", entry.Message, StringComparison.Ordinal);
            Assert.DoesNotContain("secret", entry.Message, StringComparison.Ordinal);
            Assert.Null(entry.Error);
        });
    }

    [Fact]
    public void Save_ClearedBoxWithLockedBackupFile_ShowsTheSaveErrorAndKeepsValues()
    {
        using var folder = new TempFolder();
        string path = folder.Combine("privacy-typing-writing.json");
        File.WriteAllText(path, "[null,null,null,null]");
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry();
            foreach (var setting in PrivacyOptions.All[2].Settings)
                registry.Values[setting] = PrivacyValue.DWord(setting.PrivateValue);
            using var rig = new WindowRig(folder, registry);
            Box(rig.Window, "PrivacyTypingWriting").IsChecked = false;
            using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
                ClickFooter(rig.Window, 1);
            Assert.False(rig.Closed);
            Assert.Equal(PrivacySession.SaveError, Text(rig.Window, "SaveError"));
            Assert.True(PrivacyOptions.IsSelected(PrivacyOptions.All[2],
                PrivacyOptions.All[2].Settings.Select(registry.Read).ToArray()));
            Assert.Equal("[null,null,null,null]", File.ReadAllText(path));
        });
    }

    [Fact]
    public void Open_ReadFails_DisablesPrivacyAndAllowsOtherSettings()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var registry = new MemoryPrivacyRegistry { FailRead = true };
            using var rig = new WindowRig(folder, registry);
            Assert.False(((StackPanel)rig.Window.FindName("PrivacyControls")).IsEnabled);
            Assert.Contains("could not be read", Text(rig.Window, "PrivacyLoadError"), StringComparison.Ordinal);
            ClickFooter(rig.Window, 1);
            Assert.True(rig.Closed);
            Assert.Equal(0, registry.Transactions);
        });
    }

    [Fact]
    public void DiagnosticsButton_Click_UsesInjectedLauncherAndHandlesFailure()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            using var rig = new WindowRig(folder, new MemoryPrivacyRegistry());
            var button = (Button)rig.Window.FindName("OpenDiagnosticSettings");
            Assert.Equal("Open Windows diagnostic settings", button.Content);
            int calls = 0;
            rig.Window.OpenDiagnostics = () => calls++;
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(1, calls);
            rig.Window.OpenDiagnostics = () => throw new InvalidOperationException();
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("Windows Settings could not open", Text(rig.Window, "SaveError"), StringComparison.Ordinal);
            Assert.False(rig.Closed);
        });
    }

    private static string Text(SettingsWindow window, string name) => ((TextBlock)window.FindName(name)).Text;
    private static CheckBox Box(SettingsWindow window, string name) => (CheckBox)window.FindName(name);
    private static void ClickFooter(SettingsWindow window, int index)
    {
        var footer = (StackPanel)((Grid)window.Content).Children[1];
        ((Button)((WrapPanel)footer.Children[1]).Children[index]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private sealed class WindowRig : IDisposable
    {
        private readonly HotkeyService _hotkeys = new();
        public SettingsWindow Window { get; }
        public FakeLog Log { get; } = new();
        public bool Closed { get; private set; }
        public WindowRig(TempFolder folder, MemoryPrivacyRegistry registry)
        {
            var log = Log;
            var settings = new SettingsService(new SettingsStore(folder.Combine("settings.json")), log);
            settings.Load();
            var editor = new SettingsEditor(settings,
                (main, live) => new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0)),
                () => { }, _ => { }, log);
            Window = new SettingsWindow(settings, editor, _hotkeys, log, [],
                new PrivacySession(registry, new PrivacyBackupStore(folder.Path), log));
            Window.Closed += (_, _) => Closed = true;
        }
        public void Dispose()
        {
            Window.Close();
            _hotkeys.Dispose();
        }
    }
}

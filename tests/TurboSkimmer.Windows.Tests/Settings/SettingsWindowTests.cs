using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using TurboSkimmer.Bolding;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Settings;

public sealed class SettingsWindowTests
{
    [Fact]
    public void LoadDraft_RatioAndFontChange_UpdatesPreviewWithoutShowingWindow()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var log = new FakeLog();
            var settings = new SettingsService(new SettingsStore(folder.Combine("settings.json")), log);
            using var hotkeys = new HotkeyService();
            var editor = new SettingsEditor(settings, hotkeys.Apply, hotkeys.UnregisterAll, _ => { }, log);
            var window = new SettingsWindow(settings, editor, hotkeys, log, []);
            try
            {
                var preview = (TextBlock)window.FindName("Preview");
                var ratio = (Slider)window.FindName("Ratio");
                var font = (ComboBox)window.FindName("FontChoice");
                ratio.Value = 0.1;
                string first = BoldText(preview);
                ratio.Value = 0.9;
                Assert.NotEqual(first, BoldText(preview));
                Assert.StartsWith(BoldSplitter.Split("Reading", 0.9).Bold, BoldText(preview), StringComparison.Ordinal);
                font.SelectedItem = "Arial";
                Assert.Equal("Arial", preview.FontFamily.Source);
                Assert.False(window.IsVisible);
                Assert.Empty(hotkeys.RegisteredGestures);
                Assert.Contains("Windows Settings", ((TextBlock)window.FindName("LanguageNote")).Text, StringComparison.Ordinal);

                var draft = new AppSettings { BoldRatio = 0.65, FontFamily = "Arial", DimEnabled = true,
                    DimOpacity = 0.4, Scope = CaptureScope.ActiveWindow, StartWithWindows = true };
                window.LoadDraft(draft);
                Assert.Equal(draft, window.ReadDraft());
                window.LoadDraft(new AppSettings());
                Assert.Equal(new AppSettings(), window.ReadDraft());
                Assert.False(System.IO.File.Exists(settings.FilePath));
            }
            finally { window.Close(); }
        });
    }

    private static string BoldText(TextBlock preview) => string.Concat(preview.Inlines.OfType<Run>()
        .Where(run => run.FontWeight == FontWeights.Bold).Select(run => run.Text));
}

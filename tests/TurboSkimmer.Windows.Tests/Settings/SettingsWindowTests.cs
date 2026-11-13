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
    [Theory]
    [InlineData(672)]
    [InlineData(728)]
    public void Layout_ShortWorkArea_KeepsButtonsVisibleAndFieldsScrollable(double workAreaHeight)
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
                Assert.Equal(SystemParameters.WorkArea.Height, window.MaxHeight);
                Assert.NotNull(window.Icon);
                Assert.True(window.Height <= window.MaxHeight);

                // Reserve space for the title bar; arrange only the content, without creating a visible window.
                var content = (Grid)window.Content;
                var size = new Size(600, workAreaHeight - 40);
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();

                var fields = Assert.IsType<ScrollViewer>(content.Children[0]);
                Assert.True(fields.ExtentHeight > fields.ViewportHeight);
                var footer = Assert.IsType<StackPanel>(content.Children[1]);
                var buttons = Assert.IsType<WrapPanel>(footer.Children[1]);
                Assert.Equal(3, buttons.Children.Count);
                foreach (Button button in buttons.Children)
                {
                    Rect bounds = button.TransformToAncestor(content)
                        .TransformBounds(new Rect(button.RenderSize));
                    Assert.True(bounds.Height > 0);
                    Assert.InRange(bounds.Top, 0, content.RenderSize.Height);
                    Assert.InRange(bounds.Bottom, 0, content.RenderSize.Height + 0.001);
                }
                Assert.False(window.IsVisible);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void LoadDraft_DifferentCase_SelectsMatchingFontAndLanguage()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var log = new FakeLog();
            var settings = new SettingsService(new SettingsStore(folder.Combine("settings.json")), log);
            using var hotkeys = new HotkeyService();
            var editor = new SettingsEditor(settings, hotkeys.Apply, hotkeys.UnregisterAll, _ => { }, log);
            var window = new SettingsWindow(settings, editor, hotkeys, log, [new("en-US", "English (United States)")]);
            try
            {
                window.LoadDraft(new AppSettings { FontFamily = "arial", OcrLanguage = "en-us" });

                AppSettings draft = window.ReadDraft();
                Assert.Equal("Arial", draft.FontFamily);
                Assert.Equal("en-US", draft.OcrLanguage);
                Assert.False(window.IsVisible);
            }
            finally { window.Close(); }
        });
    }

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

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using TurboSkimmer.Bolding;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Settings;

[Collection(XamlCollection.Name)]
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

    [Fact]
    public void FadeControls_EditSaveCancelAndDefaults_KeepExpectedValues()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var log = new FakeLog();
            var store = new SettingsStore(folder.Combine("settings.json"));
            store.Save(new AppSettings { FadeRestEnabled = true, FadeRestStrength = 0.8 });
            var settings = new SettingsService(store, log);
            settings.Load();
            using var hotkeys = new HotkeyService();
            // Exercise the real save workflow without registering hotkeys or changing the registry.
            var editor = new SettingsEditor(settings,
                (main, live) => new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0)),
                () => { }, _ => { }, log);
            var window = new SettingsWindow(settings, editor, hotkeys, log, []);
            try
            {
                var enabled = (CheckBox)window.FindName("FadeRestEnabled");
                var strength = (Slider)window.FindName("FadeStrength");
                var preview = (TextBlock)window.FindName("Preview");
                Assert.True(enabled.IsChecked);
                Assert.Equal(0.8, strength.Value);
                Assert.True(strength.IsEnabled);
                Color strong = ((SolidColorBrush)preview.Inlines.OfType<Run>().ElementAt(2).Foreground).Color;
                strength.Value = 0.1;
                Color weak = ((SolidColorBrush)preview.Inlines.OfType<Run>().ElementAt(2).Foreground).Color;
                Assert.NotEqual(strong, weak);
                Assert.Equal(preview.Foreground, preview.Inlines.OfType<Run>().ElementAt(1).Foreground);
                Assert.True(editor.Save(window.ReadDraft()).Success);
                Assert.True(store.Load().Settings.FadeRestEnabled);
                Assert.Equal(0.1, store.Load().Settings.FadeRestStrength);

                enabled.IsChecked = false;
                Assert.False(strength.IsEnabled);
                Assert.Equal(preview.Foreground, preview.Inlines.OfType<Run>().ElementAt(2).Foreground);
                Assert.True(editor.Save(window.ReadDraft()).Success);
                Assert.False(store.Load().Settings.FadeRestEnabled);

                enabled.IsChecked = true;
                strength.Value = 0.8;
                var footer = (StackPanel)((Grid)window.Content).Children[1];
                var buttons = (WrapPanel)footer.Children[1];
                ((Button)buttons.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(enabled.IsChecked);
                Assert.False(strength.IsEnabled);
                Assert.Equal(0.4, strength.Value);
                Assert.Equal(0.1, store.Load().Settings.FadeRestStrength);

                enabled.IsChecked = true;
                ((Button)buttons.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(store.Load().Settings.FadeRestEnabled);
                Assert.Equal(0.1, store.Load().Settings.FadeRestStrength);
                Assert.False(window.IsVisible);
                Assert.Empty(hotkeys.RegisteredGestures);
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void LiveModeCheckBox_LoadSaveDefaultsAndCancel_HandleTheSwitch()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var log = new FakeLog();
            var store = new SettingsStore(folder.Combine("settings.json"));
            store.Save(new AppSettings { LiveMode = true });
            var settings = new SettingsService(store, log);
            settings.Load();
            using var hotkeys = new HotkeyService();
            // The real save workflow, without hotkey registration or registry changes.
            var editor = new SettingsEditor(settings,
                (main, live) => new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0)),
                () => { }, _ => { }, log);
            var window = new SettingsWindow(settings, editor, hotkeys, log, []);
            try
            {
                var liveMode = (CheckBox)window.FindName("LiveMode");
                var footer = (StackPanel)((Grid)window.Content).Children[1];
                var buttons = (WrapPanel)footer.Children[1];
                Assert.Equal("Li_ve mode (keep the bold text up to date)", liveMode.Content);
                Assert.True(liveMode.IsChecked);

                // Save: the switch goes off in the file and in memory.
                liveMode.IsChecked = false;
                ((Button)buttons.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(store.Load().Settings.LiveMode);
                Assert.False(settings.Current.LiveMode);

                // Restore defaults: unchecked (the default), nothing saved yet.
                window = new SettingsWindow(settings, editor, hotkeys, log, []);
                liveMode = (CheckBox)window.FindName("LiveMode");
                liveMode.IsChecked = true;
                Assert.True(window.ReadDraft().LiveMode);
                footer = (StackPanel)((Grid)window.Content).Children[1];
                buttons = (WrapPanel)footer.Children[1];
                ((Button)buttons.Children[0]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(liveMode.IsChecked);

                // Cancel: a checked box is not saved.
                liveMode.IsChecked = true;
                ((Button)buttons.Children[2]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.False(store.Load().Settings.LiveMode);
                Assert.False(settings.Current.LiveMode);
                Assert.False(window.IsVisible);
                Assert.Empty(hotkeys.RegisteredGestures);
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T19: the hotkey or the tray item turns the switch on while the window is open. The checkbox follows
    /// it, and Save in the window keeps the new value. Before T19, Save wrote the old value back.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LiveModeCheckBox_SwitchChangedWhileOpen_FollowsTheSwitchAndSaveKeepsIt(bool before)
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (SettingsService settings, SettingsStore store, SettingsWindow window) = OpenWithLiveMode(folder, before);
            try
            {
                var liveMode = (CheckBox)window.FindName("LiveMode");
                Assert.Equal(before, liveMode.IsChecked);

                // What AppHost.ToggleLiveSwitch does for Ctrl+Alt+Shift+B and the tray item.
                settings.Save(settings.Current with { LiveMode = !before });
                Assert.Equal(!before, liveMode.IsChecked);
                Assert.Equal(!before, window.ReadDraft().LiveMode);

                ClickFooterButton(window, 1);
                Assert.Equal(!before, store.Load().Settings.LiveMode);
                Assert.Equal(!before, settings.Current.LiveMode);
                Assert.False(window.IsVisible);

                // The closed window no longer follows the switch.
                settings.Save(settings.Current with { LiveMode = before });
                Assert.Equal(!before, liveMode.IsChecked);
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T19: the user changed the checkbox. A save of another setting (the tray item "Enabled") keeps the
    /// user's choice. A later switch change wins over it, because it is the last action.</summary>
    [Fact]
    public void LiveModeCheckBox_UserChangedIt_OtherSavesKeepItAndTheLastSwitchChangeWins()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (SettingsService settings, SettingsStore store, SettingsWindow window) = OpenWithLiveMode(folder, false);
            try
            {
                var liveMode = (CheckBox)window.FindName("LiveMode");
                liveMode.IsChecked = true;

                // The tray item "Enabled" saves Enabled two times. The user's choice (on) stays.
                settings.Save(settings.Current with { Enabled = false });
                settings.Save(settings.Current with { Enabled = true });
                Assert.True(liveMode.IsChecked);
                Assert.True(window.ReadDraft().LiveMode);

                // The tray item "Live mode" turns the switch on, then off. The box shows each change.
                settings.Save(settings.Current with { LiveMode = true });
                Assert.True(liveMode.IsChecked);
                settings.Save(settings.Current with { LiveMode = false });
                Assert.False(liveMode.IsChecked);

                ClickFooterButton(window, 1);
                Assert.False(store.Load().Settings.LiveMode);
                Assert.False(settings.Current.LiveMode);
            }
            finally { window.Close(); }
        });
    }

    private static (SettingsService Settings, SettingsStore Store, SettingsWindow Window) OpenWithLiveMode(
        TempFolder folder, bool liveMode)
    {
        var log = new FakeLog();
        var store = new SettingsStore(folder.Combine("settings.json"));
        store.Save(new AppSettings { LiveMode = liveMode });
        var settings = new SettingsService(store, log);
        settings.Load();
        var hotkeys = new HotkeyService();
        // The real save workflow, without hotkey registration or registry changes.
        var editor = new SettingsEditor(settings,
            (main, live) => new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0)),
            () => { }, _ => { }, log);
        var window = new SettingsWindow(settings, editor, hotkeys, log, []);
        window.Closed += (_, _) => hotkeys.Dispose();
        return (settings, store, window);
    }

    /// <summary>Clicks a footer button: 0 is Restore defaults, 1 is Save, 2 is Cancel.</summary>
    private static void ClickFooterButton(SettingsWindow window, int index)
    {
        var footer = (StackPanel)((Grid)window.Content).Children[1];
        var buttons = (WrapPanel)footer.Children[1];
        ((Button)buttons.Children[index]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static string BoldText(TextBlock preview) => string.Concat(preview.Inlines.OfType<Run>()
        .Where(run => run.FontWeight == FontWeights.Bold).Select(run => run.Text));
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using TurboSkimmer.Bolding;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Ocr;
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

    /// <summary>The hint of "Bold whole syllables" (T28 task text).</summary>
    private const string SyllablesHint =
        "The bold part of each word ends at a syllable break, as close as possible to the bold ratio. Works for English " +
        "and Dutch text. Turbo Skimmer uses the rules of the OCR language: for Dutch text, add Dutch in Windows Settings " +
        "> Time & language > Language & region, and choose Dutch as the OCR language. With other OCR languages, the " +
        "normal bold ratio is used.";

    /// <summary>The installed OCR languages of the syllable tests.</summary>
    private static readonly OcrLanguageOption[] Installed =
    [
        new("en-US", "English (United States)"),
        new("nl-NL", "Dutch (Netherlands)"),
        new("de-DE", "German (Germany)"),
    ];

    /// <summary>T28: the checkbox is below the bold ratio and its preview, with the hint and the note below it.</summary>
    [Fact]
    public void BoldSyllablesCheckBox_BelowTheBoldRatio_HasTheTextAndTheHint()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (_, _, SettingsWindow window) = Open(folder, new AppSettings(), Installed);
            try
            {
                var box = (CheckBox)window.FindName("BoldSyllables");
                var hint = (TextBlock)window.FindName("BoldSyllablesHint");
                var note = (TextBlock)window.FindName("SyllableNote");
                Assert.Equal("Bold whole s_yllables", box.Content);
                Assert.False(box.IsChecked);
                Assert.Equal(SyllablesHint, hint.Text);
                Assert.Contains("choose Dutch as the OCR language", hint.Text, StringComparison.Ordinal);

                var panel = (StackPanel)box.Parent;
                int ratio = panel.Children.IndexOf((UIElement)((Slider)window.FindName("Ratio")).Parent);
                int preview = panel.Children.IndexOf((UIElement)((TextBlock)window.FindName("Preview")).Parent);
                int checkbox = panel.Children.IndexOf(box);
                Assert.True(ratio >= 0 && ratio < preview && preview < checkbox, $"ratio {ratio}, preview {preview}, checkbox {checkbox}");
                Assert.Equal(checkbox + 1, panel.Children.IndexOf(hint));
                Assert.Equal(checkbox + 2, panel.Children.IndexOf(note));
                Assert.Equal(checkbox + 3, panel.Children.IndexOf((CheckBox)window.FindName("FadeRestEnabled")));
                Assert.False(window.IsVisible);
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T28: the option loads, saves, goes back to off with Restore defaults, and Cancel does not save it.</summary>
    [Fact]
    public void BoldSyllablesCheckBox_LoadSaveDefaultsAndCancel_HandleTheOption()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (SettingsService settings, SettingsStore store, SettingsWindow window) =
                Open(folder, new AppSettings { BoldSyllables = true }, Installed);
            try
            {
                // Load: checked. Save with the box unchecked: off in the file and in memory.
                var box = (CheckBox)window.FindName("BoldSyllables");
                Assert.True(box.IsChecked);
                Assert.True(window.ReadDraft().BoldSyllables);
                box.IsChecked = false;
                ClickFooterButton(window, 1);
                Assert.False(store.Load().Settings.BoldSyllables);
                Assert.False(settings.Current.BoldSyllables);

                // Save with the box checked: on.
                window = Reopen(window, settings);
                box = (CheckBox)window.FindName("BoldSyllables");
                Assert.False(box.IsChecked);
                box.IsChecked = true;
                ClickFooterButton(window, 1);
                Assert.True(store.Load().Settings.BoldSyllables);
                Assert.True(settings.Current.BoldSyllables);

                // Restore defaults: unchecked (the default), nothing saved yet. Cancel: nothing saved.
                window = Reopen(window, settings);
                box = (CheckBox)window.FindName("BoldSyllables");
                Assert.True(box.IsChecked);
                ClickFooterButton(window, 0);
                Assert.False(box.IsChecked);
                Assert.False(window.ReadDraft().BoldSyllables);
                Assert.True(store.Load().Settings.BoldSyllables);
                ClickFooterButton(window, 2);
                Assert.True(store.Load().Settings.BoldSyllables);
                Assert.True(settings.Current.BoldSyllables);
                Assert.False(window.IsVisible);
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T28: the note "Not available for ..." shows for an OCR language without syllable rules, also when
    /// "auto" reads such a language. It does not depend on the checkbox.</summary>
    [Theory]
    [InlineData("en-US", null, "")]
    [InlineData("nl-NL", null, "")]
    [InlineData("de-DE", null, "Not available for German (Germany): the normal bold ratio is used.")]
    [InlineData("auto", "en-GB", "")]
    [InlineData("auto", "nl-BE", "")]
    [InlineData("auto", "de-DE", "Not available for German (Germany): the normal bold ratio is used.")]
    [InlineData("auto", "ja", "Not available for Japanese: the normal bold ratio is used.")]
    [InlineData("auto", null, "")]
    public void SyllableNote_ChosenOcrLanguage_SaysNotAvailableOnlyWithoutSyllableRules(string chosen, string? auto, string expected)
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (_, _, SettingsWindow window) = Open(folder, new AppSettings { OcrLanguage = chosen }, Installed, AutoOption(auto));
            try
            {
                var note = (TextBlock)window.FindName("SyllableNote");
                var box = (CheckBox)window.FindName("BoldSyllables");
                foreach (bool on in new[] { false, true })
                {
                    box.IsChecked = on;
                    Assert.Equal(expected, note.Text);
                    Assert.Equal(expected.Length > 0 ? Visibility.Visible : Visibility.Collapsed, note.Visibility);
                }
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T28: the note follows a new choice in the OCR language box at once.</summary>
    [Fact]
    public void SyllableNote_OcrLanguageChangedInTheWindow_FollowsTheChoice()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (_, _, SettingsWindow window) = Open(folder, new AppSettings { OcrLanguage = "en-US" }, Installed, AutoOption("de-DE"));
            try
            {
                var note = (TextBlock)window.FindName("SyllableNote");
                var language = (ComboBox)window.FindName("LanguageChoice");
                Assert.Empty(note.Text);
                language.SelectedValue = "de-DE";
                Assert.Equal("Not available for German (Germany): the normal bold ratio is used.", note.Text);
                language.SelectedValue = "nl-NL";
                Assert.Empty(note.Text);
                Assert.Equal(Visibility.Collapsed, note.Visibility);
                language.SelectedValue = AppSettings.AutoOcrLanguage;
                Assert.Equal("Not available for German (Germany): the normal bold ratio is used.", note.Text);
                Assert.Equal(AppSettings.AutoOcrLanguage, window.ReadDraft().OcrLanguage);
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T28: the preview bolds whole syllables with the rules of the chosen OCR language when the box is
    /// checked, and shows the R10 result when it is not checked or when the language has no rules. A Dutch OCR language
    /// shows a Dutch sentence.</summary>
    [Theory]
    [InlineData("en-US", null, SyllableLanguage.English)]
    [InlineData("nl-NL", null, SyllableLanguage.Dutch)]
    [InlineData("de-DE", null, SyllableLanguage.None)]
    [InlineData("auto", "en-GB", SyllableLanguage.English)]
    [InlineData("auto", "nl-BE", SyllableLanguage.Dutch)]
    [InlineData("auto", "de-DE", SyllableLanguage.None)]
    [InlineData("auto", null, SyllableLanguage.None)]
    public void Preview_BoldSyllables_FollowsTheCheckBoxAndTheOcrLanguage(string chosen, string? auto, SyllableLanguage expected)
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (_, _, SettingsWindow window) =
                Open(folder, new AppSettings { OcrLanguage = chosen, BoldRatio = 0.5 }, Installed, AutoOption(auto));
            try
            {
                var preview = (TextBlock)window.FindName("Preview");
                var box = (CheckBox)window.FindName("BoldSyllables");
                string sentence = expected == SyllableLanguage.Dutch ? SettingsWindow.DutchPreviewText : SettingsWindow.PreviewText;
                string[] words = sentence.Split(' ');
                string[] r10 = [.. words.Select(word => BoldSplitter.Split(word, 0.5).Bold)];
                string[] syllables = [.. words.Select(word => BoldSplitter.Split(word, 0.5, expected).Bold)];

                Assert.Equal(sentence + " ", PreviewText(preview));
                Assert.Equal(r10, BoldParts(preview));
                box.IsChecked = true;
                Assert.Equal(sentence + " ", PreviewText(preview));
                Assert.Equal(syllables, BoldParts(preview));
                Assert.Equal(expected != SyllableLanguage.None, !r10.SequenceEqual(syllables));
                box.IsChecked = false;
                Assert.Equal(r10, BoldParts(preview));
            }
            finally { window.Close(); }
        });
    }

    /// <summary>T28: with the box checked, a new bold ratio moves the bold part to the syllable break closest to it.</summary>
    [Fact]
    public void Preview_BoldSyllablesOnAndRatioChanged_UsesTheNewRatio()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            (_, _, SettingsWindow window) =
                Open(folder, new AppSettings { OcrLanguage = "en-US", BoldRatio = 0.4, BoldSyllables = true }, Installed);
            try
            {
                var preview = (TextBlock)window.FindName("Preview");
                var ratio = (Slider)window.FindName("Ratio");
                string[] words = SettingsWindow.PreviewText.Split(' ');
                Assert.Equal(words.Select(word => BoldSplitter.Split(word, 0.4, SyllableLanguage.English).Bold), BoldParts(preview));
                ratio.Value = 0.7;
                Assert.Equal(words.Select(word => BoldSplitter.Split(word, 0.7, SyllableLanguage.English).Bold), BoldParts(preview));
            }
            finally { window.Close(); }
        });
    }

    private static OcrLanguageOption? AutoOption(string? tag) => tag switch
    {
        null => null,
        "en-GB" => new(tag, "English (United Kingdom)"),
        "nl-BE" => new(tag, "Dutch (Belgium)"),
        "de-DE" => new(tag, "German (Germany)"),
        "ja" => new(tag, "Japanese"),
        _ => throw new ArgumentOutOfRangeException(nameof(tag), tag, "No display name for this tag."),
    };

    private static (SettingsService Settings, SettingsStore Store, SettingsWindow Window) OpenWithLiveMode(
        TempFolder folder, bool liveMode) => Open(folder, new AppSettings { LiveMode = liveMode }, []);

    /// <summary>Saves <paramref name="saved"/>, loads it and makes a window with the real save workflow, without hotkey
    /// registration or registry changes. The window is not shown.</summary>
    private static (SettingsService Settings, SettingsStore Store, SettingsWindow Window) Open(
        TempFolder folder, AppSettings saved, IReadOnlyList<OcrLanguageOption> languages, OcrLanguageOption? autoLanguage = null)
    {
        var log = new FakeLog();
        var store = new SettingsStore(folder.Combine("settings.json"));
        store.Save(saved);
        var settings = new SettingsService(store, log);
        settings.Load();
        return (settings, store, NewWindow(settings, languages, autoLanguage));
    }

    /// <summary>A new window on the same settings, after the old one closed.</summary>
    private static SettingsWindow Reopen(SettingsWindow closed, SettingsService settings)
    {
        Assert.False(closed.IsVisible);
        closed.Close();
        return NewWindow(settings, Installed, null);
    }

    private static SettingsWindow NewWindow(SettingsService settings, IReadOnlyList<OcrLanguageOption> languages,
        OcrLanguageOption? autoLanguage)
    {
        var log = new FakeLog();
        var hotkeys = new HotkeyService();
        var editor = new SettingsEditor(settings,
            (main, live) => new(new(main, HotkeyStatus.Ok, 0), new(live, HotkeyStatus.Ok, 0)),
            () => { }, _ => { }, log);
        var window = new SettingsWindow(settings, editor, hotkeys, log, languages, autoLanguage: autoLanguage);
        window.Closed += (_, _) => hotkeys.Dispose();
        return window;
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

    /// <summary>The bold part of each preview word: the preview has three runs per word (lead, bold, rest).</summary>
    private static string[] BoldParts(TextBlock preview) =>
        [.. preview.Inlines.OfType<Run>().Where((_, index) => index % 3 == 1).Select(run => run.Text)];

    private static string PreviewText(TextBlock preview) => string.Concat(preview.Inlines.OfType<Run>().Select(run => run.Text));
}

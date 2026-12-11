using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TurboSkimmer.Bolding;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Imaging;
using TurboSkimmer.Ocr;
using TurboSkimmer.Privacy;
using System.Diagnostics;

namespace TurboSkimmer.Settings;

internal partial class SettingsWindow : Window
{
    private readonly SettingsService _settings;
    private readonly SettingsEditor _editor;
    private readonly HotkeyService _hotkeys;
    private readonly IErrorLog _log;
    private readonly PrivacySession? _privacy;
    private readonly OcrLanguageOption? _autoLanguage;
    internal Action OpenDiagnostics { get; set; } = () =>
        Process.Start(new ProcessStartInfo("ms-settings:privacy-feedback") { UseShellExecute = true });
    private bool _ready;

    /// <summary>Makes the window with a draft of the current settings. It does not show it.</summary>
    /// <remarks><paramref name="autoLanguage"/> is the language that OCR reads with the setting "auto"
    /// (<see cref="OcrService.GetAutoLanguage"/>), or null when it is not known. "Bold whole syllables" uses it for
    /// "auto" (R31).</remarks>
    public SettingsWindow(SettingsService settings, SettingsEditor editor, HotkeyService hotkeys,
        IErrorLog log, IReadOnlyList<OcrLanguageOption> languages, PrivacySession? privacy = null,
        OcrLanguageOption? autoLanguage = null)
    {
        _settings = settings;
        _editor = editor;
        _hotkeys = hotkeys;
        _log = log;
        _privacy = privacy;
        _autoLanguage = autoLanguage;
        InitializeComponent();
        Icon = Assets.AppIcons.LoadWindowIcon();
        MaxHeight = SystemParameters.WorkArea.Height;
        MinHeight = Math.Min(MinHeight, MaxHeight);
        Height = Math.Min(Height, MaxHeight);
        FontChoice.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source)
            .Append(settings.Current.FontFamily).Append(AppSettings.DefaultFontFamily).Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase).ToArray();
        var options = new List<OcrLanguageOption> { new(AppSettings.AutoOcrLanguage, "Automatic (Windows language)") };
        options.AddRange(languages.OrderBy(l => l.DisplayName, StringComparer.CurrentCultureIgnoreCase));
        if (!options.Any(l => l.Tag.Equals(settings.Current.OcrLanguage, StringComparison.OrdinalIgnoreCase)))
            options.Add(new(settings.Current.OcrLanguage, settings.Current.OcrLanguage + " (not installed)"));
        LanguageChoice.ItemsSource = options;
        LanguageNote.Text = languages.Count == 0
            ? "No text recognition language is installed. In Windows Settings, open Time & language > Language & region, add a language and install its language features. Then reopen this window."
            : string.Empty;
        _ready = true;
        LoadDraft(settings.Current);
        LoadPrivacy();
        settings.Changed += OnSettingsChanged;
        Closed += (_, _) => _settings.Changed -= OnSettingsChanged;
        Closed += (_, _) => ResumeHotkeys();
        Deactivated += (_, _) => ResumeHotkeys();
        Activated += (_, _) =>
        {
            if (MainHotkey.IsKeyboardFocusWithin || LiveHotkey.IsKeyboardFocusWithin) _hotkeys.Suspend();
        };
    }

    internal void LoadDraft(AppSettings settings)
    {
        MainHotkey.Text = settings.Hotkey;
        LiveHotkey.Text = settings.LiveHotkey;
        Ratio.Value = settings.BoldRatio;
        BoldSyllables.IsChecked = settings.BoldSyllables;
        FontChoice.SelectedItem = FontChoice.Items.Cast<string>()
            .FirstOrDefault(font => font.Equals(settings.FontFamily, StringComparison.OrdinalIgnoreCase));
        LanguageChoice.SelectedItem = LanguageChoice.Items.Cast<OcrLanguageOption>()
            .FirstOrDefault(language => language.Tag.Equals(settings.OcrLanguage, StringComparison.OrdinalIgnoreCase));
        MonitorScope.IsChecked = settings.Scope == CaptureScope.MonitorUnderMouse;
        WindowScope.IsChecked = settings.Scope == CaptureScope.ActiveWindow;
        StartWithWindows.IsChecked = settings.StartWithWindows;
        DimEnabled.IsChecked = settings.DimEnabled;
        DimStrength.Value = settings.DimOpacity;
        FadeRestEnabled.IsChecked = settings.FadeRestEnabled;
        FadeStrength.Value = settings.FadeRestStrength;
        LiveMode.IsChecked = settings.LiveMode;
        ShowErrors(new(true));
        UpdatePreview();
    }

    internal AppSettings ReadDraft() => _settings.Current with
    {
        Hotkey = MainHotkey.Text,
        LiveHotkey = LiveHotkey.Text,
        BoldRatio = Ratio.Value,
        BoldSyllables = BoldSyllables.IsChecked == true,
        FontFamily = FontChoice.SelectedItem as string ?? AppSettings.DefaultFontFamily,
        OcrLanguage = LanguageChoice.SelectedValue as string ?? AppSettings.AutoOcrLanguage,
        Scope = WindowScope.IsChecked == true ? CaptureScope.ActiveWindow : CaptureScope.MonitorUnderMouse,
        StartWithWindows = StartWithWindows.IsChecked == true,
        DimEnabled = DimEnabled.IsChecked == true,
        DimOpacity = DimStrength.Value,
        FadeRestEnabled = FadeRestEnabled.IsChecked == true,
        FadeRestStrength = FadeStrength.Value,
        LiveMode = LiveMode.IsChecked == true,
    };

    /// <summary>Shows a live mode switch change from the hotkey or the tray item in the checkbox (T19). Without
    /// this, Save in a window that was open during the change writes the old value back. The last action wins:
    /// the switch can only change to the other value, so a box that the user changed already shows it. A save of
    /// another setting (for example "Enabled" in the tray menu) does not touch the box.</summary>
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        if (e.Previous.LiveMode != e.Current.LiveMode) LiveMode.IsChecked = e.Current.LiveMode;
    }

    private void OnHotkeyFocus(object sender, KeyboardFocusChangedEventArgs e) => _hotkeys.Suspend();

    private void OnHotkeyBlur(object sender, KeyboardFocusChangedEventArgs e) => ResumeHotkeys();

    private void ResumeHotkeys()
    {
        HotkeyApplyResult? result = _hotkeys.Resume();
        if (result is { AllOk: false })
            SetError(SaveError, "A saved hotkey is now in use by another program. Choose another combination and save.");
    }

    private void OnHotkeyKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        // Keep keyboard navigation and cancellation available inside the capture boxes.
        if (key is Key.Tab or Key.Escape) return;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var box = (TextBox)sender;
        TextBlock error = box == MainHotkey ? MainError : LiveError;
        if (HotkeyCapture.TryCreate(key, Keyboard.Modifiers, out HotkeyGesture gesture, out string message))
        {
            box.Text = gesture.ToString();
            SetError(error, string.Empty);
        }
        else SetError(error, message);
    }

    private void OnPreviewChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => UpdatePreview();
    private void OnFadeChanged(object sender, RoutedEventArgs e) => UpdatePreview();
    private void OnFontChanged(object sender, SelectionChangedEventArgs e) => UpdatePreview();
    private void OnSyllablesChanged(object sender, RoutedEventArgs e) => UpdatePreview();
    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e) => UpdatePreview();

    /// <summary>The language that OCR reads with the OCR language chosen in the window: for "auto", the language that
    /// Windows chooses. Null when it is not known.</summary>
    private OcrLanguageOption? ChosenOcrLanguage()
    {
        if (LanguageChoice.SelectedItem is not OcrLanguageOption chosen) return null;
        return chosen.Tag.Equals(AppSettings.AutoOcrLanguage, StringComparison.OrdinalIgnoreCase) ? _autoLanguage : chosen;
    }

    /// <summary>Shows "Not available for ..." below the syllable option when the chosen OCR language has no syllable
    /// rules (R31). Returns the syllable rules of the chosen OCR language.</summary>
    private SyllableLanguage UpdateSyllableNote()
    {
        OcrLanguageOption? language = ChosenOcrLanguage();
        SyllableLanguage rules = SyllableLanguages.FromOcrTag(language?.Tag);
        SyllableNote.Text = language is not null && rules == SyllableLanguage.None
            ? $"Not available for {language.DisplayName}: the normal bold ratio is used."
            : string.Empty;
        SyllableNote.Visibility = SyllableNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        return rules;
    }

    private void UpdatePreview()
    {
        if (!_ready) return;
        SyllableLanguage rules = UpdateSyllableNote();
        SyllableLanguage syllables = BoldSyllables.IsChecked == true ? rules : SyllableLanguage.None;
        FadeValue.Text = $"{FadeStrength.Value:P0}";
        RatioValue.Text = $"{Ratio.Value:P0}";
        Preview.FontFamily = new FontFamily(FontChoice.SelectedItem as string ?? AppSettings.DefaultFontFamily);
        Preview.Inlines.Clear();
        Brush restBrush = Preview.Foreground;
        if (FadeRestEnabled.IsChecked == true)
        {
            Color foreground = ((SolidColorBrush)Preview.Foreground).Color;
            Color background = ((SolidColorBrush)Background).Color;
            Rgb faded = WordFade.Blend(new(foreground.R, foreground.G, foreground.B),
                new(background.R, background.G, background.B), FadeStrength.Value);
            restBrush = new SolidColorBrush(Color.FromRgb(faded.R, faded.G, faded.B));
            restBrush.Freeze();
        }
        // Dutch syllable rules need Dutch words: an English sentence would show breaks that never occur on a Dutch page.
        string paragraph = rules == SyllableLanguage.Dutch ? DutchPreviewText : PreviewText;
        foreach (string word in paragraph.Split(' '))
        {
            WordSplit split = BoldSplitter.Split(word, Ratio.Value, syllables);
            Preview.Inlines.Add(new Run(split.Lead));
            Preview.Inlines.Add(new Run(split.Bold) { FontWeight = FontWeights.Bold });
            Preview.Inlines.Add(new Run(split.Rest + " ") { Foreground = restBrush });
        }
    }

    /// <summary>The preview sentence.</summary>
    internal const string PreviewText = "Reading becomes easier when the beginning of each word stands out. Try another font or bold ratio.";

    /// <summary>The preview sentence when the chosen OCR language is Dutch.</summary>
    internal const string DutchPreviewText = "Lezen gaat makkelijker als het begin van elk woord opvalt. Probeer een ander lettertype of een andere verhouding.";

    private void OnDimChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (DimValue is not null) DimValue.Text = $"{e.NewValue:P0}";
    }

    private void OnDefaults(object sender, RoutedEventArgs e) => LoadDraft(new AppSettings());
    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void LoadPrivacy()
    {
        PrivacyControls.IsEnabled = _privacy is not null;
        if (_privacy is null) return;
        try
        {
            bool[] selected = _privacy.Load();
            PrivacyErrorReports.IsChecked = selected[0];
            PrivacyDiagnosticTips.IsChecked = selected[1];
            PrivacyTypingWriting.IsChecked = selected[2];
        }
        catch (Exception error)
        {
            _log.Write("Could not read Windows privacy options.", error);
            PrivacyControls.IsEnabled = false;
            SetError(PrivacyLoadError, "Windows privacy options could not be read. Close and reopen Settings to try again. Other settings are still available.");
        }
    }

    private void OnOpenDiagnosticSettings(object sender, RoutedEventArgs e)
    {
        try { OpenDiagnostics(); }
        catch (Exception error)
        {
            _log.Write("Could not open Windows diagnostic settings.", error);
            SetError(SaveError, "Windows Settings could not open. Open Settings from the Start menu, then select Privacy & security > Diagnostics & feedback.");
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        try
        {
            SettingsSaveResult result = _editor.Save(ReadDraft());
            if (result.NeedsOverwriteConfirmation && MessageBox.Show(this, result.Error, ProductInfo.DisplayName,
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                result = _editor.Save(ReadDraft(), overwriteUnreadable: true);
            ShowErrors(result);
            if (!result.Success) return;
            if (PrivacyControls.IsEnabled && _privacy?.Save([
                    PrivacyErrorReports.IsChecked == true, PrivacyDiagnosticTips.IsChecked == true,
                    PrivacyTypingWriting.IsChecked == true]) is { } privacyError)
            {
                SetError(SaveError, privacyError);
                return;
            }
            Close();
        }
        catch (Exception error)
        {
            _log.Write("Could not save settings from the settings window.", error);
            SetError(SaveError, "Turbo Skimmer could not apply these settings. Please try again.");
        }
    }

    private void ShowErrors(SettingsSaveResult result)
    {
        SetError(MainError, result.MainError);
        SetError(LiveError, result.LiveError);
        SetError(SaveError, result.Error);
        AutomationProperties.SetHelpText(MainHotkey, result.MainError ?? "Press a combination with Ctrl, Alt or Win.");
        AutomationProperties.SetHelpText(LiveHotkey, result.LiveError ?? "Press a different combination for live mode.");
    }

    private static void SetError(TextBlock block, string? text)
    {
        block.Text = text ?? string.Empty;
        if (UIElementAutomationPeer.FromElement(block) is { } peer)
            peer.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}

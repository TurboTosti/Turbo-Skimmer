using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using TurboSkimmer.Bolding;
using TurboSkimmer.Capture;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Hotkeys;
using TurboSkimmer.Ocr;
using TurboSkimmer.Overlay;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Privacy;
using System.IO;

namespace TurboSkimmer.Startup;

/// <summary>
/// The running tray app: it owns the settings, the hotkeys, the overlay controller and the tray icon, and connects
/// them. <see cref="Create"/> makes the real parts; tests give their own parts to the internal constructor.
/// </summary>
/// <remarks>
/// <para>Start (R1, R14, R18, D6): load the settings and show their warnings in one balloon, register the hotkeys
/// (a conflict shows a message box with the real hotkey text), and warm up OCR and the text measurer in the
/// background.</para>
/// <para>Settings changes (the tray Enabled item, later the settings window of T8) come through
/// <see cref="SettingsService.Changed"/>: the host registers or unregisters the hotkeys, closes the overlay when
/// Turbo Skimmer is disabled, and updates the tray icon.</para>
/// <para>The live mode switch (R28, T17): the live-mode hotkey and the tray Live mode item turn
/// <see cref="AppSettings.LiveMode"/> on or off and save it. On: a live session starts at once. Off (also from the
/// settings window): a running live session stops. The overlay hotkey reads the switch
/// (<see cref="OverlayController.Toggle"/>).</para>
/// <para>Use it on the UI thread.</para>
/// </remarks>
internal sealed class AppHost : IDisposable
{
    /// <summary>The wait from a click on the tray Live mode item to the first capture. The click handler runs while
    /// the tray menu is still on the screen, and the capture runs on another thread at once: without the wait, the
    /// first live overlay would redraw the words of the menu.</summary>
    internal static readonly TimeSpan TrayMenuCloseDelay = TimeSpan.FromMilliseconds(150);

    private readonly SettingsService _settings;
    private readonly HotkeyService _hotkeys;
    private readonly OverlayController _controller;
    private readonly TrayIcon _tray;
    private readonly IErrorLog _log;
    private readonly Action<string> _showMessageBox;
    private readonly Action _shutdown;
    private readonly Func<AppSettings, Task> _warmUp;
    private readonly IOcrLanguages _ocrLanguages;
    private readonly IDisposable[] _owned;
    private bool _started;
    private bool _disposed;
    private AutoStart? _autoStart;
    private readonly SettingsEditor _settingsEditor;
    private SettingsWindow? _settingsWindow;
    private Func<PrivacySession>? _createPrivacy;

    // Tests construct the window on an STA thread but never show it.
    internal Action<SettingsWindow> PresentSettings { get; set; } = window =>
    {
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Show();
        window.Activate();
    };

    /// <summary>Connects the parts. Nothing happens until <see cref="Start"/>.</summary>
    /// <param name="settings">The settings. <see cref="Start"/> loads them.</param>
    /// <param name="hotkeys">The hotkeys.</param>
    /// <param name="controller">The overlay state machine.</param>
    /// <param name="tray">The tray icon. It also shows the messages.</param>
    /// <param name="log">The error log.</param>
    /// <param name="showMessageBox">Shows a message that the user must see (a hotkey conflict).</param>
    /// <param name="shutdown">Ends the app (Exit).</param>
    /// <param name="warmUp">Warms up OCR and the text measurer for the settings. Errors are logged.</param>
    /// <param name="ocrLanguages">The OCR languages for the settings window. Give the OCR service of the overlay, so
    /// "auto" in the window is the language that the overlay reads (R31).</param>
    /// <param name="owned">More parts to dispose after the controller, in this order.</param>
    internal AppHost(SettingsService settings, HotkeyService hotkeys, OverlayController controller, TrayIcon tray, IErrorLog log,
        Action<string> showMessageBox, Action shutdown, Func<AppSettings, Task> warmUp, IOcrLanguages ocrLanguages,
        params IDisposable[] owned)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _hotkeys = hotkeys ?? throw new ArgumentNullException(nameof(hotkeys));
        _controller = controller ?? throw new ArgumentNullException(nameof(controller));
        _tray = tray ?? throw new ArgumentNullException(nameof(tray));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _showMessageBox = showMessageBox ?? throw new ArgumentNullException(nameof(showMessageBox));
        _shutdown = shutdown ?? throw new ArgumentNullException(nameof(shutdown));
        _warmUp = warmUp ?? throw new ArgumentNullException(nameof(warmUp));
        _ocrLanguages = ocrLanguages ?? throw new ArgumentNullException(nameof(ocrLanguages));
        _owned = owned ?? [];
        _settingsEditor = new SettingsEditor(settings, hotkeys.Apply, hotkeys.UnregisterAll, SetAutoStart, log);
    }

    /// <summary>Makes the real parts of the app on the UI thread, and handles errors that nobody else catches.</summary>
    public static AppHost Create(App app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var log = new ErrorLog(ErrorLog.DefaultPath());
        WatchUnhandledErrors(app, log);
        var settings = new SettingsService(new SettingsStore(SettingsStore.DefaultPath()), log);
        var renderThread = new OverlayRenderThread();
        var ocr = new OcrService();
        var window = new OverlayWindow(line => log.Write(line));
        var hotkeys = new HotkeyService();
        var watcher = new DismissWatcher(app.Dispatcher, () => hotkeys.RegisteredGestures, line => log.Write(line));
        var tray = new TrayIcon(settings);
        var controller = new OverlayController(() => settings.Current, new ScreenSource(new ScreenCapture()),
            new OcrRecognizer(ocr), renderThread, window, watcher, tray, log);
        return new AppHost(settings, hotkeys, controller, tray, log,
            text => ShowMessageBoxLater(app.Dispatcher, text), app.Shutdown,
            current => WarmUpAsync(ocr, renderThread, current), ocr, watcher, window, renderThread)
        {
            _autoStart = new AutoStart(),
            _createPrivacy = () => new PrivacySession(new PrivacyRegistry(),
                new PrivacyBackupStore(Path.GetDirectoryName(SettingsStore.DefaultPath())!), log),
        };
    }

    /// <summary>Loads the settings, shows their warnings, registers the hotkeys and starts the warm-up.</summary>
    public void Start()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_started)
        {
            return;
        }

        _started = true;
        SettingsLoadResult loaded = _settings.Load();
        if (loaded.Status == SettingsLoadStatus.Missing)
        {
            // Create the settings file on the first start.
            _settings.Save(_settings.Current);
        }

        _settings.Changed += OnSettingsChanged;
        _hotkeys.MainPressed += OnMainPressed;
        _hotkeys.LivePressed += OnLivePressed;
        _controller.OverlayShown += OnOverlayShown;
        _controller.StateChanged += OnControllerStateChanged;
        _tray.SettingsRequested += OnSettingsRequested;
        _tray.ExitRequested += OnExitRequested;
        _tray.LiveModeRequested += OnLiveModeRequested;
        if (loaded.Warnings.Count > 0)
        {
            _tray.Notify(string.Join(' ', loaded.Warnings), NoticeKind.Warning);
        }

        ApplyHotkeys(_settings.Current);
        RefreshAutoStart();
        StartWarmUp(_settings.Current);
    }

    /// <summary>Closes the overlay, unregisters the hotkeys, removes the tray icon and stops the threads.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settingsWindow?.Close();
        _settings.Changed -= OnSettingsChanged;
        _hotkeys.MainPressed -= OnMainPressed;
        _hotkeys.LivePressed -= OnLivePressed;
        _controller.OverlayShown -= OnOverlayShown;
        _controller.StateChanged -= OnControllerStateChanged;
        _tray.SettingsRequested -= OnSettingsRequested;
        _tray.ExitRequested -= OnExitRequested;
        _tray.LiveModeRequested -= OnLiveModeRequested;
        DisposeSafely(_controller);
        foreach (IDisposable part in _owned)
        {
            DisposeSafely(part);
        }

        DisposeSafely(_hotkeys);
        DisposeSafely(_tray);
    }

    /// <summary>Registers the hotkeys when Turbo Skimmer is enabled; else unregisters them and closes the overlay.
    /// A hotkey that Windows did not register gives a message box with the real hotkey text.</summary>
    private void ApplyHotkeys(AppSettings settings)
    {
        if (!settings.Enabled)
        {
            _hotkeys.UnregisterAll();
            _controller.Reset();
            UpdateTray();
            return;
        }

        HotkeyApplyResult result = _hotkeys.Apply(HotkeyGesture.Parse(settings.Hotkey), HotkeyGesture.Parse(settings.LiveHotkey));
        UpdateTray();
        string? problem = HotkeyMessages.Problem(result);
        if (problem is null)
        {
            return;
        }

        _log.Write(string.Create(CultureInfo.InvariantCulture,
            $"Hotkey registration: {result.Main.Gesture} {result.Main.Status} (error {result.Main.ErrorCode}), {result.Live.Gesture} {result.Live.Status} (error {result.Live.ErrorCode})."));
        _showMessageBox(problem);
    }

    private void UpdateTray()
    {
        AppSettings settings = _settings.Current;
        bool inUse = settings.Enabled && _hotkeys.Current is { Main.IsOk: false };
        _tray.Update(new TrayState(settings.Enabled, settings.Hotkey, inUse, _controller.LastTimings?.TotalMs,
            settings.LiveMode));
    }

    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e)
    {
        AppSettings previous = e.Previous;
        AppSettings current = e.Current;
        if (!_settingsEditor.IsSaving &&
            (previous.Enabled != current.Enabled || previous.Hotkey != current.Hotkey || previous.LiveHotkey != current.LiveHotkey))
        {
            ApplyHotkeys(current);
        }
        else
        {
            UpdateTray();
        }

        if (previous.LiveMode && !current.LiveMode && _controller.State == OverlayState.Live)
        {
            // The switch went off (the hotkey, the tray item or the settings window): live mode stops.
            _controller.Reset();
        }

        if (previous.OcrLanguage != current.OcrLanguage || previous.FontFamily != current.FontFamily ||
            (current.BoldSyllables && !previous.BoldSyllables))
        {
            StartWarmUp(current);
        }
    }

    private void OnMainPressed(object? sender, EventArgs e) => _controller.Toggle();

    private void OnLivePressed(object? sender, EventArgs e) => ToggleLiveSwitch(TimeSpan.Zero);

    /// <summary>Turns the live mode switch on or off and saves it. On: a live session starts (after
    /// <paramref name="firstCaptureDelay"/>). Off: <see cref="OnSettingsChanged"/> stops the live session.</summary>
    private void ToggleLiveSwitch(TimeSpan firstCaptureDelay)
    {
        AppSettings current = _settings.Current;
        bool on = !current.LiveMode;
        bool saved = _settings.Save(current with { LiveMode = on });
        if (on)
        {
            _controller.StartLive(firstCaptureDelay);
        }

        if (!saved && _settings.CanWriteFile)
        {
            _tray.Notify($"Live mode is {(on ? "on" : "off")} now, but Turbo Skimmer could not save this. After a restart it can be {(on ? "off" : "on")} again.", NoticeKind.Warning);
        }
    }

    private void OnOverlayShown(object? sender, OverlayTimings timings) => UpdateTray();

    private void OnSettingsRequested(object? sender, EventArgs e)
    {
        try
        {
            if (_settingsWindow is null)
            {
                _controller.Reset();
                IReadOnlyList<OcrLanguageOption> languages;
                OcrLanguageOption? autoLanguage = null;
                try
                {
                    // The OCR service of the overlay: its engine for "auto" reads the language that the window shows.
                    languages = _ocrLanguages.GetLanguages();
                    autoLanguage = _ocrLanguages.GetAutoLanguage();
                }
                catch (Exception error)
                {
                    _log.Write("Could not list Windows text recognition languages.", error);
                    languages = [];
                }

                _settingsWindow = new SettingsWindow(_settings, _settingsEditor, _hotkeys, _log, languages, _createPrivacy?.Invoke(),
                    autoLanguage);
                _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            }

            PresentSettings(_settingsWindow);
        }
        catch (Exception error)
        {
            _log.Write("Could not open the settings window.", error);
            _tray.Notify("Turbo Skimmer could not open Settings. Please try again.", NoticeKind.Error);
        }
    }

    private void SetAutoStart(bool enabled)
    {
        if (enabled) _autoStart?.Enable(Environment.ProcessPath!);
        else _autoStart?.Disable();
    }

    private void RefreshAutoStart()
    {
        try { _autoStart?.Refresh(_settings.Current.StartWithWindows, Environment.ProcessPath!); }
        catch (Exception error)
        {
            _log.Write("Could not update the start-with-Windows path.", error);
            _tray.Notify("Turbo Skimmer could not update Start with Windows. Open Settings and save to try again.", NoticeKind.Warning);
        }
    }
    /// <summary>The tray shows the time of the last overlay.</summary>
    private void OnControllerStateChanged(object? sender, EventArgs e) => UpdateTray();

    /// <summary>The tray Live mode item turns the switch on or off. When Turbo Skimmer is off, it does nothing.</summary>
    private void OnLiveModeRequested(object? sender, EventArgs e)
    {
        if (_settings.Current.Enabled)
        {
            ToggleLiveSwitch(TrayMenuCloseDelay);
        }
    }

    private void OnExitRequested(object? sender, EventArgs e) => _shutdown();

    /// <summary>Starts the warm-up and returns at once. A missing OCR language gives a balloon, because the hotkey
    /// cannot work without it; other errors only go to the log (the hotkey shows them later).</summary>
    private void StartWarmUp(AppSettings settings) => _ = WarmUpSafelyAsync(settings);

    private async Task WarmUpSafelyAsync(AppSettings settings)
    {
        try
        {
            await _warmUp(settings);
        }
        catch (OcrUnavailableException error)
        {
            _log.Write("The OCR warm-up found no OCR language for the settings.", error);
            _tray.Notify(error.Message, NoticeKind.Warning);
        }
        catch (Exception error)
        {
            _log.Write("The warm-up failed.", error);
        }
    }

    private void DisposeSafely(IDisposable part)
    {
        try
        {
            part.Dispose();
        }
        catch (Exception error)
        {
            _log.Write($"Turbo Skimmer could not close {part.GetType().Name}.", error);
        }
    }

    /// <summary>Warms up the OCR engine on the thread pool and the text measurer on the render thread, at the
    /// same time. With "Bold whole syllables" on, also the syllable patterns (R31).</summary>
    private static async Task WarmUpAsync(OcrService ocr, OverlayRenderThread renderThread, AppSettings settings)
    {
        Task engine = Task.Run(() => ocr.WarmUpAsync(settings.OcrLanguage));
        Task measurer = renderThread.WarmUpAsync(settings.FontFamily);
        Task syllables = settings.BoldSyllables ? Task.Run(WarmUpSyllables) : Task.CompletedTask;
        await Task.WhenAll(engine, measurer, syllables);
    }

    /// <summary>Loads the English and the Dutch syllable patterns. The Dutch patterns take about 20 ms to load
    /// (T27 measurement), so the first overlay with "Bold whole syllables" does not pay for them. The OCR language
    /// can change at any time, so both load.</summary>
    private static void WarmUpSyllables()
    {
        Hyphenator.For(SyllableLanguage.English);
        Hyphenator.For(SyllableLanguage.Dutch);
    }

    /// <summary>Shows the message box after the current work, so a hotkey conflict at start does not stop the
    /// start of the app.</summary>
    private static void ShowMessageBoxLater(Dispatcher dispatcher, string text) =>
        dispatcher.InvokeAsync(() => MessageBox.Show(text, ProductInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Warning));

    /// <summary>Logs errors that no code caught. An error on the UI thread does not end the app.</summary>
    private static void WatchUnhandledErrors(App app, IErrorLog log)
    {
        app.DispatcherUnhandledException += (_, e) =>
        {
            log.Write("An unexpected error happened on the UI thread. Turbo Skimmer continues.", e.Exception);
            e.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            log.Write("An unexpected error ended Turbo Skimmer.", e.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            log.Write("A background task failed without a handler.", e.Exception);
            e.SetObserved();
        };
    }
}

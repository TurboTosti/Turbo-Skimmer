using System.Diagnostics;
using System.Windows;
using TurboSkimmer.Settings;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Tray;

/// <summary>
/// The tray icon (R18, D7): a WinForms NotifyIcon with a menu (Enabled, Live mode, Settings…, Exit), the state in its tooltip,
/// and balloons for messages (<see cref="IUserNotifier"/>).
/// </summary>
/// <remarks>
/// <para>Create and use it on the UI thread. The WPF dispatcher runs the message loop for the icon's hidden window.</para>
/// <para>Later tasks add their part in their own method, without a change to the rest of this file: T8 the
/// settings window (it handles <see cref="SettingsRequested"/>), T9 the icons (<see cref="UpdateIcon"/>), T10 a
/// live-mode menu item (a new Add…Item method, called in <see cref="BuildMenu"/>).</para>
/// </remarks>
internal sealed class TrayIcon : IUserNotifier, IDisposable
{
    /// <summary>The time a balloon stays, in milliseconds. Windows 10 and 11 use their own time.</summary>
    private const int BalloonTimeoutMs = 10_000;

    private readonly SettingsService _settings;
    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ContextMenuStrip _menu;
    private readonly Forms.ToolStripMenuItem _enabledItem;
    private readonly Forms.ToolStripMenuItem _liveItem = new("Live mode");
    private TrayState _state;
    private string? _balloonDetails;

    /// <summary>Creates the tray icon on the UI thread and shows it.</summary>
    /// <param name="settings">The settings. The Enabled item saves Enabled through it.</param>
    public TrayIcon(SettingsService settings)
        : this(settings, visible: true)
    {
    }

    /// <summary>Creates the tray icon. Tests use <paramref name="visible"/> false, so nothing appears on the screen.</summary>
    internal TrayIcon(SettingsService settings, bool visible)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _state = new TrayState(settings.Current.Enabled, settings.Current.Hotkey, HotkeyInUse: false, LastOverlayMs: null);
        _menu = new Forms.ContextMenuStrip();
        _enabledItem = new Forms.ToolStripMenuItem("Enabled");
        BuildMenu();
        _icon = new Forms.NotifyIcon { ContextMenuStrip = _menu };
        _icon.BalloonTipClicked += OnBalloonClicked;
        ConnectSettingsDoubleClick();
        Update(_state);
        _icon.Visible = visible;
    }

    /// <summary>Raised when the user chooses Settings… in the menu.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>Raised when the user chooses Exit in the menu.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>Raised when the user chooses Live mode in the menu: turn the live mode switch on or off (T17).</summary>
    public event EventHandler? LiveModeRequested;

    /// <summary>The state that the icon shows now.</summary>
    public TrayState State => _state;

    /// <summary>The tooltip text now.</summary>
    internal string TooltipText => _icon.Text;

    /// <summary>The text of the last balloon, or null. Tests read it, because a hidden icon shows no balloon.</summary>
    internal string? LastBalloonText { get; private set; }

    /// <summary>The whole message of the last balloon when the balloon shows only its start, else null.</summary>
    internal string? BalloonDetails => _balloonDetails;

    /// <summary>The menu items, for tests.</summary>
    internal Forms.ToolStripItemCollection MenuItems => _menu.Items;

    /// <summary>Shows a new state: the tooltip and the check mark of the Enabled item.</summary>
    public void Update(TrayState state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _enabledItem.Checked = state.Enabled;
        UpdateLiveModeItem(state);
        _icon.Text = TrayText.Tooltip(state);
        UpdateIcon();
    }

    /// <inheritdoc />
    /// <remarks>A long message shows only its start; a click on the balloon shows the whole message.</remarks>
    public void Notify(string text, NoticeKind kind)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        string balloon = TrayText.Balloon(text, out bool cut);
        _balloonDetails = cut ? text.Trim() : null;
        LastBalloonText = balloon;
        Forms.ToolTipIcon icon = kind switch
        {
            NoticeKind.Error => Forms.ToolTipIcon.Error,
            NoticeKind.Warning => Forms.ToolTipIcon.Warning,
            _ => Forms.ToolTipIcon.Info,
        };
        try
        {
            if (_icon.Visible)
            {
                _icon.ShowBalloonTip(BalloonTimeoutMs, ProductInfo.DisplayName, balloon, icon);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            Trace.TraceWarning($"Turbo Skimmer could not show a tray message: {exception.Message}");
        }
    }

    /// <summary>Hides the icon and frees the menu.</summary>
    public void Dispose()
    {
        _icon.Visible = false;
        _icon.BalloonTipClicked -= OnBalloonClicked;
        _icon.DoubleClick -= OnSettingsClicked;
        Drawing.Icon? image = _icon.Icon;
        _icon.Dispose();
        image?.Dispose();
        _menu.Dispose();
    }

    /// <summary>Builds the menu. Each item has its own method.</summary>
    private void BuildMenu()
    {
        AddEnabledItem();
        AddLiveModeItem();
        AddSettingsItem();
        _menu.Items.Add(new Forms.ToolStripSeparator());
        AddExitItem();
    }

    /// <summary>Enabled (checked) or disabled. The click saves the new Enabled value; the app then registers or
    /// unregisters the hotkeys and closes the overlay (it handles <see cref="SettingsService.Changed"/>).</summary>
    private void AddEnabledItem()
    {
        _enabledItem.ToolTipText = "When this is off, the hotkey does nothing.";
        _enabledItem.Click += OnEnabledClicked;
        _menu.Items.Add(_enabledItem);
    }

    private void OnEnabledClicked(object? sender, EventArgs e)
    {
        AppSettings current = _settings.Current;
        bool enabled = !current.Enabled;
        bool saved = _settings.Save(current with { Enabled = enabled });
        if (!saved && _settings.CanWriteFile)
        {
            Notify($"Turbo Skimmer is {(enabled ? "on" : "off")} now, but it could not save this. After a restart it can be {(enabled ? "off" : "on")} again.", NoticeKind.Warning);
        }
    }

    /// <summary>Live mode (T10, T17, checkable): raises <see cref="LiveModeRequested"/>. The app turns the live mode
    /// switch on or off and saves it; <see cref="Update"/> sets the check mark from <see cref="TrayState.LiveMode"/>.</summary>
    private void AddLiveModeItem()
    {
        _liveItem.ToolTipText = "When this is on, the hotkey starts live mode: the bold text stays up to date while you scroll and read. Esc closes it, and live mode stays on for the next time.";
        _liveItem.Click += OnLiveModeClicked;
        _menu.Items.Add(_liveItem);
    }

    private void OnLiveModeClicked(object? sender, EventArgs e) => LiveModeRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>The check mark shows the live mode switch. When Turbo Skimmer is off, the item cannot be used.</summary>
    private void UpdateLiveModeItem(TrayState state)
    {
        _liveItem.Checked = state.LiveMode;
        _liveItem.Enabled = state.Enabled;
    }

    /// <summary>Settings…: raises <see cref="SettingsRequested"/>. The settings window (T8) handles it.</summary>
    private void AddSettingsItem()
    {
        var item = new Forms.ToolStripMenuItem("Settings…") { ToolTipText = "Change the hotkey, the bold part, the font and more." };
        item.Click += OnSettingsClicked;
        _menu.Items.Add(item);
    }

    private void OnSettingsClicked(object? sender, EventArgs e) => SettingsRequested?.Invoke(this, EventArgs.Empty);

    private void ConnectSettingsDoubleClick() => _icon.DoubleClick += OnSettingsClicked;

    /// <summary>Exit: raises <see cref="ExitRequested"/>. The app closes the overlay and ends.</summary>
    private void AddExitItem()
    {
        var item = new Forms.ToolStripMenuItem("Exit") { ToolTipText = "Close Turbo Skimmer. The hotkey stops working until you start it again." };
        item.Click += OnExitClicked;
        _menu.Items.Add(item);
    }

    private void OnExitClicked(object? sender, EventArgs e) => ExitRequested?.Invoke(this, EventArgs.Empty);

    /// <summary>Loads the state icon at the current Windows tray size.</summary>
    private void UpdateIcon()
    {
        Drawing.Icon? previous = _icon.Icon;
        _icon.Icon = Assets.AppIcons.Load(_state.Enabled, Forms.SystemInformation.SmallIconSize);
        previous?.Dispose();
    }

    /// <summary>A click on a cut balloon shows the whole message.</summary>
    private void OnBalloonClicked(object? sender, EventArgs e)
    {
        string? details = _balloonDetails;
        if (details is null)
        {
            return;
        }

        _balloonDetails = null;
        MessageBox.Show(details, ProductInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
    }
}

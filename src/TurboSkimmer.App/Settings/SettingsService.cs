using System.IO;
using TurboSkimmer.Diagnostics;

namespace TurboSkimmer.Settings;

/// <summary>The settings before and after a <see cref="SettingsService.Save"/>.</summary>
/// <param name="previous">The settings before the save.</param>
/// <param name="current">The settings after the save (validated).</param>
internal sealed class SettingsChangedEventArgs(AppSettings previous, AppSettings current) : EventArgs
{
    /// <summary>The settings before the save.</summary>
    public AppSettings Previous { get; } = previous;

    /// <summary>The settings after the save (validated).</summary>
    public AppSettings Current { get; } = current;
}

/// <summary>
/// Holds the current settings of the app. It loads them through <see cref="SettingsStore"/>, saves them, and tells
/// the rest of the app about each change (<see cref="Changed"/>). The overlay controller, the tray icon and the
/// settings window (T8) use it.
/// </summary>
/// <remarks>
/// <para>Use it on one thread (in the app: the WPF dispatcher thread).</para>
/// <para>Unreadable file (PLAN.md, notes for T7): if Load cannot open the file, it tries again one time after
/// <see cref="RetryDelay"/>. If that also fails, the app uses the defaults in memory, and <see cref="Save"/> does
/// not write over the file in this session. The file can still hold the user's settings (for example, an
/// antivirus program locked it for a moment).</para>
/// </remarks>
internal sealed class SettingsService
{
    /// <summary>The wait before the second attempt to read a file that could not be read.</summary>
    public static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly SettingsStore _store;
    private readonly IErrorLog _log;
    private readonly Action<TimeSpan> _sleep;

    /// <summary>Makes the service with the default settings in memory. Call <see cref="Load"/> next.</summary>
    /// <param name="store">The settings file.</param>
    /// <param name="log">Gets the errors (never screen text).</param>
    /// <param name="sleep">Waits before the second read. Null: <see cref="Thread.Sleep(TimeSpan)"/>. Tests use it
    /// to change the file between the two reads.</param>
    public SettingsService(SettingsStore store, IErrorLog log, Action<TimeSpan>? sleep = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _sleep = sleep ?? Thread.Sleep;
    }

    /// <summary>The settings to use now. Always valid (<see cref="AppSettings.Validate"/>).</summary>
    public AppSettings Current { get; private set; } = new();

    /// <summary>What the last <see cref="Load"/> found. <see cref="SettingsLoadStatus.Missing"/> before it.</summary>
    public SettingsLoadStatus LoadStatus { get; private set; } = SettingsLoadStatus.Missing;

    /// <summary>False after a <see cref="Load"/> that could not read the file: <see cref="Save"/> then keeps
    /// the file, unless the caller asks to overwrite it.</summary>
    public bool CanWriteFile { get; private set; } = true;

    /// <summary>The full path of settings.json.</summary>
    public string FilePath => _store.FilePath;

    /// <summary>Raised after each <see cref="Save"/>, also when the file could not be written: the new settings
    /// apply in this session.</summary>
    public event EventHandler<SettingsChangedEventArgs>? Changed;

    /// <summary>Reads the settings file and makes its settings <see cref="Current"/>. If the file cannot be read,
    /// it tries again one time after <see cref="RetryDelay"/>.</summary>
    /// <returns>The result of the last read, with the warnings for the user.</returns>
    public SettingsLoadResult Load()
    {
        SettingsLoadResult result = _store.Load();
        if (result.Status == SettingsLoadStatus.Unreadable)
        {
            _sleep(RetryDelay);
            result = _store.Load();
        }

        if (result.Status == SettingsLoadStatus.Unreadable)
        {
            _log.Write($"Turbo Skimmer could not read {FilePath} two times. It uses the default settings in memory " +
                "and does not save over the file in this session.");
        }

        Current = result.Settings;
        LoadStatus = result.Status;
        CanWriteFile = result.IsSafeToSave;
        return result;
    }

    /// <summary>Validates the settings, writes them to the file, makes them <see cref="Current"/> and raises
    /// <see cref="Changed"/>.</summary>
    /// <param name="settings">The new settings.</param>
    /// <param name="overwriteUnreadable">True to write also when <see cref="CanWriteFile"/> is false. The
    /// settings window (T8) sets it after the user agreed to replace the unreadable file.</param>
    /// <returns>True when the file was written. False when the file was kept (<see cref="CanWriteFile"/>) or the
    /// write failed; the error is in the log. In both cases the new settings apply in this session.</returns>
    public bool Save(AppSettings settings, bool overwriteUnreadable = false)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AppSettings valid = settings.Validate(out _);
        bool written = Write(valid, overwriteUnreadable);
        AppSettings previous = Current;
        Current = valid;
        Changed?.Invoke(this, new SettingsChangedEventArgs(previous, valid));
        return written;
    }

    private bool Write(AppSettings settings, bool overwriteUnreadable)
    {
        if (!CanWriteFile && !overwriteUnreadable)
        {
            _log.Write($"Turbo Skimmer did not save the settings, because it could not read {FilePath} at start. " +
                "The change applies until Turbo Skimmer closes.");
            return false;
        }

        try
        {
            _store.Save(settings);
            CanWriteFile = true;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write($"Turbo Skimmer could not save the settings to {FilePath}.", exception);
            return false;
        }
    }
}

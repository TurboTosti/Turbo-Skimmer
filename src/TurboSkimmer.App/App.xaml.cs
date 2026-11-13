using System.Windows;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Startup;

namespace TurboSkimmer;

/// <summary>
/// The WPF application. It has no main window: the app lives in the tray,
/// so it shuts down only when the user picks Exit (ShutdownMode OnExplicitShutdown).
/// </summary>
public sealed partial class App : System.Windows.Application
{
    private AppHost? _host;

    /// <summary>Makes and starts the tray app (<see cref="AppHost"/>). If that fails, the user gets a message and
    /// the app ends.</summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            _host = AppHost.Create(this);
            _host.Start();
        }
        catch (Exception error)
        {
            new ErrorLog(ErrorLog.DefaultPath()).Write("Turbo Skimmer could not start.", error);
            _host?.Dispose();
            _host = null;
            MessageBox.Show($"Turbo Skimmer could not start. {error.Message}", ProductInfo.DisplayName,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>Closes the overlay, unregisters the hotkeys and removes the tray icon.</summary>
    protected override void OnExit(ExitEventArgs e)
    {
        _host?.Dispose();
        _host = null;
        base.OnExit(e);
    }
}

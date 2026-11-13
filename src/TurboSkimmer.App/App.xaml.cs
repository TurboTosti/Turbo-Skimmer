namespace TurboSkimmer;

/// <summary>
/// The WPF application. It has no main window: the app lives in the tray,
/// so it shuts down only when the user picks Exit (ShutdownMode OnExplicitShutdown).
/// </summary>
public sealed partial class App : System.Windows.Application
{
}

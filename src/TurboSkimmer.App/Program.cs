using TurboSkimmer.Interop;
using Forms = System.Windows.Forms;

namespace TurboSkimmer;

/// <summary>Entry point: reads the command line, then starts the tray app.</summary>
internal static class Program
{
    /// <summary>Per-session name, so each signed-in user can run one instance.</summary>
    private const string SingleInstanceMutexName = @"Local\TurboSkimmer.SingleInstance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--version")
        {
            return PrintVersion();
        }

        return RunTrayApp();
    }

    private static int PrintVersion()
    {
        // A WinExe has no console. Attach to the parent console so "TurboSkimmer.exe --version" prints there.
        // If stdout is redirected (a pipe or a file), the write goes there and the attach result does not matter.
        Native.AttachConsole(Native.AttachParentProcess);
        Console.WriteLine(ProductInfo.Version);
        return 0;
    }

    private static int RunTrayApp()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            // Another instance already runs in this session.
            return 0;
        }

        try
        {
            var app = new App();
            app.InitializeComponent();
            using Forms.ContextMenuStrip menu = CreateTrayMenu(app);
            using Forms.NotifyIcon trayIcon = CreateTrayIcon(menu);
            app.Run();
            trayIcon.Visible = false;
            return 0;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    private static Forms.ContextMenuStrip CreateTrayMenu(App app)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Exit", null, (_, _) => app.Shutdown());
        return menu;
    }

    private static Forms.NotifyIcon CreateTrayIcon(Forms.ContextMenuStrip menu)
    {
        // Placeholder icon until T9 adds the app icon.
        return new Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Application,
            Text = ProductInfo.DisplayName,
            ContextMenuStrip = menu,
            Visible = true,
        };
    }
}

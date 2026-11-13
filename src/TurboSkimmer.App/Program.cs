using System.IO;
using TurboSkimmer.Diagnostics;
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

        if (args.Length > 0 && args[0] == "--self-test")
        {
            return RunSelfTest(args);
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

    /// <summary>
    /// <c>--self-test [--report &lt;file&gt;]</c>: synthetic pages through the full overlay pipeline, without a
    /// window and without a screen capture. Prints the report, writes it to the file if one is given, and returns
    /// 0 on pass, 1 on fail and 2 when Windows has no OCR language.
    /// </summary>
    /// <remarks>Main is [STAThread], so the self-test runs on an STA thread, as WPF text and rendering need.</remarks>
    private static int RunSelfTest(string[] args)
    {
        Native.AttachConsole(Native.AttachParentProcess);
        if (!TryReadReportPath(args, out string? reportPath, out string? error))
        {
            Console.Error.WriteLine(error);
            return 1;
        }

        SelfTestReport report = SelfTest.Run();
        string text = report.ToText();
        Console.WriteLine(text);
        if (reportPath is null)
        {
            return report.ExitCode;
        }

        try
        {
            File.WriteAllText(reportPath, text);
            return report.ExitCode;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"Turbo Skimmer could not write the report to \"{reportPath}\": {exception.Message}");
            return 1;
        }
    }

    /// <summary>Reads the arguments after <c>--self-test</c>: nothing, or <c>--report</c> and a file path.</summary>
    internal static bool TryReadReportPath(string[] args, out string? reportPath, out string? error)
    {
        reportPath = null;
        error = null;
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i] == "--report" && i + 1 < args.Length && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                reportPath = args[++i];
            }
            else
            {
                error = $"Unknown or incomplete argument \"{args[i]}\". Use: TurboSkimmer.exe --self-test [--report <file>]";
                return false;
            }
        }

        return true;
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

using System.IO;
using System.Windows;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Interop;
using TurboSkimmer.Startup;
using TurboSkimmer.Settings;
using TurboSkimmer.Privacy;

namespace TurboSkimmer;

/// <summary>Entry point: reads the command line, then starts the tray app.</summary>
internal static class Program
{
    /// <summary>The argument that the autostart entry (T8) uses: a normal start, but a second instance ends
    /// without a message.</summary>
    internal const string AutostartArgument = "--autostart";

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

        if (args.Length > 0 && args[0] == "--uninstall")
        {
            var uninstaller = new Uninstaller(Path.GetDirectoryName(SettingsStore.DefaultPath())!, new AutoStart(),
                removeCrashExclusion: new CrashReportPrivacy(new PrivacyRegistry()).RemoveExclusion);
            UninstallResult result = uninstaller.Run();
            Native.AttachConsole(Native.AttachParentProcess);
            Console.WriteLine(Uninstaller.PrivacyNotice);
            MessageBox.Show(result.Message, ProductInfo.DisplayName, MessageBoxButton.OK,
                result.Success ? MessageBoxImage.Information : MessageBoxImage.Warning);
            return result.Success ? 0 : 1;
        }

        return RunTrayApp(IsAutostart(args));
    }

    /// <summary>True when the command line has <see cref="AutostartArgument"/>.</summary>
    internal static bool IsAutostart(string[] args) =>
        args.Any(arg => string.Equals(arg, AutostartArgument, StringComparison.OrdinalIgnoreCase));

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

    /// <summary>Starts the tray app (<see cref="App"/>), or ends when Turbo Skimmer already runs in this session.</summary>
    /// <param name="autostart">True for <c>--autostart</c>: a second instance then ends without a message.</param>
    private static int RunTrayApp(bool autostart)
    {
        new CrashReportPrivacy(new PrivacyRegistry()).EnsureExcluded(new ErrorLog(ErrorLog.DefaultPath()));
        using SingleInstance? instance = SingleInstance.TryAcquire(SingleInstance.AppMutexName);
        if (instance is null)
        {
            string? message = SingleInstance.SecondStartMessage(autostart);
            if (message is not null)
            {
                MessageBox.Show(message, ProductInfo.DisplayName, MessageBoxButton.OK, MessageBoxImage.Information);
            }

            return 0;
        }

        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}

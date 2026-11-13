using System.IO;
using Microsoft.Win32;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Startup;

public sealed class UninstallerTests : IDisposable
{
    private readonly TempFolder _folder = new();
    private readonly string _key = @"Software\TurboSkimmer.Tests\" + Guid.NewGuid().ToString("N");
    private readonly string _mutex = @"Local\TurboSkimmer.Tests." + Guid.NewGuid().ToString("N");

    public void Dispose()
    {
        Registry.CurrentUser.DeleteSubKeyTree(_key, throwOnMissingSubKey: false);
        _folder.Dispose();
    }

    [Fact]
    public void Run_NotRunning_RemovesSettingsAndAutostartButKeepsOtherFiles()
    {
        string settings = _folder.Combine("settings");
        Directory.CreateDirectory(Path.Combine(settings, "nested"));
        File.WriteAllText(Path.Combine(settings, "nested", "settings.json"), "{}");
        File.WriteAllText(_folder.Combine("keep.txt"), "keep");
        var autoStart = new AutoStart(_key);
        autoStart.Enable(@"C:\Example\TurboSkimmer.exe");
        var uninstaller = new Uninstaller(settings, autoStart, _mutex);

        UninstallResult result = uninstaller.Run();

        Assert.True(result.Success);
        Assert.Contains("You can now delete TurboSkimmer.exe.", result.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(settings));
        Assert.False(autoStart.IsEnabled());
        Assert.True(File.Exists(_folder.Combine("keep.txt")));
        Assert.True(uninstaller.Run().Success);
    }

    [Fact]
    public void Run_InstanceExists_KeepsSettingsAndRegistry()
    {
        StaRunner.Run(() =>
        {
            using SingleInstance? running = SingleInstance.TryAcquire(_mutex);
            Assert.NotNull(running);
            File.WriteAllText(_folder.Combine("settings.json"), "{}");
            var autoStart = new AutoStart(_key);
            autoStart.Enable(@"C:\Example\TurboSkimmer.exe");

            UninstallResult result = new Uninstaller(_folder.Path, autoStart, _mutex).Run();

            Assert.False(result.Success);
            Assert.Contains("exit Turbo Skimmer", result.Message, StringComparison.Ordinal);
            Assert.True(autoStart.IsEnabled());
            Assert.True(File.Exists(_folder.Combine("settings.json")));
        });
    }
}

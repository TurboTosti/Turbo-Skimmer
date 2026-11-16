using System.IO;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Startup;

public sealed class UninstallerTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly TestRegistryKey _registryKey;
    private readonly TempFolder _folder = new();
    private readonly string _key;
    private readonly string _mutex = @"Local\TurboSkimmer.Tests." + Guid.NewGuid().ToString("N");

    public UninstallerTests(ITestOutputHelper output) : this(output, new TestRegistryKey()) { }

    /// <summary>For <see cref="TestRegistryKeyTests"/>: a key with an injected creation.</summary>
    internal UninstallerTests(ITestOutputHelper output, TestRegistryKey registryKey)
    {
        _output = output;
        _registryKey = registryKey;
        _key = registryKey.Path;
    }

    public void Dispose()
    {
        _registryKey.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void Run_NotRunning_RemovesSettingsAndAutostartButKeepsOtherFiles()
    {
        if (!_registryKey.TryCreate(_output)) return;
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
        if (!_registryKey.TryCreate(_output)) return;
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

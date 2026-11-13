using System.IO;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Startup;

public sealed class UninstallerWorkflowTests
{
    [Fact]
    public void Run_InjectedRegistryRemoval_DeletesOnlySettingsAndReleasesMutex()
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            string settings = folder.Combine("settings");
            Directory.CreateDirectory(Path.Combine(settings, "nested"));
            File.WriteAllText(Path.Combine(settings, "nested", "settings.json"), "{}");
            File.WriteAllText(folder.Combine("keep.txt"), "keep");
            string mutex = @"Local\TurboSkimmer.Tests." + Guid.NewGuid().ToString("N");
            int removals = 0;
            var uninstaller = new Uninstaller(settings, () => removals++, mutex);

            Assert.True(uninstaller.Run().Success);

            Assert.Equal(1, removals);
            Assert.False(Directory.Exists(settings));
            Assert.True(File.Exists(folder.Combine("keep.txt")));
            using SingleInstance? acquired = SingleInstance.TryAcquire(mutex);
            Assert.NotNull(acquired);
            Assert.False(uninstaller.Run().Success);
            Assert.Equal(1, removals);
        });
    }

    [Fact]
    public void Run_SettingsFileLocked_ReportsFailureAndCanRetry()
    {
        using var folder = new TempFolder();
        string settings = folder.Combine("settings");
        Directory.CreateDirectory(settings);
        string file = Path.Combine(settings, "settings.json");
        File.WriteAllText(file, "{}");
        string mutex = @"Local\TurboSkimmer.Tests." + Guid.NewGuid().ToString("N");
        var uninstaller = new Uninstaller(settings, () => { }, mutex);
        using (FileStream locked = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            UninstallResult result = uninstaller.Run();
            Assert.False(result.Success);
            Assert.Contains("could not remove all", result.Message, StringComparison.Ordinal);
            Assert.True(File.Exists(file));
        }

        Assert.True(uninstaller.Run().Success);
        Assert.False(Directory.Exists(settings));
    }
}

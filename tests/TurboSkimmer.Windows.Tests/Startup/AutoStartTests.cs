using Microsoft.Win32;
using TurboSkimmer.Startup;
using TurboSkimmer.Windows.Tests.TestSupport;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.Startup;

public sealed class AutoStartTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly TestRegistryKey _key;
    private readonly string _keyPath;

    public AutoStartTests(ITestOutputHelper output) : this(output, new TestRegistryKey()) { }

    /// <summary>For <see cref="TestRegistryKeyTests"/>: a key with an injected creation.</summary>
    internal AutoStartTests(ITestOutputHelper output, TestRegistryKey key)
    {
        _output = output;
        _key = key;
        _keyPath = key.Path;
    }

    public void Dispose() => _key.Dispose();

    [Fact]
    public void Enable_PathWithSpaces_WritesQuotedCommandAndDisableRemovesOnlyItsValue()
    {
        if (!_key.TryCreate(_output)) return;
        var autoStart = new AutoStart(_keyPath);
        Assert.False(autoStart.IsEnabled());
        autoStart.Disable();
        autoStart.Enable(@"C:\Apps with spaces\TurboSkimmer.exe");
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_keyPath, writable: true)!)
        {
            Assert.Equal("\"C:\\Apps with spaces\\TurboSkimmer.exe\" --autostart", key.GetValue(AutoStart.ValueName));
            key.SetValue("OtherApp", "keep");
        }
        Assert.True(autoStart.IsEnabled());
        autoStart.Disable();
        Assert.False(autoStart.IsEnabled());
        using RegistryKey remaining = Registry.CurrentUser.OpenSubKey(_keyPath)!;
        Assert.Equal("keep", remaining.GetValue("OtherApp"));
    }

    [Fact]
    public void Refresh_EnabledWithMovedExe_UpdatesPathAndRepairsMissingEntry()
    {
        if (!_key.TryCreate(_output)) return;
        var autoStart = new AutoStart(_keyPath);
        autoStart.Enable(@"C:\Old\TurboSkimmer.exe");
        autoStart.Refresh(true, @"D:\New folder\TurboSkimmer.exe");
        using (RegistryKey key = Registry.CurrentUser.OpenSubKey(_keyPath)!)
            Assert.Equal("\"D:\\New folder\\TurboSkimmer.exe\" --autostart", key.GetValue(AutoStart.ValueName));
        autoStart.Disable();
        autoStart.Refresh(false, @"D:\New folder\TurboSkimmer.exe");
        Assert.False(autoStart.IsEnabled());
        autoStart.Refresh(true, @"D:\New folder\TurboSkimmer.exe");
        Assert.True(autoStart.IsEnabled());
    }
}

using Microsoft.Win32;
using Xunit.Abstractions;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// A private test key <c>HKCU\Software\TurboSkimmer.Tests\&lt;guid&gt;</c> for one test class instance (AGENTS.md
/// safety rules). Tests never write the real Run key or other real keys. Dispose deletes the key tree.
/// </summary>
/// <remarks>
/// A sandbox (for example the Codex sandbox) denies every write under HKCU. Then only the creation of the test
/// key may skip the test: <see cref="TryCreate"/> catches <see cref="UnauthorizedAccessException"/> from the
/// creation and nothing else. A failure after the creation still fails the test. Use it like
/// <c>if (!_key.TryCreate(output)) return;</c> as the first line of each test that writes the registry.
/// </remarks>
internal sealed class TestRegistryKey : IDisposable
{
    /// <summary>The line that a skipped test prints. The final review accepts no such line outside a sandbox.</summary>
    public const string SkippedLine = "SKIPPED: the registry is not accessible";

    /// <summary>The parent of every test key.</summary>
    public const string Root = @"Software\TurboSkimmer.Tests\";

    private readonly Action<string> _create;
    private bool _created;

    /// <param name="create">Creates the key at the given HKCU path. Tests of this class inject a failure here.</param>
    public TestRegistryKey(Action<string>? create = null)
    {
        _create = create ?? CreateUnderCurrentUser;
    }

    /// <summary>The key path under HKCU.</summary>
    public string Path { get; } = Root + Guid.NewGuid().ToString("N");

    /// <summary>Creates the key. If the registry denies the creation, prints <see cref="SkippedLine"/> and gives false.</summary>
    public bool TryCreate(ITestOutputHelper output)
    {
        try
        {
            _create(Path);
        }
        catch (UnauthorizedAccessException)
        {
            output.WriteLine(SkippedLine);
            return false;
        }

        _created = true;
        return true;
    }

    public void Dispose()
    {
        if (_created) Registry.CurrentUser.DeleteSubKeyTree(Path, throwOnMissingSubKey: false);
    }

    private static void CreateUnderCurrentUser(string path)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(path);
    }
}

/// <summary>Keeps the lines that a test writes, so that a test can check them.</summary>
internal sealed class RecordingOutput : ITestOutputHelper
{
    public List<string> Lines { get; } = [];

    public void WriteLine(string message) => Lines.Add(message);

    public void WriteLine(string format, params object[] args) =>
        Lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, format, args));
}

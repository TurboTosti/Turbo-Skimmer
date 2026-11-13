using System.IO;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>A new empty folder under the system temp folder, deleted on Dispose. Tests never touch the real
/// %AppData%\TurboSkimmer folder.</summary>
internal sealed class TempFolder : IDisposable
{
    public TempFolder()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TurboSkimmer.Windows.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    /// <summary>The full path of the folder.</summary>
    public string Path { get; }

    /// <summary>A path inside the folder.</summary>
    public string Combine(params string[] parts) => System.IO.Path.Combine([Path, .. parts]);

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file is still open somewhere. The system temp folder is cleaned later.
        }
    }
}

using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Diagnostics;

/// <summary>The error log. Every test uses its own temp folder, never the real %AppData%\TurboSkimmer.</summary>
public sealed class ErrorLogTests : IDisposable
{
    private readonly TempFolder _folder = new();

    private string LogPath => _folder.Combine("TurboSkimmer", ErrorLog.FileName);

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Write_NewFolder_CreatesTheFileWithTheMessage()
    {
        var log = new ErrorLog(LogPath);

        log.Write("The overlay failed at the Ocr stage.");

        string text = File.ReadAllText(LogPath);
        Assert.Contains("The overlay failed at the Ocr stage.", text, StringComparison.Ordinal);
        Assert.EndsWith(Environment.NewLine, text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_Exception_AddsTypeHresultMessageAndStackTrace()
    {
        var log = new ErrorLog(LogPath);
        COMException error = Thrown(new COMException("Access is denied.", unchecked((int)0x80070005)));

        log.Write("OCR failed.", error);

        string text = File.ReadAllText(LogPath);
        Assert.Contains("System.Runtime.InteropServices.COMException (HRESULT 0x80070005)", text, StringComparison.Ordinal);
        Assert.Contains("Access is denied.", text, StringComparison.Ordinal);
        Assert.Contains(nameof(Thrown), text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_FullLog_KeepsTheNewestHalfFromAnEntryStartAndStaysUnderTheLimit()
    {
        const long Limit = 4096;
        var log = new ErrorLog(LogPath, Limit);

        for (int i = 0; i < 400; i++)
        {
            log.Write($"Entry {i:D3}", i % 7 == 0 ? Thrown(new InvalidOperationException($"Detail {i:D3}")) : null);
            Assert.True(new FileInfo(LogPath).Length <= Limit, $"The log has {new FileInfo(LogPath).Length} bytes after entry {i}.");
        }

        string text = File.ReadAllText(LogPath);
        Assert.Contains("Entry 399", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Entry 000", text, StringComparison.Ordinal);
        // The file starts with a whole entry: a time stamp, not an indented detail line or a part of a line.
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3} [+-]\d{2}:\d{2}  Entry \d{3}", text);
    }

    [Fact]
    public void Write_TrimmedLog_IsAtLeastHalfFullAfterwards()
    {
        const long Limit = 2048;
        var log = new ErrorLog(LogPath, Limit);

        for (int i = 0; i < 200; i++)
        {
            log.Write($"Entry {i:D3} with some words to fill the line");
        }

        long length = new FileInfo(LogPath).Length;
        Assert.InRange(length, Limit / 2 - 200, Limit);
    }

    [Fact]
    public void Write_HugeEntry_IsCutSoTheLogStaysUnderTheLimit()
    {
        const long Limit = 2048;
        var log = new ErrorLog(LogPath, Limit);
        log.Write("First");

        log.Write(new string('x', 10_000) + "é");

        string text = File.ReadAllText(LogPath, Encoding.UTF8);
        Assert.True(new FileInfo(LogPath).Length <= Limit);
        Assert.Contains("[cut]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_FolderCannotBeMade_DoesNotThrow()
    {
        // A file where the folder should be: CreateDirectory fails with an IOException.
        string blocker = _folder.Combine("blocked");
        File.WriteAllText(blocker, "not a folder");
        var log = new ErrorLog(Path.Combine(blocker, ErrorLog.FileName));

        log.Write("This entry is dropped.");

        Assert.False(File.Exists(Path.Combine(blocker, ErrorLog.FileName)));
    }

    [Fact]
    public void Write_ManyThreads_LosesNoEntry()
    {
        var log = new ErrorLog(LogPath);

        Parallel.For(0, 200, i => log.Write($"Parallel {i:D3}"));

        string text = File.ReadAllText(LogPath);
        for (int i = 0; i < 200; i++)
        {
            Assert.Contains($"Parallel {i:D3}", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DefaultPath_Always_IsErrorsLogInTurboSkimmerUnderAppData()
    {
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TurboSkimmer", "errors.log");

        Assert.Equal(expected, ErrorLog.DefaultPath());
        Assert.Equal(256 * 1024, ErrorLog.DefaultMaxBytes);
    }

    [Fact]
    public void Constructor_TinyLimit_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ErrorLog(LogPath, 100));
    }

    /// <summary>Throws and catches the exception, so it has a stack trace.</summary>
    private static T Thrown<T>(T exception)
        where T : Exception
    {
        try
        {
            throw exception;
        }
        catch (T caught)
        {
            return caught;
        }
    }
}

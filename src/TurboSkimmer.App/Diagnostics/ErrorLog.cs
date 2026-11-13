using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using TurboSkimmer.Settings;

namespace TurboSkimmer.Diagnostics;

/// <summary>Takes error details for the user or a developer to read later.</summary>
/// <remarks>Privacy (R17): never pass recognised screen text, in the message or in an exception message.</remarks>
internal interface IErrorLog
{
    /// <summary>Adds one entry. It never throws.</summary>
    /// <param name="message">What went wrong, in plain English. No screen text.</param>
    /// <param name="error">The exception, or null. The entry gets its type, HRESULT, message and stack trace.</param>
    void Write(string message, Exception? error = null);
}

/// <summary>
/// Writes errors to %AppData%\TurboSkimmer\errors.log (D10), at most <see cref="MaxBytes"/> bytes. When the next
/// entry does not fit, the log keeps only its newest half and then adds the entry.
/// </summary>
/// <remarks>
/// <para>Thread-safe. A failure to write (a full disk, a locked file) never reaches the caller: the log reports it
/// with <see cref="Trace"/> and drops the entry.</para>
/// <para>Privacy (R17): the log holds only what callers pass. No caller passes recognised screen text.</para>
/// </remarks>
internal sealed class ErrorLog : IErrorLog
{
    /// <summary>The log file name, next to settings.json.</summary>
    public const string FileName = "errors.log";

    /// <summary>The default size limit: 256 KB (D10).</summary>
    public const long DefaultMaxBytes = 256 * 1024;

    /// <summary>The smallest size limit. Below it, one stack trace would not fit.</summary>
    public const long MinMaxBytes = 1024;

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _lock = new();

    /// <summary>Makes a log for one file. Nothing is written yet.</summary>
    /// <param name="path">The log file, for example <see cref="DefaultPath"/>.</param>
    /// <param name="maxBytes">The size limit in bytes, at least <see cref="MinMaxBytes"/>.</param>
    public ErrorLog(string path, long maxBytes = DefaultMaxBytes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxBytes, MinMaxBytes);
        FilePath = Path.GetFullPath(path);
        MaxBytes = maxBytes;
    }

    /// <summary>The full path of the log file.</summary>
    public string FilePath { get; }

    /// <summary>The log file is never larger than this many bytes.</summary>
    public long MaxBytes { get; }

    /// <summary>%AppData%\TurboSkimmer\errors.log.</summary>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), SettingsStore.FolderName, FileName);

    /// <inheritdoc />
    public void Write(string message, Exception? error = null)
    {
        byte[] entry = Encode(Format(DateTimeOffset.Now, message, error));
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                Append(entry);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"Turbo Skimmer could not write to {FilePath}: {exception.Message}");
            }
        }
    }

    /// <summary>One entry: a time stamp and the message on the first line, then the exception type, HRESULT,
    /// message and stack trace, indented.</summary>
    internal static string Format(DateTimeOffset time, string message, Exception? error)
    {
        var text = new StringBuilder();
        text.Append(time.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append("  ")
            .Append(string.IsNullOrWhiteSpace(message) ? "(no message)" : message.Trim())
            .AppendLine();
        if (error is not null)
        {
            text.Append("    ").Append(error.GetType().FullName)
                .Append(CultureInfo.InvariantCulture, $" (HRESULT 0x{error.HResult:X8})").AppendLine();
            foreach (string line in error.ToString().Split('\n'))
            {
                text.Append("    ").Append(line.TrimEnd('\r')).AppendLine();
            }
        }

        return text.ToString();
    }

    /// <summary>Encodes the entry. An entry longer than half the limit is cut, so that one entry always fits
    /// after a trim.</summary>
    private byte[] Encode(string entry)
    {
        byte[] bytes = Utf8NoBom.GetBytes(entry);
        if (bytes.Length <= MaxBytes / 2)
        {
            return bytes;
        }

        // A UTF-8 character has at most 3 bytes per UTF-16 char, so MaxBytes / 8 chars stay below MaxBytes / 2.
        string cut = entry[..(int)(MaxBytes / 8)];
        if (char.IsHighSurrogate(cut[^1]))
        {
            cut = cut[..^1];
        }

        return Utf8NoBom.GetBytes(cut + " [cut]" + Environment.NewLine);
    }

    /// <summary>Adds the entry. When it does not fit, first keeps only the newest half of the file, from the start
    /// of a line.</summary>
    private void Append(byte[] entry)
    {
        using var stream = new FileStream(FilePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        if (stream.Length + entry.Length > MaxBytes)
        {
            byte[] newest = ReadNewestHalf(stream);
            stream.SetLength(0);
            stream.Write(newest);
        }

        stream.Seek(0, SeekOrigin.End);
        stream.Write(entry);
    }

    /// <summary>The newest entries in the last <see cref="MaxBytes"/> / 2 bytes of the file. The first, partial
    /// entry is left out.</summary>
    private byte[] ReadNewestHalf(FileStream stream)
    {
        long start = Math.Max(0, stream.Length - (MaxBytes / 2));
        var tail = new byte[stream.Length - start];
        stream.Seek(start, SeekOrigin.Begin);
        stream.ReadExactly(tail);
        return start == 0 ? tail : tail[FirstEntryStart(tail)..];
    }

    /// <summary>The index of the first line that starts an entry (a time stamp, not an indented detail line), or
    /// the length when there is none. '\n' is one byte in UTF-8 and is never part of another character, so the
    /// cut is on a character boundary.</summary>
    private static int FirstEntryStart(byte[] tail)
    {
        for (int i = 1; i < tail.Length; i++)
        {
            if (tail[i - 1] == (byte)'\n' && tail[i] is not ((byte)' ' or (byte)'\r' or (byte)'\n'))
            {
                return i;
            }
        }

        return tail.Length;
    }
}

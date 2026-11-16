using System.IO;
using System.Text.Json;

namespace TurboSkimmer.Privacy;

internal interface IPrivacyBackupStore
{
    /// <summary>The saved values, or null if no backup exists.</summary>
    /// <exception cref="InvalidPrivacyBackupException">The file exists, but its content is not a valid backup.</exception>
    PrivacyValue?[]? Load(PrivacyOption option);

    void Save(PrivacyOption option, PrivacyValue?[] values);

    /// <summary>Deletes the option's backup file. A missing file is not an error.</summary>
    void Delete(PrivacyOption option);
}

/// <summary>
/// A backup file that Windows could read, but that has no valid backup in it (bad JSON, missing fields, a wrong
/// value count, or an unknown value type). The message and <see cref="ErrorType"/> never contain file content.
/// </summary>
internal sealed class InvalidPrivacyBackupException(string errorType)
    : Exception("The privacy backup file is not valid.")
{
    /// <summary>The type name of the parse or check error, for example <c>JsonException</c>.</summary>
    public string ErrorType { get; } = errorType;
}

/// <summary>Keep the last pre-enable values, including missing values and registry types, across app starts.</summary>
internal sealed class PrivacyBackupStore(string folder) : IPrivacyBackupStore
{
    public PrivacyValue?[]? Load(PrivacyOption option)
    {
        string text;
        try
        {
            text = File.ReadAllText(FilePath(option));
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
        // Other IOException and UnauthorizedAccessException go to the caller: a locked file can still hold
        // the user's old values, so it is not a bad file.

        try
        {
            PrivacyValue?[]? values = JsonSerializer.Deserialize<PrivacyValue?[]>(text);
            if (values is null || values.Length != option.Settings.Count)
                throw new InvalidDataException("The privacy backup does not match the option.");
            foreach (PrivacyValue? value in values)
            {
                if (value is not null) Check(value);
            }
            return values;
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or NotSupportedException)
        {
            // Do not keep the inner exception: a parser message can quote a part of the file.
            throw new InvalidPrivacyBackupException(error.GetType().Name);
        }
    }

    public void Save(PrivacyOption option, PrivacyValue?[] values)
    {
        Directory.CreateDirectory(folder);
        string path = FilePath(option);
        string temp = path + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, values);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public void Delete(PrivacyOption option) => File.Delete(FilePath(option));

    /// <summary>A saved value must give the same registry object that a restore writes later.</summary>
    private static void Check(PrivacyValue value)
    {
        if (value.Data is null) throw new InvalidDataException("A saved registry value has no data.");
        object? decoded;
        try
        {
            decoded = PrivacyRegistry.Decode(value);
        }
        catch (InvalidOperationException)
        {
            throw new InvalidDataException("A saved registry value type is not supported.");
        }

        if (decoded is null || decoded is string[] parts && parts.Any(part => part is null))
            throw new InvalidDataException("A saved registry value has no data.");
    }

    private string FilePath(PrivacyOption option) => Path.Combine(folder, "privacy-" + option.Id + ".json");
}

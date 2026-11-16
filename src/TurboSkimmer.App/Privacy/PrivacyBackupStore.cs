using System.IO;
using System.Text.Json;

namespace TurboSkimmer.Privacy;

internal interface IPrivacyBackupStore
{
    PrivacyValue?[]? Load(PrivacyOption option);
    void Save(PrivacyOption option, PrivacyValue?[] values);
}

/// <summary>Keep the last pre-enable values, including missing values and registry types, across app starts.</summary>
internal sealed class PrivacyBackupStore(string folder) : IPrivacyBackupStore
{
    public PrivacyValue?[]? Load(PrivacyOption option)
    {
        string path = FilePath(option);
        try
        {
            var values = JsonSerializer.Deserialize<PrivacyValue?[]>(File.ReadAllText(path));
            if (values is null || values.Length != option.Settings.Count)
                throw new InvalidDataException("The privacy backup does not match the option.");
            return values;
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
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

    private string FilePath(PrivacyOption option) => Path.Combine(folder, "privacy-" + option.Id + ".json");
}

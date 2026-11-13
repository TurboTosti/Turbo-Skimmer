using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TurboSkimmer.Settings;

/// <summary>The result of <see cref="SettingsStore.Load"/>: valid settings and one plain-English warning for
/// each problem that was fixed.</summary>
public sealed record SettingsLoadResult(AppSettings Settings, IReadOnlyList<string> Warnings);

/// <summary>
/// Reads and writes <see cref="AppSettings"/> as JSON (D10: camelCase, enums as strings, indented). This is the
/// only Core class with file I/O. It takes its path as a parameter, so tests use a temp folder.
/// </summary>
public sealed class SettingsStore
{
    /// <summary>The folder name under %AppData%.</summary>
    public const string FolderName = "TurboSkimmer";

    /// <summary>The settings file name.</summary>
    public const string FileName = "settings.json";

    /// <summary>The suffix of the copy of a file that could not be read.</summary>
    public const string BadSuffix = ".bad";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        // The user may edit the file by hand: write "Ctrl+Alt+B" and non-ASCII font names as they are, not as
        // \u-escapes. The file is never put into HTML, so the HTML-safe escaping is not needed.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new LenientEnumConverterFactory() },
    };

    /// <summary>Makes a store for one settings file. Nothing is read or written yet.</summary>
    /// <param name="path">The settings file, for example <see cref="DefaultPath"/>.</param>
    public SettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        FilePath = Path.GetFullPath(path);
    }

    /// <summary>The full path of the settings file.</summary>
    public string FilePath { get; }

    /// <summary>The path of the copy of a file that could not be read: settings.json.bad.</summary>
    public string BadCopyPath => FilePath + BadSuffix;

    /// <summary>%AppData%\TurboSkimmer\settings.json (R19, D10).</summary>
    public static string DefaultPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName, FileName);

    /// <summary>
    /// Reads the settings. A missing file gives the defaults without a warning. A file that cannot be read or
    /// is not valid JSON is copied to settings.json.bad, and the defaults are used with a warning. Unknown
    /// fields are ignored. The result is always validated (<see cref="AppSettings.Validate"/>).
    /// </summary>
    public SettingsLoadResult Load()
    {
        if (!File.Exists(FilePath))
        {
            return new SettingsLoadResult(new AppSettings(), []);
        }

        var warnings = new List<string>();
        AppSettings settings = ReadFile(warnings) ?? new AppSettings();
        AppSettings valid = settings.Validate(out IReadOnlyList<string> validation);
        warnings.AddRange(validation);
        return new SettingsLoadResult(valid, warnings);
    }

    /// <summary>
    /// Writes the settings. It creates the folder, writes a temp file in the same folder and then replaces the
    /// old file in one step, so a crash never leaves a half-written settings file.
    /// </summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string folder = Path.GetDirectoryName(FilePath)!;
        Directory.CreateDirectory(folder);
        string temp = Path.Combine(folder, $"{Path.GetFileName(FilePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, settings, JsonOptions);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temp, FilePath, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    /// <summary>Reads and parses the file. Returns null after it added a warning, when that fails.</summary>
    private AppSettings? ReadFile(List<string> warnings)
    {
        string json;
        try
        {
            json = File.ReadAllText(FilePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            string copy = KeepCopy();
            warnings.Add($"Turbo Skimmer could not open the settings file, so it uses the default settings.{copy}");
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? throw new JsonException("The file contains null.");
        }
        catch (JsonException ex)
        {
            string where = ex.LineNumber is long line ? $" (line {line + 1})" : string.Empty;
            string copy = KeepCopy();
            warnings.Add($"The settings file is damaged{where}, so Turbo Skimmer uses the default settings.{copy}");
            return null;
        }
    }

    /// <summary>Copies the unusable file to settings.json.bad, so the next save does not lose it.</summary>
    /// <returns>A sentence for the warning that says where the copy is, or that there is none.</returns>
    private string KeepCopy()
    {
        try
        {
            File.Copy(FilePath, BadCopyPath, overwrite: true);
            return $" A copy of the old file is in {Path.GetFileName(BadCopyPath)}.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return " Turbo Skimmer could not make a copy of the old file.";
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The temp file stays behind. It is harmless: the next save uses a new name.
        }
    }

    /// <summary>
    /// Writes enums as camelCase strings and reads them case-insensitively. An unknown name or number does not
    /// make the whole file unusable: it reads as an undefined value, which <see cref="AppSettings.Validate"/>
    /// sets back to the default with a warning.
    /// </summary>
    private sealed class LenientEnumConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options) =>
            (JsonConverter)Activator.CreateInstance(typeof(LenientEnumConverter<>).MakeGenericType(typeToConvert))!;
    }

    private sealed class LenientEnumConverter<T> : JsonConverter<T>
        where T : struct, Enum
    {
        /// <summary>A value outside the enum. Validate sees it with Enum.IsDefined.</summary>
        private static T Undefined => (T)Enum.ToObject(typeof(T), -1);

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.String:
                    string? name = reader.GetString();
                    foreach (string known in Enum.GetNames<T>())
                    {
                        if (known.Equals(name, StringComparison.OrdinalIgnoreCase))
                        {
                            return Enum.Parse<T>(known);
                        }
                    }

                    return Undefined;
                case JsonTokenType.Number:
                    return reader.TryGetInt32(out int number) ? (T)Enum.ToObject(typeof(T), number) : Undefined;
                default:
                    // null, an object or an array: skip the whole value.
                    reader.Skip();
                    return Undefined;
            }
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
        {
            string name = value.ToString();
            writer.WriteStringValue(Enum.IsDefined(value) ? JsonNamingPolicy.CamelCase.ConvertName(name) : name);
        }
    }
}

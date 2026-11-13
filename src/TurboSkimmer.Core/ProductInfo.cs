using System.Reflection;

namespace TurboSkimmer;

/// <summary>Product name and version, shared by the app, the tray and the release script.</summary>
public static class ProductInfo
{
    /// <summary>The name the user sees.</summary>
    public const string DisplayName = "Turbo Skimmer";

    /// <summary>The version from Directory.Build.props, for example "0.1.0".</summary>
    public static string Version { get; } = ReadVersion();

    private static string ReadVersion()
    {
        Assembly assembly = typeof(ProductInfo).Assembly;
        string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(informational))
        {
            return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        }

        // A "+metadata" suffix (for example a commit id) is not part of the version the user sees.
        int plus = informational.IndexOf('+', StringComparison.Ordinal);
        return plus < 0 ? informational : informational[..plus];
    }
}

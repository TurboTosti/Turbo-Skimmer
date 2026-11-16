using System.IO;
using System.Text.RegularExpressions;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Keeps <see cref="XamlCollection"/> complete. A test file that loads WPF XAML must be in the collection. A file in
/// the collection must load XAML, so that other test classes stay parallel. The tests read the source files.
/// </summary>
public sealed partial class XamlCollectionTests
{
    private static readonly string[] KnownXamlFiles = ["App.xaml", "Settings/SettingsWindow.xaml"];

    private static readonly string[] KnownXamlCreators = ["Program.cs", "Startup/AppHost.cs"];

    [Fact]
    public void AppSource_XamlFilesAndTheirCreators_AreTheKnownEntryPoints()
    {
        string app = Path.Combine(FindRepoRoot(), "src", "TurboSkimmer.App");

        // If this fails, add the new XAML class or creator to XamlEntryPoint and put its test classes in XamlCollection.
        Assert.Equal(KnownXamlFiles, SourceFiles(app, "*.xaml").Select(file => file.Name));
        Assert.Equal(KnownXamlCreators, SourceFiles(app, "*.cs")
            .Where(file => !file.Name.EndsWith(".xaml.cs", StringComparison.OrdinalIgnoreCase))
            .Where(file => XamlCreator().IsMatch(File.ReadAllText(file.FullPath)))
            .Select(file => file.Name));
    }

    [Fact]
    public void TestSource_FilesThatLoadXaml_AreExactlyTheFilesInXamlCollection()
    {
        string tests = Path.Combine(FindRepoRoot(), "tests", "TurboSkimmer.Windows.Tests");
        var files = SourceFiles(tests, "*.cs").Select(file => (file.Name, Text: File.ReadAllText(file.FullPath))).ToList();

        string[] loadXaml = files.Where(file => XamlEntryPoint().IsMatch(file.Text)).Select(file => file.Name).ToArray();
        string[] inCollection = files.Where(file => InXamlCollection().IsMatch(file.Text)).Select(file => file.Name).ToArray();

        // The known classes prove that the scan finds the files.
        Assert.Contains("Settings/SettingsWindowTests.cs", loadXaml);
        Assert.Contains("Privacy/PrivacyWindowTests.cs", loadXaml);
        Assert.Contains("Startup/AppHostTests.cs", loadXaml);
        Assert.Equal(loadXaml, inCollection);
    }

    /// <summary>Code that loads XAML: it creates a XAML class, or a class in src that creates one. Keep it in step
    /// with <see cref="KnownXamlFiles"/> and <see cref="KnownXamlCreators"/>.</summary>
    [GeneratedRegex(@"\bnew\s+(?:TurboSkimmer\.)?(?:App|SettingsWindow|AppHost)\s*\(" +
        @"|\b(?:SettingsWindow|AppHost)\s+\w+\s*=\s*new\s*\(|\bAppHost\.Create\s*\(|\bProgram\.Main\s*\(",
        RegexOptions.CultureInvariant)]
    private static partial Regex XamlEntryPoint();

    /// <summary>Code in src that creates a XAML class (<c>App</c> or <c>SettingsWindow</c>).</summary>
    [GeneratedRegex(@"\bnew\s+(?:App|SettingsWindow)\s*\(|\b(?:App|SettingsWindow)\s+\w+\s*=\s*new\s*\(", RegexOptions.CultureInvariant)]
    private static partial Regex XamlCreator();

    /// <summary>The attribute at the start of a line, so that a doc comment that names it does not count.</summary>
    [GeneratedRegex(@"^\s*\[Collection\(XamlCollection\.Name\)\]", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex InXamlCollection();

    /// <summary>The source files below <paramref name="folder"/>, without build output. Name is the relative path with
    /// forward slashes. The order is ordinal by name.</summary>
    private static IEnumerable<(string Name, string FullPath)> SourceFiles(string folder, string pattern) =>
        Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetRelativePath(folder, file).Replace('\\', '/'), FullPath: file))
            .Where(file => !file.Name.StartsWith("bin/", StringComparison.OrdinalIgnoreCase)
                && !file.Name.StartsWith("obj/", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.Name, StringComparer.Ordinal);

    /// <summary>The first folder above the test binaries that holds TurboSkimmer.sln.</summary>
    private static string FindRepoRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "TurboSkimmer.sln"))) return folder.FullName;
        }

        throw new DirectoryNotFoundException($"No folder above {AppContext.BaseDirectory} contains TurboSkimmer.sln.");
    }
}

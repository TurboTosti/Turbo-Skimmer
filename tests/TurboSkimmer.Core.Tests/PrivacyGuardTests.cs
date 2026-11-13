using TurboSkimmer.Core.Tests.TestSupport;

namespace TurboSkimmer.Core.Tests;

/// <summary>
/// R17: Turbo Skimmer is 100% local. It makes no network calls, sends no telemetry and never saves a screenshot
/// to disk. This guard scans every *.cs file under src/ and fails on APIs that could break that promise.
/// </summary>
public sealed class PrivacyGuardTests
{
    /// <summary>
    /// The banned tokens. Why each one: System.Net, HttpClient, WebClient, WebRequest and Sockets open network
    /// connections (R17: no network, no telemetry). BitmapEncoder (PngBitmapEncoder, JpegBitmapEncoder, ...),
    /// Image.Save and Bitmap.Save write images to disk (R17: screenshots never saved to disk).
    /// The match ignores case, so a variable such as <c>bitmap.Save(...)</c> is caught too.
    /// </summary>
    private static readonly string[] BannedTokens =
    [
        "System.Net",
        "HttpClient",
        "WebClient",
        "WebRequest",
        "Sockets",
        "BitmapEncoder",
        "Image.Save",
        "Bitmap.Save",
    ];

    /// <summary>Build output folders. obj/ holds SDK-generated files such as the implicit
    /// "global using System.Net.Http;", which is not our code.</summary>
    private static readonly string[] SkippedFolders = ["bin", "obj"];

    public static TheoryData<string> Tokens() => [.. BannedTokens];

    [Fact]
    public void Source_UnderSrc_UsesNoNetworkOrImageFileApi()
    {
        string src = Path.Combine(RepoRoot.Find(), "src");

        (int files, List<string> violations) = Scan(src);

        Assert.True(files >= 3, $"Only {files} .cs files found under {src}: the scan looks in the wrong place.");
        Assert.True(violations.Count == 0,
            "Banned APIs found (R17: no network, no screenshots on disk):" + Environment.NewLine +
            string.Join(Environment.NewLine, violations));
    }

    [Theory]
    [MemberData(nameof(Tokens))]
    public void Scan_FileWithBannedToken_ReportsFileLineAndToken(string token)
    {
        using var folder = new TempFolder();
        string file = folder.Combine("src", "Feature", "Leak.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllLines(file, ["namespace X;", "", $"// uses {token} here", "public sealed class Leak;"]);

        (int files, List<string> violations) = Scan(folder.Combine("src"));

        Assert.Equal(1, files);
        string violation = Assert.Single(violations);
        Assert.Contains(Path.Combine("Feature", "Leak.cs"), violation, StringComparison.Ordinal);
        Assert.Contains("line 3", violation, StringComparison.Ordinal);
        Assert.Contains(token, violation, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("var client = new httpclient();")]
    [InlineData("bitmap.Save(path);")]
    [InlineData("using System.Net.Http;")]
    public void Scan_DifferentCase_IsCaught(string line)
    {
        using var folder = new TempFolder();
        File.WriteAllText(folder.Combine("A.cs"), line);

        Assert.Single(Scan(folder.Path).Violations);
    }

    [Fact]
    public void Scan_BinObjAndOtherFileTypes_AreSkipped()
    {
        using var folder = new TempFolder();
        foreach (string skipped in SkippedFolders)
        {
            Directory.CreateDirectory(folder.Combine(skipped, "Release"));
            File.WriteAllText(folder.Combine(skipped, "Release", "Generated.g.cs"), "global using System.Net.Http;");
        }

        File.WriteAllText(folder.Combine("notes.md"), "HttpClient");
        File.WriteAllText(folder.Combine("Clean.cs"), "namespace X; public sealed class Clean;");

        (int files, List<string> violations) = Scan(folder.Path);

        Assert.Equal(1, files);
        Assert.Empty(violations);
    }

    /// <summary>Scans every *.cs file under <paramref name="root"/>, except in bin/ and obj/.</summary>
    /// <returns>The number of files scanned, and one "file (line n): token" entry per banned token found.</returns>
    private static (int Files, List<string> Violations) Scan(string root)
    {
        int files = 0;
        var violations = new List<string>();
        foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file);
            if (relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(part => SkippedFolders.Contains(part, StringComparer.OrdinalIgnoreCase)))
            {
                continue;
            }

            files++;
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                foreach (string token in BannedTokens)
                {
                    if (lines[i].Contains(token, StringComparison.OrdinalIgnoreCase))
                    {
                        violations.Add($"{relative} (line {i + 1}): {token}");
                    }
                }
            }
        }

        return (files, violations);
    }
}

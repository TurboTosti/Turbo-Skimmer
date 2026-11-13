namespace TurboSkimmer.Core.Tests.TestSupport;

/// <summary>Finds the repository root: the first folder above the test binaries that holds TurboSkimmer.sln.
/// It works on Windows and in Agent Manager's Linux check, where the source is in /work.</summary>
internal static class RepoRoot
{
    private const string SolutionFile = "TurboSkimmer.sln";

    /// <summary>The full path of the repository root.</summary>
    /// <exception cref="DirectoryNotFoundException">No folder above the test binaries holds TurboSkimmer.sln.</exception>
    public static string Find()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, SolutionFile)))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException($"No folder above {AppContext.BaseDirectory} contains {SolutionFile}.");
    }
}

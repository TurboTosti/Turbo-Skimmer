using System.Text.RegularExpressions;

namespace TurboSkimmer.Core.Tests;

public sealed class SmokeTests
{
    [Fact]
    public void Version_FromBuildProps_IsThreePartNumber()
    {
        Assert.Matches(new Regex(@"^\d+\.\d+\.\d+$"), ProductInfo.Version);
    }

    [Fact]
    public void DisplayName_Always_IsTurboSkimmer()
    {
        Assert.Equal("Turbo Skimmer", ProductInfo.DisplayName);
    }
}

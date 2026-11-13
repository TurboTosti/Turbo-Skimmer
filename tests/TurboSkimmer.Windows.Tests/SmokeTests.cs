using System.Reflection;

namespace TurboSkimmer.Windows.Tests;

/// <summary>Checks the App assembly without starting the app: no window, no tray icon.</summary>
public sealed class SmokeTests
{
    [Fact]
    public void AppAssemblyVersion_FromBuildProps_MatchesProductVersion()
    {
        Version? appVersion = typeof(TurboSkimmer.App).Assembly.GetName().Version;

        Assert.NotNull(appVersion);
        Assert.Equal(ProductInfo.Version, appVersion.ToString(3));
    }

    [Fact]
    public void App_XamlCompiled_HasInitializeComponent()
    {
        MethodInfo? method = typeof(TurboSkimmer.App).GetMethod("InitializeComponent", BindingFlags.Instance | BindingFlags.Public);

        Assert.NotNull(method);
    }
}

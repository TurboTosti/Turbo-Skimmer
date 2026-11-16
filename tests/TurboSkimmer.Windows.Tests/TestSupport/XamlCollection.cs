namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// The test classes that load WPF XAML run one after another, not in parallel with other tests. They create
/// <c>SettingsWindow</c>, directly or through <c>AppHost</c>.
/// Why: WPF reads each compiled XAML file through one shared <c>System.IO.Packaging.PackagePart</c>, and that part is not
/// thread-safe. If two STA threads load the same XAML at the same time, the part's stream list can break. After that,
/// every later load in the test process fails with a NullReferenceException in <c>PackagePart.IsStreamClosed</c>
/// (T23, 2026-11-16: 17 of 528 Windows tests failed in one run). The app loads XAML on one UI thread only.
/// <c>XamlCollectionTests</c> checks that every test class that loads XAML is in this collection.
/// <see cref="WpfRenderKeeper"/> keeps WPF's render system running for the collection, so the tests stay fast.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class XamlCollection : ICollectionFixture<WpfRenderKeeper>
{
    /// <summary>The collection name for <c>[Collection(XamlCollection.Name)]</c>.</summary>
    public const string Name = "WPF XAML windows";
}

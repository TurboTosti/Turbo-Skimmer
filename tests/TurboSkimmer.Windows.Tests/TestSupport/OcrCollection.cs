namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// The OCR test classes run one after another, not in parallel with other tests. Windows OCR uses several CPU
/// cores, so parallel OCR tests would slow each other down and make the timing test unreliable.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OcrCollection
{
    /// <summary>The collection name for <c>[Collection(OcrCollection.Name)]</c>.</summary>
    public const string Name = "Windows OCR";
}

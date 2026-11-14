namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>
/// Test classes that register the same real hotkeys (Ctrl+Alt+Win+F13..F22) run one after another. A hotkey belongs
/// to one registration only, so two classes in parallel would make each other's registrations fail. Other test
/// classes still run in parallel with this collection.
/// </summary>
[CollectionDefinition(Name)]
public sealed class HotkeyCollection
{
    /// <summary>The collection name for <c>[Collection(HotkeyCollection.Name)]</c>.</summary>
    public const string Name = "Ctrl+Alt+Win hotkeys";
}

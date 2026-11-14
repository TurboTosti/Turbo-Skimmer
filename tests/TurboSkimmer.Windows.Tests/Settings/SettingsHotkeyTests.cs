using TurboSkimmer.Hotkeys;
using TurboSkimmer.Settings;
using TurboSkimmer.Windows.Tests.TestSupport;

namespace TurboSkimmer.Windows.Tests.Settings;

/// <summary>Registers real hotkeys (Ctrl+Alt+Win+F13..F16, AGENTS.md safety rules). It shares
/// <see cref="HotkeyCollection"/> with <c>HotkeyServiceTests</c>, which also uses these keys.</summary>
[Collection(HotkeyCollection.Name)]
public sealed class SettingsHotkeyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Save_RealRegistrationConflict_KeepsOldHotkeysActive(bool liveConflict)
    {
        using var folder = new TempFolder();
        StaRunner.Run(() =>
        {
            var log = new FakeLog();
            var settings = new SettingsService(new SettingsStore(folder.Combine("settings.json")), log);
            var old = new AppSettings { Hotkey = "Ctrl+Alt+Win+F13", LiveHotkey = "Ctrl+Alt+Win+F14" };
            settings.Save(old);
            using var hotkeys = new HotkeyService();
            using var other = new HotkeyService();
            HotkeyGesture occupied = HotkeyGesture.Parse("Ctrl+Alt+Win+F15");
            Assert.True(hotkeys.Apply(HotkeyGesture.Parse(old.Hotkey), HotkeyGesture.Parse(old.LiveHotkey)).AllOk);
            Assert.True(other.Apply(occupied, HotkeyGesture.Parse("Ctrl+Alt+Win+F16")).AllOk);
            var editor = new SettingsEditor(settings, hotkeys.Apply, hotkeys.UnregisterAll, _ => { }, log);
            var draft = liveConflict ? old with { LiveHotkey = occupied.ToString() } : old with { Hotkey = occupied.ToString() };

            SettingsSaveResult result = editor.Save(draft);

            Assert.False(result.Success);
            Assert.NotNull(liveConflict ? result.LiveError : result.MainError);
            Assert.True(hotkeys.Current!.AllOk);
            Assert.Equal([HotkeyGesture.Parse(old.Hotkey), HotkeyGesture.Parse(old.LiveHotkey)], hotkeys.RegisteredGestures);
            Assert.Equal(old, settings.Current);
            Assert.Equal(old, new SettingsStore(settings.FilePath).Load().Settings);

            other.Dispose();
            Assert.True(editor.Save(draft).Success);
            Assert.Contains(occupied, hotkeys.RegisteredGestures);
        });
    }
}

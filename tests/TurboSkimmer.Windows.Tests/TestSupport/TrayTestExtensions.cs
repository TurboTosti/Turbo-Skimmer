using TurboSkimmer.Tray;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>Finds tray menu items by their text, so tests do not break when a later task adds an item.</summary>
internal static class TrayTestExtensions
{
    /// <summary>The menu item with the text <paramref name="text"/>.</summary>
    public static Forms.ToolStripMenuItem Item(this TrayIcon tray, string text) =>
        tray.MenuItems.OfType<Forms.ToolStripMenuItem>().Single(item => item.Text == text);
}

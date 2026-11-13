using System.IO;
using System.Windows.Media.Imaging;
using Drawing = System.Drawing;

namespace TurboSkimmer.Assets;

internal static class AppIcons
{
    internal static Stream Open(bool enabled) => typeof(AppIcons).Assembly.GetManifestResourceStream(
        $"TurboSkimmer.Assets.TurboSkimmer{(enabled ? "" : "-disabled")}.ico")!;

    internal static BitmapFrame LoadWindowIcon()
    {
        using Stream stream = Open(enabled: true);
        BitmapFrame frame = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        frame.Freeze();
        return frame;
    }

    // The clone owns its native handle after the resource stream closes.
    internal static Drawing.Icon Load(bool enabled, Drawing.Size size)
    {
        using Stream stream = Open(enabled);
        using var icon = new Drawing.Icon(stream, size);
        return (Drawing.Icon)icon.Clone();
    }
}

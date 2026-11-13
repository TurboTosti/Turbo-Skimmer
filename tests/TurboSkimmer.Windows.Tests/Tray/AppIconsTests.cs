using System.Drawing;
using System.IO;
using System.Windows.Media.Imaging;
using TurboSkimmer.Assets;
using TurboSkimmer.Settings;
using TurboSkimmer.Tray;
using TurboSkimmer.Windows.Tests.TestSupport;
using Forms = System.Windows.Forms;

namespace TurboSkimmer.Windows.Tests.Tray;

public sealed class AppIconsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Open_Resource_ContainsEveryRequiredSize(bool enabled)
    {
        StaRunner.Run(() =>
        {
            using Stream stream = AppIcons.Open(enabled);
            var decoder = new IconBitmapDecoder(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            Assert.Equal(new[] { 16, 20, 24, 32, 40, 48, 64, 256 },
                decoder.Frames.Select(frame => frame.PixelWidth).Order().ToArray());
            foreach (BitmapFrame frame in decoder.Frames)
                Assert.Equal(frame.PixelWidth, frame.PixelHeight);
            foreach (int size in new[] { 16, 24, 32 })
            {
                using Icon icon = AppIcons.Load(enabled, new Size(size, size));
                using Bitmap bitmap = icon.ToBitmap();
                Assert.Equal(size, bitmap.Width);
                Assert.Equal(0, bitmap.GetPixel(0, 0).A);
                Color badge = bitmap.GetPixel(size / 6, size / 2);
                Assert.True(badge.A > 0);
                if (enabled) Assert.True(badge.B > badge.R + 50);
                else
                {
                    Assert.Equal(badge.R, badge.G);
                    Assert.Equal(badge.G, badge.B);
                    Assert.InRange(badge.R, 100, 200);
                }
            }
        });
    }

    [Fact]
    public void Update_EnabledChanges_SelectsMatchingResourceAtTraySize()
    {
        StaRunner.Run(() =>
        {
            using var folder = new TempFolder();
            var settings = new SettingsService(new SettingsStore(folder.Combine("settings.json")), new FakeLog());
            using var tray = new TrayIcon(settings, visible: false);
            // Inspect the actual NotifyIcon without making it visible.
            var field = typeof(TrayIcon).GetField("_icon", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            var notify = (Forms.NotifyIcon)field.GetValue(tray)!;
            foreach (bool enabled in new[] { true, false, true })
            {
                tray.Update(new TrayState(enabled, "Ctrl+Alt+B", false, null));
                using Icon expected = AppIcons.Load(enabled, Forms.SystemInformation.SmallIconSize);
                using Bitmap expectedBitmap = expected.ToBitmap();
                using Bitmap actual = notify.Icon!.ToBitmap();
                Assert.Equal(expected.Size, notify.Icon.Size);
                for (int y = 0; y < actual.Height; y++)
                    for (int x = 0; x < actual.Width; x++)
                        Assert.Equal(expectedBitmap.GetPixel(x, y), actual.GetPixel(x, y));
                Assert.False(notify.Visible);
            }
        });
    }
}

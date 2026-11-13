using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.TestSupport;

/// <summary>Colour assertions with a per-channel tolerance.</summary>
internal static class ColorAssert
{
    /// <summary>Fails when a channel of <paramref name="actual"/> differs more than <paramref name="tolerance"/> from <paramref name="expected"/>.</summary>
    public static void Near(Rgb expected, Rgb actual, int tolerance)
    {
        int worst = MaxChannelDifference(expected, actual);
        Assert.True(worst <= tolerance,
            $"Expected {expected} within ±{tolerance} per channel, but got {actual} (off by {worst}).");
    }

    /// <summary>The largest absolute channel difference.</summary>
    public static int MaxChannelDifference(Rgb a, Rgb b) =>
        Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));
}

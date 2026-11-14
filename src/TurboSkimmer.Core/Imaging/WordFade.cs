namespace TurboSkimmer.Imaging;

/// <summary>Moves text toward its background in sRGB channel values.</summary>
public static class WordFade
{
    /// <summary>Blends each channel. Strength must be between zero and one.</summary>
    public static Rgb Blend(Rgb foreground, Rgb background, double strength) => new(
        Channel(foreground.R, background.R, strength),
        Channel(foreground.G, background.G, strength),
        Channel(foreground.B, background.B, strength));

    private static byte Channel(byte foreground, byte background, double strength) =>
        (byte)Math.Round(foreground + ((background - foreground) * strength));
}

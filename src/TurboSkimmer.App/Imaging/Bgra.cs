using System.Runtime.InteropServices;

namespace TurboSkimmer.Imaging;

/// <summary>Helpers for raw BGRA pixel bytes (8 bits per channel, little-endian).</summary>
internal static class Bgra
{
    /// <summary>Sets the alpha byte of every pixel to 255 and keeps the colour.</summary>
    /// <remarks>A screen DIB leaves alpha undefined, and WPF's <c>RenderTargetBitmap</c> gives anti-aliased
    /// text pixels alpha 254 on an opaque background. OCR and colour sampling expect opaque pixels.</remarks>
    /// <param name="pixels">Whole BGRA pixels: the length must be a multiple of 4.</param>
    public static void SetOpaque(Span<byte> pixels)
    {
        if (pixels.Length % 4 != 0)
        {
            throw new ArgumentException("BGRA data must have 4 bytes per pixel.", nameof(pixels));
        }

        // Little-endian BGRA: alpha is the high byte of each 32-bit pixel.
        Span<uint> words = MemoryMarshal.Cast<byte, uint>(pixels);
        for (int i = 0; i < words.Length; i++)
        {
            words[i] |= 0xFF000000u;
        }
    }
}

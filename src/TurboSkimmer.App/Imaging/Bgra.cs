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

    /// <summary>Draws premultiplied BGRA pixels over an image, in place: result = overlay + image × (255 − overlay
    /// alpha) / 255 per channel. This is the blend of a layered window with per-pixel alpha (AC_SRC_ALPHA), so
    /// the self-test sees what the screen shows. An opaque image stays opaque.</summary>
    /// <param name="image">The image below. It gets the result.</param>
    /// <param name="overlay">Premultiplied BGRA pixels with the size of <paramref name="image"/>, top row first.</param>
    /// <param name="overlayStride">The bytes from one overlay row to the next.</param>
    /// <exception cref="ArgumentException">The overlay is too short for the image size and the stride.</exception>
    public static void BlendPremultipliedOver(PixelBuffer image, ReadOnlySpan<byte> overlay, int overlayStride)
    {
        ArgumentNullException.ThrowIfNull(image);
        int rowBytes = image.Width * PixelBuffer.BytesPerPixel;
        ArgumentOutOfRangeException.ThrowIfLessThan(overlayStride, rowBytes);
        if (overlay.Length < ((long)(image.Height - 1) * overlayStride) + rowBytes)
        {
            throw new ArgumentException("The overlay has fewer pixels than the image.", nameof(overlay));
        }

        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> top = overlay.Slice(y * overlayStride, rowBytes);
            Span<byte> below = image.Data.AsSpan(y * image.Stride, rowBytes);
            for (int i = 0; i < rowBytes; i += PixelBuffer.BytesPerPixel)
            {
                int keep = 255 - top[i + 3];
                for (int channel = 0; channel < PixelBuffer.BytesPerPixel; channel++)
                {
                    // (x × keep + 127) / 255 rounds to the nearest value. A valid premultiplied colour is never
                    // above its alpha, so the sum is at most 255; the clamp only guards invalid input.
                    int value = top[i + channel] + (((below[i + channel] * keep) + 127) / 255);
                    below[i + channel] = (byte)Math.Min(value, 255);
                }
            }
        }
    }
}

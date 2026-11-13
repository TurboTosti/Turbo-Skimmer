using System.Runtime.InteropServices;

namespace TurboSkimmer.Imaging;

/// <summary>
/// A cheap fingerprint of a captured frame (R20). Live mode compares the fingerprints of two captures and runs OCR
/// again only when they differ.
/// </summary>
/// <remarks>
/// <para>The hash covers the pixel at every <see cref="Step"/>th column of every <see cref="Step"/>th row: 1/16 of
/// the pixels. A 2560x1440 frame gives 230 400 samples, which take well under a millisecond.</para>
/// <para>Any block of <see cref="Step"/> x <see cref="Step"/> pixels holds exactly one sample, whatever its
/// position. So a change that fills such a block (a word, a scroll, an 8x8 block) always changes the
/// signature. A thinner change can fall between the samples and be missed, for example a blinking 1 px text
/// caret. Live mode accepts this: such a change does not move the words.</para>
/// <para>The signature includes the size, so frames of another size are never the same.</para>
/// </remarks>
/// <param name="Width">The frame width in pixels.</param>
/// <param name="Height">The frame height in pixels.</param>
/// <param name="Hash">The 64-bit hash of the samples.</param>
public readonly record struct FrameSignature(int Width, int Height, ulong Hash)
{
    /// <summary>The distance between two samples, in pixels, in both directions.</summary>
    public const int Step = 4;

    /// <summary>The start value of the hash (the FNV-1a offset basis). <see cref="TileSignature"/> uses it too.</summary>
    internal const ulong Seed = 0xCBF29CE484222325;

    private const ulong Multiplier = 0x9E3779B97F4A7C15;

    /// <summary>Computes the signature of <paramref name="pixels"/>.</summary>
    public static FrameSignature Of(PixelBuffer pixels)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        ulong hash = Seed;
        for (int y = 0; y < pixels.Height; y += Step)
        {
            // One BGRA pixel is one uint. The row span has no stride padding.
            ReadOnlySpan<uint> row = MemoryMarshal.Cast<byte, uint>(pixels.GetRow(y));
            for (int x = 0; x < row.Length; x += Step)
            {
                hash = Mix(hash, row[x]);
            }
        }

        return new FrameSignature(pixels.Width, pixels.Height, hash);
    }

    /// <summary>True when both frames have the same size and the same samples.</summary>
    public static bool Same(FrameSignature a, FrameSignature b) => a == b;

    /// <summary>One step of the hash. For a given sample, each step is a bijection of the hash. So two frames that
    /// differ in exactly one sample always get different hashes. The shift moves the high bits into the low bits.</summary>
    internal static ulong Mix(ulong hash, uint sample)
    {
        hash = (hash ^ sample) * Multiplier;
        return hash ^ (hash >> 29);
    }
}

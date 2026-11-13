using System.Collections.Concurrent;
using System.Windows.Media;
using TurboSkimmer.Bolding;
using TurboSkimmer.Layout;

namespace TurboSkimmer.Overlay;

/// <summary>
/// Measures the ink of a word with WPF, in the same way as <see cref="OverlayRenderer"/> draws it (D5): the
/// glyph outlines of the word (<see cref="OverlayText.Format"/>, Bold run in bold weight, Lead and Rest in normal
/// weight, <see cref="TextFormattingMode.Ideal"/>) at <see cref="WordGlyphs.ReferenceSizePx"/> (100 px), divided
/// by that size. <see cref="WordGlyphs"/> does the measurement and keeps the glyphs for the renderer.
/// </summary>
/// <remarks>
/// <para>Thread rules:</para>
/// <list type="bullet">
/// <item><description>Call <see cref="Measure"/> on an STA thread. WPF text runs only there. On another thread,
/// <see cref="Measure"/> throws <see cref="InvalidOperationException"/>.</description></item>
/// <item><description>The metrics cache is thread-safe. One measurer can serve several STA threads, for example the
/// dispatcher thread of the app and the thread of the self-test.</description></item>
/// <item><description>The glyph cache of <see cref="WordGlyphs"/> is per thread. Measure and render on the same
/// thread (in the app: the dispatcher thread), so the render does not format the words again.</description></item>
/// <item><description>The results are plain numbers. The layout can use them on any thread.</description></item>
/// </list>
/// <para>The cache keeps the metrics per font family and split (Lead, Bold, Rest). A page has a few hundred
/// distinct words, so most words of the next capture are already in the cache. When the cache holds
/// <see cref="MaxCacheEntries"/> entries, it starts again empty, so live mode cannot fill the memory.</para>
/// </remarks>
internal sealed class WpfTextMeasurer : ITextMeasurer
{
    /// <summary>The largest number of cached metrics.</summary>
    public const int MaxCacheEntries = 50_000;

    private readonly ConcurrentDictionary<(string FontFamily, WordSplit Split), InkMetrics> _cache = new();

    /// <summary>The number of cached metrics.</summary>
    public int CacheCount => _cache.Count;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The current thread is not an STA thread.</exception>
    public InkMetrics Measure(WordSplit split, string fontFamily)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontFamily);
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
        {
            throw new InvalidOperationException("WpfTextMeasurer.Measure needs an STA thread: WPF text runs only there.");
        }

        var key = (fontFamily, split);
        if (_cache.TryGetValue(key, out InkMetrics metrics))
        {
            return metrics;
        }

        // The glyphs stay in the cache of this thread, so a render on this thread does not format the word again.
        metrics = WordGlyphs.Get(split, fontFamily).Metrics;
        if (_cache.Count >= MaxCacheEntries)
        {
            _cache.Clear();
        }

        _cache.TryAdd(key, metrics);
        return metrics;
    }
}

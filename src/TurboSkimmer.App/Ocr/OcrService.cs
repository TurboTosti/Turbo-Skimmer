// Windows OCR facts, measured for T4 on 2026-11-13 (Windows 11 26200, SDK 10.0.203, en-GB and en-US OCR).
// Pages: SyntheticPage, Segoe UI, TextFormattingMode Ideal, 96 DPI.
//
// - OcrEngine.MaxImageDimension = 10000. A 4K or 5K monitor fits in one image, so tiling is only for
//   very large captures. Tests force tiles with a small maxTileDimension.
// - Thread safety: one OcrEngine does NOT accept a second RecognizeAsync call while one runs. It fails with
//   COMException "Another RecognizeAsync operation is already running!". So this service runs one call at a
//   time per engine.
// - Parallel tiles are not faster. 2560x1440 dense page (16 px, 3617 words): one image about 410-470 ms;
//   2 tiles 450 ms one after another and 450-480 ms in parallel; 8 tiles 660 ms, either way;
//   18 tiles 870-910 ms, also with one engine per tile. Windows OCR already uses several cores for one image.
//   So the service sends the tiles one after another, and one image is fastest. Through this service the dense
//   page takes 452-463 ms after warm-up (3616 of 3617 words found).
// - Bgra8 vs Gray8: the same speed (Gray8 410-430 ms, Bgra8 405-470 ms for the dense page) and the same words
//   and boxes. The Gray8 conversion costs about 5 ms, the Bgra8 copy about 3 ms. The service uses Bgra8.
// - Word boxes are tight around the ink: every edge is within 1 px of the SyntheticPage ink box
//   (found minus ink: left 0..+1, top 0..+1, right -1..+1, bottom -1..0), at 16 px and 24 px, light and dark.
//   No padding. The ink box is the glyph outlines; WPF anti-aliasing adds up to 1 px left and right.
// - Accuracy: 99.9% of words exact at 16 px (1263 of 1264) and 100% at 24 px, light and dark text.
// - Tiles: a 3000x1400 page in 2 tiles (max 2000, overlap 512) found each of the 325 words in the overlap
//   exactly once, also the 34 words across the Core edge.
// - Warm-up: making an engine takes about 11 ms; the first OCR call is not slower than later calls on this PC.
//   WarmUpAsync still makes the engine and reads a small blank image at startup, so a cold model load does
//   not delay the first hotkey press.
using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using TurboSkimmer.Geometry;
using TurboSkimmer.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using WinOcr = Windows.Media.Ocr;

namespace TurboSkimmer.Ocr;

/// <summary>An OCR language that Windows can read.</summary>
/// <param name="Tag">The BCP-47 tag, for example "en-US". The settings store this value.</param>
/// <param name="DisplayName">The name for the user, for example "English (United States)".</param>
internal sealed record OcrLanguageOption(string Tag, string DisplayName);

/// <summary>
/// Reads the words in a <see cref="PixelBuffer"/> with Windows OCR (R3, D6). Everything runs on this PC, and
/// the pixels stay in memory (R17).
/// </summary>
/// <remarks>
/// <para>The service keeps one engine per language and runs one OCR call at a time on it (see the facts at the
/// top of this file). It is safe to call from any thread.</para>
/// <para>Images larger than <see cref="MaxImageDimension"/> are split with <see cref="OcrTiling"/> and the tiles
/// are read one after another.</para>
/// </remarks>
internal sealed class OcrService : IOcrLanguages
{
    /// <summary>The language value that means "the user's Windows languages".</summary>
    public const string AutoLanguage = "auto";

    /// <summary>The tile overlap: wider than the widest expected word, so no word is cut in both tiles.
    /// With the 10000 px limit, tiles are only needed for very large captures.</summary>
    public const int DefaultTileOverlap = 512;

    private readonly ConcurrentDictionary<string, EngineSlot> _engines = new(StringComparer.OrdinalIgnoreCase);
    private readonly int _maxTileDimension;
    private readonly int _tileOverlap;

    /// <summary>Makes the service with the engine's size limit.</summary>
    public OcrService()
        : this(MaxImageDimension, DefaultTileOverlap)
    {
    }

    /// <summary>Makes the service with a custom tile size. Tests use it to force tiles.</summary>
    /// <param name="maxTileDimension">The largest tile width and height, at most <see cref="MaxImageDimension"/>.</param>
    /// <param name="tileOverlap">The minimum overlap of neighbouring tiles, smaller than
    /// <paramref name="maxTileDimension"/>.</param>
    internal OcrService(int maxTileDimension, int tileOverlap)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxTileDimension, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxTileDimension, MaxImageDimension);
        ArgumentOutOfRangeException.ThrowIfNegative(tileOverlap);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(tileOverlap, maxTileDimension);
        _maxTileDimension = maxTileDimension;
        _tileOverlap = tileOverlap;
    }

    /// <summary>The largest image width and height that Windows OCR reads in one call (10000 on Windows 11).</summary>
    public static int MaxImageDimension => (int)WinOcr.OcrEngine.MaxImageDimension;

    /// <summary>The OCR languages installed in Windows.</summary>
    public IReadOnlyList<OcrLanguageOption> GetLanguages() =>
        [.. WinOcr.OcrEngine.AvailableRecognizerLanguages.Select(language => new OcrLanguageOption(language.LanguageTag, language.DisplayName))];

    /// <summary>The language that the engine for <see cref="AutoLanguage"/> reads: the first of the user's Windows
    /// languages with OCR, else the first installed OCR language. Null when Windows has no OCR language.</summary>
    /// <remarks>The settings window shows this language for "auto" (R31). This service keeps the engine, so
    /// <see cref="RecognizeAsync"/> with "auto" on this service reads the same language, also when the user changes
    /// the Windows languages later. Another <see cref="OcrService"/> can choose another language.</remarks>
    public OcrLanguageOption? GetAutoLanguage()
    {
        try
        {
            return GetEngine(AutoLanguage).Language;
        }
        catch (OcrUnavailableException)
        {
            return null;
        }
    }

    /// <summary>Reads the words in <paramref name="pixels"/>.</summary>
    /// <param name="pixels">An opaque BGRA image (alpha 255), for example a screen capture.</param>
    /// <param name="language">A tag from <see cref="GetLanguages"/>, or <see cref="AutoLanguage"/> (also for
    /// null or empty).</param>
    /// <param name="cancellationToken">Stops waiting. A running engine call still ends by itself.</param>
    /// <returns>The words in image pixels, line by line. Words without text or with an empty box are left out.
    /// <see cref="OcrPage.LanguageTag"/> is the tag of the language that the engine used: for "auto", the language
    /// that Windows chose (R31).</returns>
    /// <exception cref="OcrUnavailableException">No OCR language is installed, or the chosen one is missing.</exception>
    public async Task<OcrPage> RecognizeAsync(PixelBuffer pixels, string? language, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        EngineSlot engine = GetEngine(language);
        IReadOnlyList<OcrTile> tiles = OcrTiling.Plan(pixels.Width, pixels.Height, _maxTileDimension, _tileOverlap);
        var results = new List<(OcrTile Tile, OcrPage Page)>(tiles.Count);
        foreach (OcrTile tile in tiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            WinOcr.OcrResult result = await engine.RecognizeAsync(ToSoftwareBitmap(pixels, tile.Rect), cancellationToken)
                .ConfigureAwait(false);
            results.Add((tile, ToPage(result, tile.Rect.Width, tile.Rect.Height)));
        }

        return OcrTiling.Merge(pixels.Width, pixels.Height, results) with { LanguageTag = engine.Language.Tag };
    }

    /// <summary>Makes the engine for <paramref name="language"/> and reads a small blank image, so the first
    /// real call does not wait for the engine. Call it at startup and after a language change.</summary>
    /// <exception cref="OcrUnavailableException">No OCR language is installed, or the chosen one is missing.</exception>
    public async Task WarmUpAsync(string? language, CancellationToken cancellationToken = default)
    {
        EngineSlot engine = GetEngine(language);
        var blank = new PixelBuffer(64, 64);
        Array.Fill(blank.Data, (byte)255);
        await engine.RecognizeAsync(ToSoftwareBitmap(blank, blank.Bounds), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The cached engine for the language. A failure is not cached: the user can add the language
    /// while the app runs.</summary>
    private EngineSlot GetEngine(string? language)
    {
        string key = string.IsNullOrWhiteSpace(language) ? AutoLanguage : language.Trim();
        if (_engines.TryGetValue(key, out EngineSlot? engine))
        {
            return engine;
        }

        // Two threads can make an engine at the same time. GetOrAdd keeps one; the other is not used.
        return _engines.GetOrAdd(key, new EngineSlot(CreateEngine(key)));
    }

    private static WinOcr.OcrEngine CreateEngine(string key)
    {
        if (string.Equals(key, AutoLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return CreateAutoEngine();
        }

        if (!Language.IsWellFormed(key))
        {
            throw OcrUnavailableException.MissingLanguage(key, key);
        }

        var language = new Language(key);
        WinOcr.OcrEngine? engine = WinOcr.OcrEngine.IsLanguageSupported(language)
            ? WinOcr.OcrEngine.TryCreateFromLanguage(language)
            : null;
        return engine ?? throw OcrUnavailableException.MissingLanguage(key, language.DisplayName);
    }

    /// <summary>The engine for the user's Windows languages. If none of them has OCR, the first installed OCR
    /// language.</summary>
    private static WinOcr.OcrEngine CreateAutoEngine()
    {
        WinOcr.OcrEngine? engine = WinOcr.OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is not null)
        {
            return engine;
        }

        Language? installed = WinOcr.OcrEngine.AvailableRecognizerLanguages.FirstOrDefault();
        engine = installed is null ? null : WinOcr.OcrEngine.TryCreateFromLanguage(installed);
        return engine ?? throw OcrUnavailableException.NoLanguage(SuggestedLanguageTag());
    }

    /// <summary>The Windows display language, for the "how to add a language" message.</summary>
    private static string SuggestedLanguageTag()
    {
        string name = CultureInfo.CurrentUICulture.Name;
        return string.IsNullOrEmpty(name) ? "en-US" : name;
    }

    /// <summary>Copies one tile of the buffer into a new Bgra8 bitmap in memory.</summary>
    private static SoftwareBitmap ToSoftwareBitmap(PixelBuffer pixels, PixelRect rect)
    {
        bool packedWholeImage = rect == pixels.Bounds && pixels.Stride == pixels.Width * PixelBuffer.BytesPerPixel;
        PixelBuffer tile = packedWholeImage ? pixels : pixels.Crop(rect);
        int length = tile.Width * tile.Height * PixelBuffer.BytesPerPixel;
        return SoftwareBitmap.CreateCopyFromBuffer(tile.Data.AsBuffer(0, length), BitmapPixelFormat.Bgra8,
            tile.Width, tile.Height, BitmapAlphaMode.Premultiplied);
    }

    /// <summary>Converts an engine result to a page in tile pixels.</summary>
    private static OcrPage ToPage(WinOcr.OcrResult result, int width, int height)
    {
        var lines = new List<OcrLineBox>(result.Lines.Count);
        foreach (WinOcr.OcrLine line in result.Lines)
        {
            var words = new List<OcrWordBox>(line.Words.Count);
            foreach (WinOcr.OcrWord word in line.Words)
            {
                Windows.Foundation.Rect box = word.BoundingRect;
                PixelRect bounds = PixelRect.FromDouble(box.X, box.Y, box.Width, box.Height);
                if (!string.IsNullOrWhiteSpace(word.Text) && !bounds.IsEmpty)
                {
                    words.Add(new OcrWordBox(word.Text, bounds));
                }
            }

            if (words.Count > 0)
            {
                lines.Add(new OcrLineBox(words));
            }
        }

        return new OcrPage(width, height, lines);
    }

    /// <summary>One engine and the gate that lets one call at a time through.</summary>
    private sealed class EngineSlot(WinOcr.OcrEngine engine)
    {
        private readonly SemaphoreSlim _gate = new(1, 1);

        /// <summary>The language that the engine reads. For "auto", the language that Windows chose.</summary>
        public OcrLanguageOption Language { get; } =
            new(engine.RecognizerLanguage.LanguageTag, engine.RecognizerLanguage.DisplayName);

        /// <summary>Reads <paramref name="bitmap"/> and disposes it. The gate and the bitmap are released when
        /// the engine call ends, also when the caller stops waiting earlier.</summary>
        public async Task<WinOcr.OcrResult> RecognizeAsync(SoftwareBitmap bitmap, CancellationToken cancellationToken)
        {
            try
            {
                await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }

            Task<WinOcr.OcrResult> operation;
            try
            {
                operation = engine.RecognizeAsync(bitmap).AsTask();
            }
            catch
            {
                bitmap.Dispose();
                _gate.Release();
                throw;
            }

            _ = operation.ContinueWith(
                finished =>
                {
                    // Observe a failure that nobody awaits any more (the caller can have stopped waiting).
                    _ = finished.Exception;
                    bitmap.Dispose();
                    _gate.Release();
                },
                CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return await operation.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}

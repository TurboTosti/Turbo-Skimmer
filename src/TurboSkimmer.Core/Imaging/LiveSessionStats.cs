using System.Globalization;
using TurboSkimmer.Geometry;

namespace TurboSkimmer.Imaging;

/// <summary>
/// The counts of one live-mode session (R20). When the session stops, live mode writes <see cref="Summary"/> as one
/// line to errors.log, so the user can send it when the overlay does not show. It holds counts and times only,
/// never screen text (R17).
/// </summary>
/// <remarks>Not thread-safe: live mode uses it on the UI thread.</remarks>
public sealed class LiveSessionStats
{
    /// <summary>A shown frame is stable when the overlay stays on the screen this long without a full conceal (T20).</summary>
    public static readonly TimeSpan StableFor = TimeSpan.FromSeconds(1);

    private double _ocrMs;

    /// <summary>The time of the show after which the overlay stayed on the screen, or null while it is hidden.</summary>
    private double? _showingSinceMs;

    /// <summary>The time of the first stable frame, when a full conceal or hide came after it.</summary>
    private double? _firstStableMs;

    /// <summary>The cycles that started.</summary>
    public int Cycles { get; private set; }

    /// <summary>The cycles whose first capture gave <see cref="LiveChange.Changed"/>.</summary>
    public int Changed { get; private set; }

    /// <summary>The cycles whose first capture gave <see cref="LiveChange.Unchanged"/>.</summary>
    public int Unchanged { get; private set; }

    /// <summary>The cycles whose first capture gave <see cref="LiveChange.Settled"/>.</summary>
    public int Settled { get; private set; }

    /// <summary>The cycles whose first capture gave <see cref="LiveChange.Moving"/>.</summary>
    public int Moving { get; private set; }

    /// <summary>The frames (cycle captures and check captures) that were a big change.</summary>
    public int BigChanges { get; private set; }

    /// <summary>The frames (cycle captures and check captures) that were a small change: live mode hid only the
    /// words on the changed tiles (T20).</summary>
    public int SmallChanges { get; private set; }

    /// <summary>The OCR calls that ended.</summary>
    public int OcrRuns { get; private set; }

    /// <summary>The OCR results that live mode dropped, because the screen changed while OCR ran.</summary>
    public int Dropped { get; private set; }

    /// <summary>The OCR results without a word to redraw (no text, or text only on moving tiles).</summary>
    public int Empty { get; private set; }

    /// <summary>The overlay frames that live mode showed.</summary>
    public int FramesShown { get; private set; }

    /// <summary>The number of words in the last frame that live mode showed.</summary>
    public int LastWords { get; private set; }

    /// <summary>The captures that Windows refused.</summary>
    public int FailedCaptures { get; private set; }

    /// <summary>The time from the start of the session to its first frame in milliseconds, or null before it (T17).</summary>
    public double? FirstFrameMs { get; private set; }

    /// <summary>The time from the start of the session to its first capture in milliseconds: the wait for the last
    /// OCR call of the session before, and a start delay (T17).</summary>
    public double StartWaitMs { get; private set; }

    /// <summary>Counts a cycle that started.</summary>
    public void CountCycle() => Cycles++;

    /// <summary>Counts the result of the first capture of a cycle.</summary>
    public void Count(LiveChange change)
    {
        switch (change)
        {
            case LiveChange.Changed:
                Changed++;
                break;
            case LiveChange.Unchanged:
                Unchanged++;
                break;
            case LiveChange.Settled:
                Settled++;
                break;
            case LiveChange.Moving:
                Moving++;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(change), change, "Not a live change.");
        }
    }

    /// <summary>Counts a frame that was a big change.</summary>
    public void CountBigChange() => BigChanges++;

    /// <summary>Counts a frame that was a small change.</summary>
    public void CountSmallChange() => SmallChanges++;

    /// <summary>Counts an OCR call that ended after <paramref name="milliseconds"/>.</summary>
    public void CountOcr(double milliseconds)
    {
        OcrRuns++;
        _ocrMs += Math.Max(0, milliseconds);
    }

    /// <summary>Counts a result that was dropped.</summary>
    public void CountDropped() => Dropped++;

    /// <summary>Counts a result without a word to redraw.</summary>
    public void CountEmpty() => Empty++;

    /// <summary>Counts a frame that showed with <paramref name="words"/> words.</summary>
    /// <param name="words">The number of redrawn words.</param>
    /// <param name="sinceStartMs">The time from the start of the session. The first frame keeps it.</param>
    public void CountShown(int words, double sinceStartMs)
    {
        FramesShown++;
        LastWords = words;
        FirstFrameMs ??= Math.Max(0, sinceStartMs);
        _showingSinceMs ??= Math.Max(0, sinceStartMs);
    }

    /// <summary>Counts a full conceal of the overlay (a big change, a dropped result, an empty result, a failed
    /// capture). A new show replaces the overlay without a conceal, and the short conceal during a capture without
    /// capture exclusion is not a full conceal: do not count them.</summary>
    /// <param name="sinceStartMs">The time from the start of the session.</param>
    public void CountHidden(double sinceStartMs)
    {
        _firstStableMs = FirstStableFrameMs(sinceStartMs);
        _showingSinceMs = null;
    }

    /// <summary>The time from the start of the session to its first stable frame in milliseconds, or null when no
    /// frame was stable until <paramref name="sinceStartMs"/>. A frame is stable when the overlay stays on the screen
    /// for at least <see cref="StableFor"/> after its show without a full conceal (<see cref="CountHidden"/>). Later
    /// shows can replace it in that time (T20).</summary>
    /// <param name="sinceStartMs">The time from the start of the session to now.</param>
    public double? FirstStableFrameMs(double sinceStartMs)
    {
        if (_firstStableMs is not null)
        {
            return _firstStableMs;
        }

        return _showingSinceMs is { } since && sinceStartMs - since >= StableFor.TotalMilliseconds ? since : null;
    }

    /// <summary>Counts a refused capture.</summary>
    public void CountFailedCapture() => FailedCaptures++;

    /// <summary>Keeps the time from the start of the session to its first capture.</summary>
    public void CountStartWait(double milliseconds) => StartWaitMs = Math.Max(0, milliseconds);

    /// <summary>The summary line, for example: "Live mode summary: 42 s, 84 cycles, 3 frames shown (last 412 words),
    /// first frame after 612 ms (the start waited 0 ms), first stable frame after 612 ms, 2 results dropped, 0 empty
    /// results, OCR 6 times (average 540 ms); cycles: 4 changed, 77 unchanged, 1 settled, 2 moving; 3 big changes,
    /// 2 small changes; 0 failed captures; 12% of 920 tiles moving at the end (region 2560x1440); the user stopped
    /// it."</summary>
    /// <param name="duration">The time from the start to the stop of the session. A frame that is still on the
    /// screen at the stop is stable when it showed at least <see cref="StableFor"/> before it.</param>
    /// <param name="region">The captured region in the last cycle, in physical pixels.</param>
    /// <param name="tiles">The number of tiles of the last frame.</param>
    /// <param name="movingTiles">The number of animated tiles at the end.</param>
    /// <param name="end">Why the session stopped, in plain English, without screen text.</param>
    public string Summary(TimeSpan duration, PixelRect region, int tiles, int movingTiles, string end)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(end);
        int movingPercent = tiles > 0 ? (int)Round(movingTiles * 100.0 / tiles) : 0;
        string ocr = OcrRuns > 0
            ? string.Create(CultureInfo.InvariantCulture, $"OCR {OcrRuns} times (average {Round(_ocrMs / OcrRuns):F0} ms)")
            : "OCR 0 times";
        string first = FirstFrameMs is { } firstMs
            ? string.Create(CultureInfo.InvariantCulture, $"first frame after {Round(firstMs):F0} ms")
            : "no frame shown";
        string stable = FirstStableFrameMs(duration.TotalMilliseconds) is { } stableMs
            ? string.Create(CultureInfo.InvariantCulture, $"first stable frame after {Round(stableMs):F0} ms")
            : "no stable frame";
        return string.Create(CultureInfo.InvariantCulture,
            $"Live mode summary: {Round(Math.Max(0, duration.TotalSeconds)):F0} s, {Cycles} cycles, {FramesShown} frames shown (last {LastWords} words), " +
            $"{first} (the start waited {Round(StartWaitMs):F0} ms), {stable}, {Dropped} results dropped, {Empty} empty results, {ocr}; " +
            $"cycles: {Changed} changed, {Unchanged} unchanged, {Settled} settled, {Moving} moving; {BigChanges} big changes, {SmallChanges} small changes; " +
            $"{FailedCaptures} failed captures; {movingPercent}% of {tiles} tiles moving at the end (region {region.Width}x{region.Height}); {end}.");
    }

    /// <summary>Rounds half away from zero, so 0.5 s gives 1 s (the default rounds half to even).</summary>
    private static double Round(double value) => Math.Round(value, MidpointRounding.AwayFromZero);
}

using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Imaging;

/// <summary>What <see cref="LiveChangeTracker.Observe"/> found in a new frame.</summary>
public enum LiveChange
{
    /// <summary>The overlay still matches the screen: nothing changed, or only blinking or animated tiles.</summary>
    Unchanged,

    /// <summary>The text changed: the overlay no longer matches the screen. After a big change, hide it and read the
    /// frame again. After a small change (<see cref="LiveChangeTracker.LastWasSmallChange"/>), only the words on the
    /// changed tiles are old (<see cref="LiveChangeTracker.WithoutOldWords"/>): show the overlay without them, and read
    /// the frame again.</summary>
    Changed,

    /// <summary>An animated tile is still again. The overlay still matches the screen, but it left out the words of
    /// that tile (<see cref="LiveChangeTracker.WithoutMovingWords"/>). Read the frame again, and keep the overlay
    /// until the new one is ready.</summary>
    Settled,

    /// <summary>A tile started to move: it changed again and again, so it is animated now (a video, a log, a
    /// countdown). From now on its changes do not count, and its words are left out
    /// (<see cref="LiveChangeTracker.WithoutMovingWords"/>). An overlay that shows now can have old words on that
    /// tile: show it without them (<see cref="LiveChangeTracker.WithoutOldWords"/>) and read the frame again. An OCR
    /// result of the frame before is still good without the words of the moving tiles.</summary>
    Moving,
}

/// <summary>
/// Decides for live mode (R20) whether a new frame needs OCR. It compares the <see cref="TileSignature"/> of each
/// frame with the frame before it, and keeps a short history per tile, so moving areas do not count.
/// </summary>
/// <remarks>
/// <para>The rules for each tile:</para>
/// <list type="number">
/// <item><description>Blinking: a tile that goes back to one of its last <see cref="HistoryLength"/> hashes shows a
/// known state (a text caret, a blinking cursor). The first time a tile goes back, it counts as a change: a menu or
/// a tooltip that closes must not leave its words in the overlay. From then on, its known states are not changes,
/// until the tile is still for <see cref="HistoryLength"/> frames.</description></item>
/// <item><description>Animation: a tile that changes again and again is animated. This is true after
/// <see cref="AnimatedAfter"/> changes in a row (a video, a fast log, typing, a long scroll), or after
/// <see cref="AnimatedAfter"/> changes within <see cref="RepeatWindow"/> that were not part of a big change (a
/// clock with seconds, a countdown). The change that makes a tile animated gives <see cref="LiveChange.Moving"/>.
/// After that, its changes do not count.</description></item>
/// <item><description>Still again: an animated tile that does not change for <see cref="StillFor"/> is not
/// animated any more, and the result is <see cref="LiveChange.Settled"/> one time. A tile that became animated
/// in big changes (a scroll) needs only <see cref="StillForAfterBigChange"/>, so the overlay comes back soon after
/// a scroll.</description></item>
/// <item><description>A change in any other tile gives <see cref="LiveChange.Changed"/>.</description></item>
/// <item><description>Big change: if more than <see cref="BigChangePercent"/> % of all tiles change and are not
/// animated (a scroll, a new page), the result is <see cref="LiveChange.Changed"/> at once, also for blinking
/// tiles. Animated tiles, and tiles that become animated in this frame, do not count here: a big area that keeps
/// changing (a log, a feed, a large animation) becomes animated, and the rest of the page stays readable. The
/// tracker keeps all tile histories in a big change.</description></item>
/// <item><description>Small change (T20): <see cref="LiveChange.Changed"/> without a big change
/// (<see cref="LastWasSmallChange"/>). Only the words on <see cref="ChangedTiles"/> are old;
/// <see cref="WithoutOldWords"/> leaves them out.</description></item>
/// </list>
/// <para>"In a row": an unchanged frame that comes less than <see cref="QuickLook"/> after the frame before it does
/// not end a row of changes. Live mode captures again right after OCR, and such a short look tells little.</para>
/// <para>The first frame, and a frame of another size, give <see cref="LiveChange.Changed"/>.</para>
/// <para>The tracker is pure and not thread-safe. A 1440p frame has 920 tiles; one frame takes microseconds.</para>
/// </remarks>
public sealed class LiveChangeTracker
{
    /// <summary>The number of recent hashes per tile that count as known states.</summary>
    public const int HistoryLength = 4;

    /// <summary>A tile that changes this many times in a row, or within <see cref="RepeatWindow"/>, is animated.</summary>
    public const int AnimatedAfter = 3;

    /// <summary>If more than this share of all tiles changes in one frame, and these tiles are not animated, the
    /// whole frame changed.</summary>
    public const int BigChangePercent = 25;

    /// <summary>A tile with <see cref="AnimatedAfter"/> changes within this time, outside big changes, is animated.
    /// It catches areas that change about once a second, with a look about every half second.</summary>
    public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(3);

    /// <summary>An unchanged frame that comes sooner than this after the frame before it does not end a row of
    /// changes. It is shorter than the shortest live interval (250 ms).</summary>
    public static readonly TimeSpan QuickLook = TimeSpan.FromMilliseconds(200);

    /// <summary>An animated tile that does not change for this time is not animated any more. It is longer than the
    /// longest gap of an area that changes every second, seen about every half second.</summary>
    public static readonly TimeSpan StillFor = TimeSpan.FromMilliseconds(1500);

    /// <summary>A tile that became animated in big changes (a scroll) is not animated any more when it does not
    /// change for this time.</summary>
    public static readonly TimeSpan StillForAfterBigChange = TimeSpan.FromMilliseconds(1000);

    private TileSignature? _last;
    private TimeSpan _lastTime;
    private TileState[] _tiles = [];

    /// <summary>Per tile: true when its change counted in the last <see cref="Observe"/>.</summary>
    private bool[] _changed = [];
    private readonly List<PixelRect> _movingTiles = [];
    private readonly List<PixelRect> _changedTiles = [];

    /// <summary>The tiles that are animated after the last <see cref="Observe"/>, in frame pixels.</summary>
    public IReadOnlyList<PixelRect> MovingTiles => _movingTiles;

    /// <summary>The tiles whose change counted in the last <see cref="Observe"/> (the tile result was
    /// <see cref="LiveChange.Changed"/>), in frame pixels. After the first frame, or a frame of another size: every
    /// tile. Blinking tiles in a known state and animated tiles are not in it.</summary>
    public IReadOnlyList<PixelRect> ChangedTiles => _changedTiles;

    /// <summary>The number of tiles of the last frame (0 before the first frame and after <see cref="Reset"/>).</summary>
    public int TileCount => _tiles.Length;

    /// <summary>True when the last <see cref="Observe"/> found a big change (see the remarks).</summary>
    public bool LastWasBigChange { get; private set; }

    /// <summary>True when the last <see cref="Observe"/> gave <see cref="LiveChange.Changed"/> for a small change: not a
    /// big change, not the first frame and not a frame of another size. Then only the words on
    /// <see cref="ChangedTiles"/> are old, and live mode keeps the rest of the overlay on the screen (T20).</summary>
    public bool LastWasSmallChange { get; private set; }

    /// <summary>Compares <paramref name="frame"/> with the frame of the last call, and remembers it.</summary>
    /// <param name="frame">The tile signature of the new frame.</param>
    /// <param name="time">The time of the capture, from any fixed start. Only differences count. A time before the
    /// time of the last call counts as the same time.</param>
    public LiveChange Observe(TileSignature frame, TimeSpan time)
    {
        ArgumentNullException.ThrowIfNull(frame);
        LastWasBigChange = false;
        LastWasSmallChange = false;
        if (_last is null || !_last.SameSize(frame))
        {
            Begin(frame, time);
            return LiveChange.Changed;
        }

        if (time < _lastTime)
        {
            time = _lastTime;
        }

        bool quickLook = time - _lastTime < QuickLook;
        ReadOnlySpan<ulong> hashes = frame.Hashes;
        bool big = IsBigChange(hashes);
        bool changed = false;
        bool moving = false;
        bool settled = false;
        _movingTiles.Clear();
        _changedTiles.Clear();
        for (int index = 0; index < _tiles.Length; index++)
        {
            LiveChange tile = _tiles[index].Update(hashes[index], time, big, quickLook);
            _changed[index] = tile == LiveChange.Changed;
            changed |= tile == LiveChange.Changed;
            moving |= tile == LiveChange.Moving;
            settled |= tile == LiveChange.Settled;
            if (_changed[index])
            {
                _changedTiles.Add(frame.TileBounds(index));
            }

            if (_tiles[index].Animated)
            {
                _movingTiles.Add(frame.TileBounds(index));
            }
        }

        _last = frame;
        _lastTime = time;
        LastWasBigChange = big;
        LastWasSmallChange = changed && !big;
        if (big || changed)
        {
            return LiveChange.Changed;
        }

        return moving ? LiveChange.Moving : settled ? LiveChange.Settled : LiveChange.Unchanged;
    }

    /// <summary>Forgets all frames. The next <see cref="Observe"/> gives <see cref="LiveChange.Changed"/>. Live mode
    /// calls it when the captured region moves.</summary>
    public void Reset()
    {
        _last = null;
        _tiles = [];
        _changed = [];
        _movingTiles.Clear();
        _changedTiles.Clear();
        LastWasBigChange = false;
        LastWasSmallChange = false;
    }

    /// <summary>Returns <paramref name="page"/> without the words that touch an animated tile (<see cref="MovingTiles"/>):
    /// their pixels change in each frame, so a redrawn word there would cover the moving content. Lines without
    /// words are left out. When no word touches an animated tile, it returns <paramref name="page"/> itself.</summary>
    /// <param name="page">The OCR result of the last observed frame, in frame pixels.</param>
    public OcrPage WithoutMovingWords(OcrPage page) => Without(page, changedToo: false);

    /// <summary>Returns <paramref name="page"/> without its old words: the words that touch a tile of
    /// <see cref="ChangedTiles"/> or an animated tile (<see cref="MovingTiles"/>). Lines without words are left out.
    /// When no word is old, it returns <paramref name="page"/> itself.</summary>
    /// <remarks>Live mode (T20): after a small change, the overlay of the frame before is still right on each tile
    /// that did not change. It shows again without the words on the changed tiles, so the user sees no flash.</remarks>
    /// <param name="page">Words of the frame before the last observed frame (an OCR result or the shown overlay), in
    /// frame pixels.</param>
    public OcrPage WithoutOldWords(OcrPage page) => Without(page, changedToo: true);

    /// <summary>Leaves out the words that touch an animated tile and, when <paramref name="changedToo"/> is true, the
    /// words that touch a tile of <see cref="ChangedTiles"/>.</summary>
    private OcrPage Without(OcrPage page, bool changedToo)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_last is null || (_movingTiles.Count == 0 && (!changedToo || _changedTiles.Count == 0)))
        {
            return page;
        }

        // Made at the first line that loses a word, so a page without old words comes back as it is.
        List<OcrLineBox>? lines = null;
        for (int index = 0; index < page.Lines.Count; index++)
        {
            OcrLineBox line = page.Lines[index];
            OcrWordBox[] words = line.Words.Where(word => !TouchesOldTile(word.Bounds, changedToo)).ToArray();
            if (words.Length == line.Words.Count)
            {
                lines?.Add(line);
                continue;
            }

            lines ??= new List<OcrLineBox>(page.Lines.Take(index));
            if (words.Length > 0)
            {
                lines.Add(new OcrLineBox(words));
            }
        }

        return lines is null ? page : page with { Lines = lines };
    }

    private bool TouchesOldTile(PixelRect box, bool changedToo)
    {
        TileSignature frame = _last!;
        PixelRect inside = box.Intersect(new PixelRect(0, 0, frame.Width, frame.Height));
        if (inside.IsEmpty)
        {
            return false;
        }

        for (int row = inside.Y / TileSignature.TileSize; row <= (inside.Bottom - 1) / TileSignature.TileSize; row++)
        {
            for (int column = inside.X / TileSignature.TileSize; column <= (inside.Right - 1) / TileSignature.TileSize; column++)
            {
                int index = (row * frame.Columns) + column;
                if (_tiles[index].Animated || (changedToo && _changed[index]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A new start: the first frame, or another size. Every tile is still and new.</summary>
    private void Begin(TileSignature frame, TimeSpan time)
    {
        ReadOnlySpan<ulong> hashes = frame.Hashes;
        _tiles = new TileState[hashes.Length];
        _changed = new bool[hashes.Length];
        _changedTiles.Clear();
        for (int index = 0; index < _tiles.Length; index++)
        {
            _tiles[index] = new TileState(hashes[index]);

            // Every tile is new: no word of an overlay of another frame is right.
            _changed[index] = true;
            _changedTiles.Add(frame.TileBounds(index));
        }

        _movingTiles.Clear();
        _last = frame;
        _lastTime = time;
    }

    /// <summary>True when more than <see cref="BigChangePercent"/> % of all tiles have another hash and are not
    /// animated, now or after this frame. A known state of a blinking tile counts here.</summary>
    private bool IsBigChange(ReadOnlySpan<ulong> hashes)
    {
        int changed = 0;
        for (int index = 0; index < hashes.Length; index++)
        {
            ref readonly TileState tile = ref _tiles[index];
            if (hashes[index] != tile.Hash && !tile.Animated && !tile.StartsMovingInARow(hashes[index]))
            {
                changed++;
            }
        }

        return changed * 100L > hashes.Length * (long)BigChangePercent;
    }

    /// <summary>The history of one tile. A mutable struct in an array: <see cref="Update"/> changes the element.</summary>
    private struct TileState
    {
        // The last HistoryLength hashes, newest first. A new tile has its first hash in all four.
        private ulong _h0;
        private ulong _h1;
        private ulong _h2;
        private ulong _h3;

        /// <summary>The number of changes in a row, at most <see cref="AnimatedAfter"/>.</summary>
        private int _streak;

        /// <summary>True when a change of the current row was part of a big change.</summary>
        private bool _rowHadBigChange;

        // The times of the last AnimatedAfter changes outside big changes, newest first, and their number.
        private TimeSpan _small0;
        private TimeSpan _small1;
        private TimeSpan _small2;
        private int _smallCount;

        /// <summary>The time of the last change.</summary>
        private TimeSpan _lastChange;

        /// <summary>True when the tile became animated in big changes: it settles after
        /// <see cref="StillForAfterBigChange"/>.</summary>
        private bool _settlesSoon;

        /// <summary>True after the tile went back to a known state one time: from then on it blinks.</summary>
        private bool _blinking;

        public TileState(ulong hash)
        {
            _h0 = _h1 = _h2 = _h3 = hash;
        }

        public bool Animated { get; private set; }

        /// <summary>The newest hash.</summary>
        public readonly ulong Hash => _h0;

        /// <summary>True when <paramref name="hash"/> would make this tile animated by the rule "changes in a row".</summary>
        public readonly bool StartsMovingInARow(ulong hash) => !Animated && IsChange(hash) && _streak + 1 >= AnimatedAfter;

        /// <summary>Adds the new hash and gives the result of this tile: <see cref="LiveChange.Changed"/> for a change
        /// that counts, <see cref="LiveChange.Moving"/> when the tile became animated, <see cref="LiveChange.Settled"/>
        /// when it stopped moving, else <see cref="LiveChange.Unchanged"/>.</summary>
        /// <param name="hash">The hash of the tile in the new frame.</param>
        /// <param name="time">The time of the new frame.</param>
        /// <param name="big">True when the new frame is a big change.</param>
        /// <param name="quickLook">True when the new frame came less than <see cref="QuickLook"/> after the last one.</param>
        public LiveChange Update(ulong hash, TimeSpan time, bool big, bool quickLook)
        {
            bool isChange = IsChange(hash);
            if (hash != _h0 && IsKnown(hash))
            {
                _blinking = true;
            }

            _h3 = _h2;
            _h2 = _h1;
            _h1 = _h0;
            _h0 = hash;
            if (_h1 == hash && _h2 == hash && _h3 == hash)
            {
                // One state over the whole history: the tile does not blink (any more).
                _blinking = false;
            }

            return isChange ? Change(time, big) : NoChange(time, quickLook);
        }

        private LiveChange Change(TimeSpan time, bool big)
        {
            _streak = Math.Min(_streak + 1, AnimatedAfter);
            _rowHadBigChange |= big;
            _lastChange = time;
            if (!big)
            {
                _small2 = _small1;
                _small1 = _small0;
                _small0 = time;
                _smallCount = Math.Min(_smallCount + 1, AnimatedAfter);
            }

            if (Animated)
            {
                return LiveChange.Unchanged;
            }

            bool inARow = _streak >= AnimatedAfter;
            bool repeated = _smallCount >= AnimatedAfter && _small0 - _small2 <= RepeatWindow;
            if (!inARow && !repeated)
            {
                return LiveChange.Changed;
            }

            Animated = true;
            _settlesSoon = inARow && _rowHadBigChange;
            return LiveChange.Moving;
        }

        private LiveChange NoChange(TimeSpan time, bool quickLook)
        {
            if (!quickLook)
            {
                _streak = 0;
                _rowHadBigChange = false;
            }

            if (!Animated || time - _lastChange < (_settlesSoon ? StillForAfterBigChange : StillFor))
            {
                return LiveChange.Unchanged;
            }

            // Still again. It must change AnimatedAfter times again before it is animated again.
            Animated = false;
            _settlesSoon = false;
            _streak = 0;
            _rowHadBigChange = false;
            _smallCount = 0;
            return LiveChange.Settled;
        }

        /// <summary>True when <paramref name="hash"/> is a change that counts: a new state, or the first return to a
        /// known state.</summary>
        private readonly bool IsChange(ulong hash) => hash != _h0 && (!IsKnown(hash) || !_blinking);

        private readonly bool IsKnown(ulong hash) => hash == _h1 || hash == _h2 || hash == _h3;
    }
}

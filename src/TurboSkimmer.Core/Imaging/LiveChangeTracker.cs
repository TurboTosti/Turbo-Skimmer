using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Imaging;

/// <summary>What <see cref="LiveChangeTracker.Observe"/> found in a new frame.</summary>
public enum LiveChange
{
    /// <summary>The overlay still matches the screen: nothing changed, or only blinking or animated tiles.</summary>
    Unchanged,

    /// <summary>The text changed: the overlay no longer matches the screen. Hide it and read the frame again.</summary>
    Changed,

    /// <summary>An animated tile is still again. The overlay still matches the screen, but it left out the words of
    /// that tile (<see cref="LiveChangeTracker.WithoutMovingWords"/>). Read the frame again, and keep the overlay
    /// until the new one is ready.</summary>
    Settled,
}

/// <summary>
/// Decides for live mode (R20) whether a new frame needs OCR. It compares the <see cref="TileSignature"/> of each
/// frame with the frame before it, and keeps a short history per tile, so small moving areas do not count.
/// </summary>
/// <remarks>
/// <para>The rules for each tile:</para>
/// <list type="number">
/// <item><description>Blinking: a tile that goes back to one of its last <see cref="HistoryLength"/> hashes shows a
/// known state (a text caret, a blinking cursor). The first time a tile goes back, it counts as a change: a menu or
/// a tooltip that closes must not leave its words in the overlay. From then on, its known states are not changes,
/// until the tile is still for <see cref="HistoryLength"/> frames.</description></item>
/// <item><description>Animation: a tile that changes in <see cref="AnimatedAfter"/> frames in a row is animated (a
/// video, an animated ad, a GIF, typing). Its changes do not count until it is still for <see cref="StillAfter"/>
/// frames. Then the result is <see cref="LiveChange.Settled"/> one time: the overlay left out its words while it
/// moved.</description></item>
/// <item><description>A change in any other tile gives <see cref="LiveChange.Changed"/>.</description></item>
/// <item><description>If more than <see cref="BigChangePercent"/> % of the tiles change in one frame (a scroll, a
/// new page), the result is <see cref="LiveChange.Changed"/> at once, also for blinking and animated tiles. The
/// tracker then forgets all histories: the content moved.</description></item>
/// </list>
/// <para>The first frame, and a frame of another size, give <see cref="LiveChange.Changed"/>.</para>
/// <para>The tracker is pure and not thread-safe. A 1440p frame has 920 tiles; one frame takes microseconds.</para>
/// </remarks>
public sealed class LiveChangeTracker
{
    /// <summary>The number of recent hashes per tile that count as known states.</summary>
    public const int HistoryLength = 4;

    /// <summary>A tile that changes in this many frames in a row is animated.</summary>
    public const int AnimatedAfter = 3;

    /// <summary>An animated tile that is still for this many frames is not animated any more.</summary>
    public const int StillAfter = 3;

    /// <summary>If more than this share of the tiles changes in one frame, the whole frame changed.</summary>
    public const int BigChangePercent = 25;

    private TileSignature? _last;
    private TileState[] _tiles = [];
    private readonly List<PixelRect> _movingTiles = [];

    /// <summary>The tiles that are animated after the last <see cref="Observe"/>, in frame pixels.</summary>
    public IReadOnlyList<PixelRect> MovingTiles => _movingTiles;

    /// <summary>Compares <paramref name="frame"/> with the frame of the last call, and remembers it.</summary>
    public LiveChange Observe(TileSignature frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (_last is null || !_last.SameSize(frame) || IsBigChange(_last, frame))
        {
            Begin(frame);
            return LiveChange.Changed;
        }

        ReadOnlySpan<ulong> hashes = frame.Hashes;
        bool changed = false;
        bool settled = false;
        _movingTiles.Clear();
        for (int index = 0; index < _tiles.Length; index++)
        {
            LiveChange tile = _tiles[index].Update(hashes[index]);
            changed |= tile == LiveChange.Changed;
            settled |= tile == LiveChange.Settled;
            if (_tiles[index].Animated)
            {
                _movingTiles.Add(frame.TileBounds(index));
            }
        }

        _last = frame;
        return changed ? LiveChange.Changed : settled ? LiveChange.Settled : LiveChange.Unchanged;
    }

    /// <summary>Forgets all frames. The next <see cref="Observe"/> gives <see cref="LiveChange.Changed"/>. Live mode
    /// calls it when the captured region moves.</summary>
    public void Reset()
    {
        _last = null;
        _tiles = [];
        _movingTiles.Clear();
    }

    /// <summary>Returns <paramref name="page"/> without the words that touch an animated tile (<see cref="MovingTiles"/>):
    /// their pixels change in each frame, so a redrawn word there would cover the moving content. Lines without
    /// words are left out. Without animated tiles, it returns <paramref name="page"/> itself.</summary>
    /// <param name="page">The OCR result of the last observed frame, in frame pixels.</param>
    public OcrPage WithoutMovingWords(OcrPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (_movingTiles.Count == 0 || _last is null)
        {
            return page;
        }

        var lines = new List<OcrLineBox>(page.Lines.Count);
        foreach (OcrLineBox line in page.Lines)
        {
            OcrWordBox[] words = line.Words.Where(word => !TouchesMovingTile(word.Bounds)).ToArray();
            if (words.Length == line.Words.Count)
            {
                lines.Add(line);
            }
            else if (words.Length > 0)
            {
                lines.Add(new OcrLineBox(words));
            }
        }

        return page with { Lines = lines };
    }

    private bool TouchesMovingTile(PixelRect box)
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
                if (_tiles[(row * frame.Columns) + column].Animated)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>A new start: the first frame, another size, or a big change. Every tile is still and new.</summary>
    private void Begin(TileSignature frame)
    {
        ReadOnlySpan<ulong> hashes = frame.Hashes;
        _tiles = new TileState[hashes.Length];
        for (int index = 0; index < _tiles.Length; index++)
        {
            _tiles[index] = new TileState(hashes[index]);
        }

        _movingTiles.Clear();
        _last = frame;
    }

    /// <summary>True when more than <see cref="BigChangePercent"/> % of the tiles have another hash. Every hash
    /// counts here, also of blinking and animated tiles.</summary>
    private static bool IsBigChange(TileSignature last, TileSignature frame)
    {
        ReadOnlySpan<ulong> before = last.Hashes;
        ReadOnlySpan<ulong> now = frame.Hashes;
        int changed = 0;
        for (int index = 0; index < now.Length; index++)
        {
            if (now[index] != before[index])
            {
                changed++;
            }
        }

        return changed * 100L > now.Length * (long)BigChangePercent;
    }

    /// <summary>The history of one tile. A mutable struct in an array: <see cref="Update"/> changes the element.</summary>
    private struct TileState
    {
        // The last HistoryLength hashes, newest first. A new tile has its first hash in all four.
        private ulong _h0;
        private ulong _h1;
        private ulong _h2;
        private ulong _h3;

        /// <summary>The number of frames in a row that changed the tile, at most <see cref="AnimatedAfter"/>.</summary>
        private int _streak;

        /// <summary>The number of frames in a row that did not change the tile, at most <see cref="StillAfter"/>.</summary>
        private int _still;

        /// <summary>True after the tile went back to a known state one time: from then on it blinks.</summary>
        private bool _blinking;

        public TileState(ulong hash)
        {
            _h0 = _h1 = _h2 = _h3 = hash;
        }

        public bool Animated { get; private set; }

        /// <summary>Adds the new hash and gives the result of this tile: <see cref="LiveChange.Changed"/> for a change
        /// that counts, <see cref="LiveChange.Settled"/> when the tile stopped moving, else
        /// <see cref="LiveChange.Unchanged"/>.</summary>
        public LiveChange Update(ulong hash)
        {
            bool known = hash != _h0 && (hash == _h1 || hash == _h2 || hash == _h3);
            bool isChange = hash != _h0 && (!known || !_blinking);
            if (known)
            {
                _blinking = true;
            }

            _streak = isChange ? Math.Min(_streak + 1, AnimatedAfter) : 0;
            _still = isChange ? 0 : Math.Min(_still + 1, StillAfter);
            _h3 = _h2;
            _h2 = _h1;
            _h1 = _h0;
            _h0 = hash;
            if (_h1 == hash && _h2 == hash && _h3 == hash)
            {
                // One state over the whole history: the tile does not blink (any more).
                _blinking = false;
            }

            bool wasAnimated = Animated;
            if (isChange && _streak >= AnimatedAfter)
            {
                Animated = true;
            }
            else if (Animated && _still >= StillAfter)
            {
                Animated = false;
            }

            if (isChange && !Animated)
            {
                return LiveChange.Changed;
            }

            return wasAnimated && !Animated ? LiveChange.Settled : LiveChange.Unchanged;
        }
    }
}

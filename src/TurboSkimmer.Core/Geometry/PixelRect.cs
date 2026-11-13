using System.Globalization;

namespace TurboSkimmer.Geometry;

/// <summary>
/// A rectangle in physical pixels (D3). <see cref="Right"/> and <see cref="Bottom"/> are exclusive: the rectangle
/// covers the columns X..Right-1 and the rows Y..Bottom-1. A width or height of zero or less makes it empty.
/// Coordinates can be negative, because monitors left of or above the primary monitor have negative positions.
/// </summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    /// <summary>OCR boxes are doubles with float noise. Rounding to this many decimals first keeps
    /// a value such as 12.000000000001 from growing the box by one pixel.</summary>
    private const int SnapDecimals = 6;

    /// <summary>The empty rectangle at (0, 0).</summary>
    public static PixelRect Empty => default;

    /// <summary>The first column to the right of the rectangle (exclusive).</summary>
    public int Right => X + Width;

    /// <summary>The first row below the rectangle (exclusive).</summary>
    public int Bottom => Y + Height;

    /// <summary>True when the rectangle covers no pixel.</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>The number of pixels. A long, so large rectangles do not overflow. Zero when empty.</summary>
    public long Area => IsEmpty ? 0 : (long)Width * Height;

    /// <summary>The centre pixel. For an even size it is the pixel right of (or below) the exact centre.</summary>
    public PixelPoint Center => new(X + (Width / 2), Y + (Height / 2));

    /// <summary>Makes a rectangle from its left, top, right (exclusive) and bottom (exclusive) edges.</summary>
    public static PixelRect FromLTRB(int left, int top, int right, int bottom) =>
        new(left, top, right - left, bottom - top);

    /// <summary>
    /// Makes the smallest pixel rectangle that contains a box in fractional pixels (an OCR box): it floors the
    /// left and top edges and ceils the right and bottom edges.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A value is NaN or infinite, a size is negative, or the
    /// result does not fit in int.</exception>
    public static PixelRect FromDouble(double x, double y, double width, double height)
    {
        RequireFinite(x, nameof(x));
        RequireFinite(y, nameof(y));
        RequireSize(width, nameof(width));
        RequireSize(height, nameof(height));

        double left = Math.Floor(Snap(x));
        double top = Math.Floor(Snap(y));
        double right = Math.Ceiling(Snap(x + width));
        double bottom = Math.Ceiling(Snap(y + height));
        return new PixelRect(ToInt(left, nameof(x)), ToInt(top, nameof(y)),
            ToInt(right - left, nameof(width)), ToInt(bottom - top, nameof(height)));
    }

    /// <summary>The part both rectangles cover, or <see cref="Empty"/> when they do not overlap.</summary>
    public PixelRect Intersect(PixelRect other)
    {
        int left = Math.Max(X, other.X);
        int top = Math.Max(Y, other.Y);
        int right = Math.Min(Right, other.Right);
        int bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? FromLTRB(left, top, right, bottom) : Empty;
    }

    /// <summary>The smallest rectangle that contains both. An empty rectangle does not count.</summary>
    public PixelRect Union(PixelRect other)
    {
        if (IsEmpty)
        {
            return other.IsEmpty ? Empty : other;
        }

        if (other.IsEmpty)
        {
            return this;
        }

        return FromLTRB(Math.Min(X, other.X), Math.Min(Y, other.Y),
            Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }

    /// <summary>Grows the rectangle by <paramref name="dx"/> on the left and right and by <paramref name="dy"/>
    /// at the top and bottom. Negative values shrink it, and it can become empty.</summary>
    public PixelRect Inflate(int dx, int dy) => new(X - dx, Y - dy, Width + (2 * dx), Height + (2 * dy));

    /// <summary>Returns this rectangle moved by <paramref name="dx"/> and <paramref name="dy"/>.</summary>
    public PixelRect Offset(int dx, int dy) => new(X + dx, Y + dy, Width, Height);

    /// <summary>True when the pixel (<paramref name="x"/>, <paramref name="y"/>) is inside.</summary>
    public bool Contains(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;

    /// <summary>True when the pixel <paramref name="point"/> is inside.</summary>
    public bool Contains(PixelPoint point) => Contains(point.X, point.Y);

    /// <summary>True when <paramref name="other"/> is not empty and lies fully inside this rectangle.</summary>
    public bool Contains(PixelRect other) =>
        !IsEmpty && !other.IsEmpty &&
        other.X >= X && other.Y >= Y && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>True when both rectangles cover at least one common pixel.</summary>
    public bool IntersectsWith(PixelRect other) =>
        !IsEmpty && !other.IsEmpty &&
        other.X < Right && X < other.Right && other.Y < Bottom && Y < other.Bottom;

    /// <inheritdoc />
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"[X={X}, Y={Y}, W={Width}, H={Height}]");

    private static double Snap(double value) => Math.Round(value, SnapDecimals, MidpointRounding.AwayFromZero);

    private static void RequireFinite(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be a finite number.");
        }
    }

    private static void RequireSize(double value, string name)
    {
        RequireFinite(value, name);
        if (value < 0)
        {
            throw new ArgumentOutOfRangeException(name, value, "The size must not be negative.");
        }
    }

    private static int ToInt(double value, string name)
    {
        if (value < int.MinValue || value > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(name, value, "The rectangle does not fit in int pixel coordinates.");
        }

        return (int)value;
    }
}

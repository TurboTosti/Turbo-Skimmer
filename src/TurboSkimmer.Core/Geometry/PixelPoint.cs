namespace TurboSkimmer.Geometry;

/// <summary>A point in physical pixels (D3). Coordinates can be negative on multi-monitor setups.</summary>
public readonly record struct PixelPoint(int X, int Y)
{
    /// <summary>Returns this point moved by <paramref name="dx"/> and <paramref name="dy"/>.</summary>
    public PixelPoint Offset(int dx, int dy) => new(X + dx, Y + dy);

    /// <inheritdoc />
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"({X}, {Y})");
}

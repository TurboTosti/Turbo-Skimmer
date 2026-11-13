using TurboSkimmer.Geometry;

namespace TurboSkimmer.Layout;

/// <summary>Text regions that stay bright when the dim layer is enabled.</summary>
public static class DimMask
{
    /// <summary>Inflates lines, clips to the scene, and merges touching regions into bounding rectangles.
    /// Fractional padding rounds outward to whole pixels. Empty lines do not create regions.</summary>
    public static IReadOnlyList<PixelRect> TextRegions(OverlayScene scene, double paddingRatio = 0.35)
    {
        ArgumentNullException.ThrowIfNull(scene);
        if (!double.IsFinite(paddingRatio) || paddingRatio < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(paddingRatio));
        }

        var regions = new List<PixelRect>();
        foreach (PixelRect line in scene.TextLines)
        {
            if (line.IsEmpty)
            {
                continue;
            }

            double padding = Math.Ceiling(Math.Round(line.Height * paddingRatio, 9));
            // Clip before converting to integers, so large padding cannot overflow coordinates.
            int left = (int)Math.Clamp(line.X - padding, 0, scene.Width);
            int top = (int)Math.Clamp(line.Y - padding, 0, scene.Height);
            int right = (int)Math.Clamp((double)line.X + line.Width + padding, 0, scene.Width);
            int bottom = (int)Math.Clamp((double)line.Y + line.Height + padding, 0, scene.Height);
            PixelRect region = PixelRect.FromLTRB(left, top, right, bottom);
            if (region.IsEmpty)
            {
                continue;
            }

            for (int i = 0; i < regions.Count;)
            {
                PixelRect other = regions[i];
                if (region.X <= other.Right && other.X <= region.Right &&
                    region.Y <= other.Bottom && other.Y <= region.Bottom)
                {
                    region = region.Union(other);
                    regions.RemoveAt(i);
                    // The larger bounds can now touch a region already checked.
                    i = 0;
                }
                else
                {
                    i++;
                }
            }

            regions.Add(region);
        }

        return regions.OrderBy(region => region.Y).ThenBy(region => region.X).ToArray();
    }
}

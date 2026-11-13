using System.Globalization;
using TurboSkimmer.Diagnostics;
using TurboSkimmer.Geometry;
using TurboSkimmer.Ocr;

namespace TurboSkimmer.Windows.Tests.TestSupport;

/// <summary>One expected word and the OCR word that covers it most, if any.</summary>
internal sealed record WordMatch(SyntheticWord Expected, OcrWordBox? Found)
{
    /// <summary>True when OCR read the exact text.</summary>
    public bool ExactText => Found is not null && Found.Text == Expected.Text;

    /// <summary>The largest distance between a found box edge and the same ink box edge, in pixels.</summary>
    public int EdgeDistance => Found is null ? int.MaxValue : WordMatcher.EdgeDistance(Found.Bounds, Expected.InkBox);
}

/// <summary>Compares OCR results with the words of a <see cref="SyntheticPage"/>.</summary>
internal static class WordMatcher
{
    /// <summary>For each expected word, the found word whose box shares the most pixels with the ink box.</summary>
    public static List<WordMatch> Match(IReadOnlyList<SyntheticWord> expected, OcrPage page)
    {
        OcrWordBox[] found = [.. page.Lines.SelectMany(line => line.Words)];
        return [.. expected.Select(word => new WordMatch(word, BestOverlap(word.InkBox, found)))];
    }

    /// <summary>The largest of the four edge distances between two boxes.</summary>
    public static int EdgeDistance(PixelRect a, PixelRect b) =>
        Math.Max(Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y)),
            Math.Max(Math.Abs(a.Right - b.Right), Math.Abs(a.Bottom - b.Bottom)));

    /// <summary>The found words with the same text as <paramref name="word"/> and a box within
    /// <paramref name="maxDistance"/> pixels of its ink box.</summary>
    public static int CountCopies(SyntheticWord word, OcrPage page, int maxDistance) =>
        page.Lines.SelectMany(line => line.Words)
            .Count(found => found.Text == word.Text && EdgeDistance(found.Bounds, word.InkBox) <= maxDistance);

    /// <summary>A one-line summary of the edge distances: min, median, 95th percentile and max per edge.</summary>
    public static string EdgeStatistics(IEnumerable<WordMatch> matches)
    {
        WordMatch[] exact = [.. matches.Where(match => match.ExactText)];
        return string.Join(", ",
            Statistic("left", exact.Select(m => m.Found!.Bounds.X - m.Expected.InkBox.X)),
            Statistic("top", exact.Select(m => m.Found!.Bounds.Y - m.Expected.InkBox.Y)),
            Statistic("right", exact.Select(m => m.Found!.Bounds.Right - m.Expected.InkBox.Right)),
            Statistic("bottom", exact.Select(m => m.Found!.Bounds.Bottom - m.Expected.InkBox.Bottom)));
    }

    private static OcrWordBox? BestOverlap(PixelRect ink, OcrWordBox[] found)
    {
        OcrWordBox? best = null;
        long bestArea = 0;
        foreach (OcrWordBox word in found)
        {
            long area = word.Bounds.Intersect(ink).Area;
            if (area > bestArea)
            {
                best = word;
                bestArea = area;
            }
        }

        return best;
    }

    private static string Statistic(string name, IEnumerable<int> values)
    {
        int[] sorted = [.. values.Order()];
        if (sorted.Length == 0)
        {
            return $"{name} -";
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{name} [{sorted[0]}, med {sorted[sorted.Length / 2]}, p95 {sorted[sorted.Length * 19 / 20]}, {sorted[^1]}]");
    }
}

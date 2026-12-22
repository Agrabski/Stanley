using SkiaSharp;

namespace Stanley.Rendering;

/// <summary>
/// About how long Skia takes to draw some art, told without drawing it (docs/sticker-system.md §6.5).
/// It isn't the number of points that counts but how many edges cross each row of pixels: Skia
/// keeps those sorted, which takes about the square of their number. An engraving of fifty thousand short
/// lines draws in no time, one scribble of twenty thousand strokes right across takes over ten seconds.
/// </summary>
internal static class DrawingCost
{
    /// <summary>Bands the art's height is divided in, to count the edges in each.</summary>
    private const int Bands = 64;

    // In nanoseconds, measured on Skia drawing without a graphics card; within about three times of what it takes.
    private const double PerPiece = 400;
    private const double PerPixel = 0.3;
    private const double PerEdgeInRow = 50;
    private const double PerPairInRow = 0.005;

    /// <summary>The dashes Skia puts on one line at most.</summary>
    private const double MostDashes = 1_000_000;

    /// <summary>Nanoseconds to draw all of <paramref name="art"/> with the longer side of its view box <paramref name="pixels"/> long.</summary>
    public static double Of(ParsedArt art, int pixels)
    {
        var box = art.ViewBox;
        var scale = pixels / Math.Max(box.Width, box.Height);
        double cost = 0;
        SKPath? lastClip = null;
        double clipCost = 0;
        foreach (var element in art.Layers.Values.SelectMany(l => l))
        {
            if (element.Clip is { } clip)
            {
                if (!ReferenceEquals(clip, lastClip))
                    (lastClip, clipCost) = (clip, OfPath(clip, box, scale, null));
                cost += clipCost;
            }
            if (element.Fill is not null)
                cost += OfPath(element.Path, box, scale, null);
            if (element.Stroke is not null)
                cost += OfPath(element.Path, box, scale, element);
        }
        return cost;
    }

    private static double OfPath(SKPath path, SKRect box, float scale, ArtElement? stroked)
    {
        Span<double> bands = stackalloc double[Bands];
        var bandHeight = box.Height / Bands;
        var width = stroked?.StrokeWidth ?? 0;
        double pieces = 0, length = 0;
        var ends = new SKPoint[4];
        using var iterator = path.CreateRawIterator();
        SKPathVerb verb;
        while ((verb = iterator.Next(ends)) != SKPathVerb.Done)
        {
            var count = verb switch { SKPathVerb.Line => 2, SKPathVerb.Quad or SKPathVerb.Conic => 3, SKPathVerb.Cubic => 4, _ => 0 };
            for (var i = 1; i < count; i++)
            {
                var (top, bottom) = (Math.Min(ends[i - 1].Y, ends[i].Y), Math.Max(ends[i - 1].Y, ends[i].Y));
                pieces++;
                length += SKPoint.Distance(ends[i - 1], ends[i]);
                Add(bands, (top - width / 2 - box.Top) / bandHeight, (bottom + width / 2 - box.Top) / bandHeight, stroked is null ? 1 : 2);
            }
        }
        if (stroked?.Dash is { } dash && dash.Sum() is > 0 and var period)
        {
            // Each dash is a little outline of its own, somewhere along the line.
            var dashes = Math.Min(length / period, MostDashes);
            pieces += dashes * 4;
            for (var i = 0; i < Bands; i++)
                bands[i] += dashes / Bands * Math.Min(Bands, width / bandHeight) * 2;
        }
        var bounds = path.Bounds;
        bounds.Inflate(width / 2, width / 2);
        var seen = SKRect.Intersect(bounds, box);
        var rows = bandHeight * scale;
        var cost = pieces * PerPiece + Math.Max(0, seen.Width * scale) * Math.Max(0, seen.Height * scale) * PerPixel;
        foreach (var edges in bands)
            cost += rows * (edges * PerEdgeInRow + edges * edges * PerPairInRow);
        return cost;
    }

    private static void Add(Span<double> bands, double from, double to, double edges)
    {
        if (!(to > 0 && from < Bands)) // the other way round, so that not-a-number is nowhere
            return;
        (from, to) = (Math.Max(from, 0), Math.Min(to, Bands));
        for (var i = (int)from; i < to; i++)
            bands[i] += edges * (Math.Min(to, i + 1) - Math.Max(from, i));
    }
}

using Stanley.ProjectModel.Geometry;

namespace Stanley.Editing;

/// <summary>A line the thing being dragged came into line with, for the view to draw while the drag lasts: from one end of what lines up to the other.</summary>
public readonly record struct GuideLine(Point2D From, Point2D To)
{
    public bool IsVertical => From.X == To.X;
}

/// <summary>How much further a drag should go to come into line (zero on an axis nothing was near on), and the lines it came into line with.</summary>
public sealed record GuideSnap(double Dx, double Dy, IReadOnlyList<GuideLine> Guides)
{
    public static GuideSnap None { get; } = new(0, 0, []);
}

/// <summary>
/// Smart guides (docs/align-and-guides.md): while something is dragged, its edges and middle
/// are pulled into line with the edges and middles of the other things in its panel, and of the
/// panel itself. Pure geometry over boxes; the caller supplies the tolerance (a few screen
/// pixels turned into millimetres at the current zoom, so it feels the same at any zoom).
/// Edges go to edges and middles to middles - an edge never goes to a middle, which would make
/// everything sticky.
/// </summary>
public static class SmartGuides
{
    /// <summary>What counts as "in line" once snapped (mm) - rounding only.</summary>
    private const double Epsilon = 1e-6;

    /// <summary>
    /// Snaps <paramref name="moving"/> - the box of what's being dragged, where the pointer has
    /// it now - against <paramref name="others"/>. <paramref name="snapX"/> / <paramref name="snapY"/>
    /// false leaves that axis alone (something else already settled it).
    /// </summary>
    public static GuideSnap Snap(Rect2D moving, IReadOnlyList<Rect2D> others, double tolerance, bool snapX = true, bool snapY = true)
    {
        if (tolerance <= 0 || others.Count == 0 || !snapX && !snapY)
            return GuideSnap.None;

        var dx = snapX ? BestDelta(moving.Left, moving.MidX, moving.Right, others, o => (o.Left, o.MidX, o.Right), tolerance) : null;
        var dy = snapY ? BestDelta(moving.Top, moving.MidY, moving.Bottom, others, o => (o.Top, o.MidY, o.Bottom), tolerance) : null;
        if (dx is null && dy is null)
            return GuideSnap.None;

        var snapped = moving with { X = moving.X + (dx ?? 0), Y = moving.Y + (dy ?? 0) };
        var guides = new List<GuideLine>();
        if (dx is not null)
        {
            foreach (var (x, from, to) in Lines(snapped.Left, snapped.MidX, snapped.Right, snapped.Top, snapped.Bottom,
                         others, o => (o.Left, o.MidX, o.Right), o => (o.Top, o.Bottom)))
                guides.Add(new GuideLine(new Point2D(x, from), new Point2D(x, to)));
        }
        if (dy is not null)
        {
            foreach (var (y, from, to) in Lines(snapped.Top, snapped.MidY, snapped.Bottom, snapped.Left, snapped.Right,
                         others, o => (o.Top, o.MidY, o.Bottom), o => (o.Left, o.Right)))
                guides.Add(new GuideLine(new Point2D(from, y), new Point2D(to, y)));
        }
        return new GuideSnap(dx ?? 0, dy ?? 0, guides);
    }

    /// <summary>The smallest move that brings an edge onto another's edge, or the middle onto another's middle; null if none is within <paramref name="tolerance"/>.</summary>
    private static double? BestDelta(double start, double middle, double end, IReadOnlyList<Rect2D> others,
        Func<Rect2D, (double Start, double Middle, double End)> along, double tolerance)
    {
        double? best = null;
        void Consider(double delta)
        {
            if (Math.Abs(delta) <= tolerance && (best is null || Math.Abs(delta) < Math.Abs(best.Value)))
                best = delta;
        }

        foreach (var other in others)
        {
            var (otherStart, otherMiddle, otherEnd) = along(other);
            Consider(otherStart - start);
            Consider(otherEnd - start);
            Consider(otherStart - end);
            Consider(otherEnd - end);
            Consider(otherMiddle - middle);
        }
        return best;
    }

    /// <summary>One line per position the snapped box shares with any of <paramref name="others"/>, reaching across the box and everything on it.</summary>
    private static IEnumerable<(double Position, double From, double To)> Lines(double start, double middle, double end, double crossStart, double crossEnd,
        IReadOnlyList<Rect2D> others, Func<Rect2D, (double Start, double Middle, double End)> along, Func<Rect2D, (double Start, double End)> across)
    {
        var lines = new List<(double Position, double From, double To)>();
        void Add(double position, double from, double to)
        {
            for (var i = 0; i < lines.Count; i++)
            {
                if (Math.Abs(lines[i].Position - position) > Epsilon)
                    continue;
                lines[i] = (lines[i].Position, Math.Min(lines[i].From, from), Math.Max(lines[i].To, to));
                return;
            }
            lines.Add((position, Math.Min(from, crossStart), Math.Max(to, crossEnd)));
        }

        foreach (var other in others)
        {
            var (otherStart, otherMiddle, otherEnd) = along(other);
            var (from, to) = across(other);
            foreach (var edge in (double[])[start, end])
            {
                if (Math.Abs(otherStart - edge) <= Epsilon)
                    Add(otherStart, from, to);
                else if (Math.Abs(otherEnd - edge) <= Epsilon)
                    Add(otherEnd, from, to);
            }
            if (Math.Abs(otherMiddle - middle) <= Epsilon)
                Add(otherMiddle, from, to);
        }
        return lines;
    }
}

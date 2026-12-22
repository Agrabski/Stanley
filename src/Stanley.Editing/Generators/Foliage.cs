using Stanley.ProjectModel.Geometry;

namespace Stanley.Editing;

/// <summary>
/// A mass of leaves, the way a cartoonist draws one: overlapping discs with a single scalloped line
/// around the lot. The line is what a ray from <paramref name="middle"/> meets last, so it's always
/// one closed ring whatever the discs do.
/// </summary>
/// <param name="ground">Leaves stop at this height, flat: a bush sitting on the ground.</param>
internal sealed class Foliage(IReadOnlyList<Foliage.Disc> discs, Point2D middle, double ground = double.PositiveInfinity)
{
    public readonly record struct Disc(double X, double Y, double R);

    private const int Samples = 240;
    private const int Ground = -1;

    /// <summary>The scalloped ring around every disc.</summary>
    public List<ShapeAnchor> Ring()
    {
        // Start where one disc hands over to the next, so no scallop is cut in two.
        var start = 0.0;
        var last = Farthest(0).Disc;
        for (var i = 1; i < Samples; i++)
        {
            var angle = 2 * Math.PI * i / Samples;
            if (Farthest(angle).Disc == last)
                continue;
            start = Handover(2 * Math.PI * (i - 1) / Samples, angle, last);
            break;
        }
        var outline = new Outline(Point(start));
        Walk(outline, start, start + 2 * Math.PI);
        return outline.Closed();
    }

    /// <summary>The shaded side: what's left of the leaves, down and to the right, when the light has taken the rest - the same leaves, moved up and to the left by <paramref name="depth"/>. Null when nothing is.</summary>
    public List<ShapeAnchor>? ShadedSide(double depth)
    {
        var lit = new Foliage(discs.Select(d => new Disc(d.X - depth, d.Y - depth * 0.9, d.R)).ToList(), middle);
        const double away = Math.PI * 0.23;
        double Gap(double angle) => Farthest(angle).Reach - lit.Farthest(angle).Reach;
        if (Gap(away) <= 0)
            return null;
        double Edge(int way)
        {
            var angle = away;
            for (var i = 0; i < Samples / 2 && Gap(angle + way * 2 * Math.PI / Samples) > depth * 0.05; i++)
                angle += way * 2 * Math.PI / Samples;
            return angle;
        }
        var (from, to) = (Edge(-1), Edge(1));
        if (to - from < 0.3)
            return null;
        var outline = new Outline(Point(from));
        Walk(outline, from, to);
        outline.Line(lit.Point(to));
        lit.Walk(outline, to, from);
        return outline.Closed();
    }

    /// <summary>Along the ring from one angle to another, either way round, an arc per scallop.</summary>
    private void Walk(Outline outline, double from, double to)
    {
        var way = Math.Sign(to - from);
        var step = way * 2 * Math.PI / Samples;
        var angle = from;
        var disc = Farthest(from + step * 0.01).Disc;
        var began = from;
        for (var next = from + step; ; next += step)
        {
            var end = way * (to - next) <= 1e-9;
            var here = end ? to : next;
            var now = end ? disc : Farthest(here).Disc;
            if (now != disc || end)
            {
                var handover = end ? to : Handover(angle, here, disc);
                // A scallop too small to see would only be a kink in the line.
                if (end || disc == Ground || now == Ground || Math.Abs(handover - began) > 0.045)
                {
                    var target = end ? Point(to) : Point(handover);
                    if (disc == Ground)
                        outline.Line(target);
                    else
                        outline.Arc(target, Turn(discs[disc], outline.At, target, way));
                    began = handover;
                }
                disc = now;
            }
            if (end)
                return;
            angle = here;
        }
    }

    private static double Turn(Disc disc, Point2D from, Point2D to, int way)
    {
        var turn = Math.Atan2(to.Y - disc.Y, to.X - disc.X) - Math.Atan2(from.Y - disc.Y, from.X - disc.X);
        while (turn * way < 0)
            turn += way * 2 * Math.PI;
        // Never nearly the whole way round: that's two points out of order, not a scallop.
        return Math.Abs(turn) > 1.7 * Math.PI ? 0 : turn;
    }

    private double Handover(double low, double high, int disc)
    {
        for (var i = 0; i < 24; i++)
        {
            var mid = (low + high) / 2;
            if (Farthest(mid).Disc == disc)
                low = mid;
            else
                high = mid;
        }
        return (low + high) / 2;
    }

    public Point2D Point(double angle)
    {
        var reach = Farthest(angle).Reach;
        return new Point2D(middle.X + Math.Cos(angle) * reach, middle.Y + Math.Sin(angle) * reach);
    }

    private (int Disc, double Reach) Farthest(double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        var (best, reach) = (0, 0.0);
        for (var i = 0; i < discs.Count; i++)
        {
            var (x, y) = (discs[i].X - middle.X, discs[i].Y - middle.Y);
            var along = x * cos + y * sin;
            var inside = along * along - (x * x + y * y - discs[i].R * discs[i].R);
            if (inside >= 0 && along + Math.Sqrt(inside) > reach + 1e-9)
                (best, reach) = (i, along + Math.Sqrt(inside));
        }
        return sin > 1e-9 && reach * sin > ground - middle.Y ? (Ground, (ground - middle.Y) / sin) : (best, reach);
    }
}

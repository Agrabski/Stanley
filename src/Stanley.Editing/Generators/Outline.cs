using Stanley.ProjectModel.Geometry;

namespace Stanley.Editing;

/// <summary>A pen walking along an outline: straight edges, curves and arcs from point to point, ending up as anchors.</summary>
internal sealed class Outline
{
    private readonly List<(Point2D In, Point2D At, Point2D Out)> _nodes = [];

    public Outline(double x, double y) : this(new Point2D(x, y)) { }

    public Outline(Point2D start) => _nodes.Add((start, start, start));

    public Point2D At => _nodes[^1].At;

    public Outline Line(Point2D to)
    {
        _nodes.Add((to, to, to));
        return this;
    }

    public Outline Line(double x, double y) => Line(new Point2D(x, y));

    public Outline Curve(Point2D leave, Point2D arrive, Point2D to)
    {
        _nodes[^1] = _nodes[^1] with { Out = leave };
        _nodes.Add((arrive, to, to));
        return this;
    }

    /// <summary>A curve pulled towards one point - the quadratic kind.</summary>
    public Outline Bow(Point2D pull, Point2D to) => Curve(Lerp(At, pull, 2.0 / 3), Lerp(to, pull, 2.0 / 3), to);

    public Outline Bow(double pullX, double pullY, Point2D to) => Bow(new Point2D(pullX, pullY), to);

    public Outline Bow(double pullX, double pullY, double x, double y) => Bow(new Point2D(pullX, pullY), new Point2D(x, y));

    /// <summary>A round arc to <paramref name="to"/> turning through <paramref name="turn"/> radians - clockwise as seen on the page when positive.</summary>
    public Outline Arc(Point2D to, double turn)
    {
        var from = At;
        var chord = Distance(from, to);
        if (Math.Abs(turn) < 0.02 || chord < 1e-6)
            return Line(to);
        // The centre sits off the middle of the chord, to the right of the way there for a clockwise turn.
        var off = chord / 2 / Math.Tan(turn / 2);
        var (ux, uy) = ((to.X - from.X) / chord, (to.Y - from.Y) / chord);
        var centre = new Point2D((from.X + to.X) / 2 - uy * off, (from.Y + to.Y) / 2 + ux * off);
        var pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(turn) / (Math.PI * 0.6)));
        var step = turn / pieces;
        var k = 4.0 / 3 * Math.Tan(step / 4);
        for (var i = 1; i <= pieces; i++)
        {
            var a = At;
            var b = i == pieces ? to : RotateAbout(from, centre, step * i);
            Curve(new Point2D(a.X - (a.Y - centre.Y) * k, a.Y + (a.X - centre.X) * k), new Point2D(b.X + (b.Y - centre.Y) * k, b.Y - (b.X - centre.X) * k), b);
        }
        return this;
    }

    /// <summary>The walk as an open line's anchors.</summary>
    public List<ShapeAnchor> Open() => _nodes.Select(Anchor).ToList();

    /// <summary>The walk as a ring: back to where it started, which it may already have reached.</summary>
    public List<ShapeAnchor> Closed()
    {
        var nodes = _nodes.ToList();
        if (nodes.Count > 1 && Distance(nodes[0].At, nodes[^1].At) < 1e-6)
        {
            nodes[0] = nodes[0] with { In = nodes[^1].In };
            nodes.RemoveAt(nodes.Count - 1);
        }
        // A leaf has only its two ends, and a ring needs three points: one more, halfway along its first side.
        if (nodes.Count == 2)
        {
            var (a, b) = (nodes[0], nodes[1]);
            var middle = Lerp(a.Out, b.In, 0.5);
            var (start, end) = (Lerp(a.At, a.Out, 0.5), Lerp(b.In, b.At, 0.5));
            var (arrive, leave) = (Lerp(start, middle, 0.5), Lerp(middle, end, 0.5));
            nodes[0] = a with { Out = start };
            nodes[1] = b with { In = end };
            nodes.Insert(1, (arrive, Lerp(arrive, leave, 0.5), leave));
        }
        return nodes.Select(Anchor).ToList();
    }

    /// <summary>A line through every point, smooth but for those named as sharp.</summary>
    public static List<ShapeAnchor> Through(IReadOnlyList<(Point2D Point, bool Sharp)> points, bool closed, double tension = 1.0 / 3)
    {
        var anchors = new List<ShapeAnchor>(points.Count);
        for (var i = 0; i < points.Count; i++)
        {
            var (p, sharp) = points[i];
            if (sharp || !closed && (i == 0 || i == points.Count - 1))
            {
                anchors.Add(AnchorRing.Corner(p));
                continue;
            }
            var before = points[(i + points.Count - 1) % points.Count].Point;
            var after = points[(i + 1) % points.Count].Point;
            var along = Distance(before, after);
            if (along < 1e-9)
            {
                anchors.Add(AnchorRing.Corner(p));
                continue;
            }
            var (dx, dy) = ((after.X - before.X) / along, (after.Y - before.Y) / along);
            var (back, forth) = (Distance(before, p) * tension, Distance(p, after) * tension);
            anchors.Add(new ShapeAnchor(p, new(p.X - dx * back, p.Y - dy * back), new(p.X + dx * forth, p.Y + dy * forth), AnchorHandleKind.Smooth));
        }
        return anchors;
    }

    private static ShapeAnchor Anchor((Point2D In, Point2D At, Point2D Out) node)
    {
        var (ax, ay) = (node.At.X - node.In.X, node.At.Y - node.In.Y);
        var (bx, by) = (node.Out.X - node.At.X, node.Out.Y - node.At.Y);
        var size = Math.Sqrt((ax * ax + ay * ay) * (bx * bx + by * by));
        var smooth = size > 1e-12 && Math.Abs(ax * by - ay * bx) < 0.02 * size && ax * bx + ay * by > 0;
        return new ShapeAnchor(node.At, node.In, node.Out, smooth ? AnchorHandleKind.Smooth : AnchorHandleKind.Corner);
    }

    public static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    public static Point2D Lerp(Point2D a, Point2D b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    private static Point2D RotateAbout(Point2D p, Point2D centre, double angle)
    {
        var (sin, cos) = Math.SinCos(angle);
        var (x, y) = (p.X - centre.X, p.Y - centre.Y);
        return new Point2D(centre.X + x * cos - y * sin, centre.Y + x * sin + y * cos);
    }
}

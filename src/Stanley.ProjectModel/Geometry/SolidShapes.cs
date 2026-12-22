using System.Text.Json.Serialization;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Geometry;

/// <summary>A flat drawing's idea of a solid: what a <see cref="Issues.SolidElement"/> is a picture of.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<SolidKind>))]
public enum SolidKind
{
    Box,
    Cylinder,
    Cone,
    Sphere,
    Pyramid,

    /// <summary>A triangle's worth of depth: a roof, a tent, a wedge.</summary>
    Prism
}

/// <summary>
/// Where a solid is looked at from: <see cref="AboveRight"/> shows its top and its right side
/// as well as its front. The nine lie in a three-by-three grid, the straight-on view in the middle.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<SolidView>))]
public enum SolidView
{
    AboveLeft,
    Above,
    AboveRight,
    Left,
    Front,
    Right,
    BelowLeft,
    Below,
    BelowRight
}

/// <summary>One visible face - or a patch of shadow or shine on a round one - as a closed ring, and how much lighter (up to 1) or darker (down to -1) than the solid's colour it is.</summary>
public sealed record SolidFace(IReadOnlyList<ShapeAnchor> Anchors, double Shade);

/// <summary>
/// A solid as flat bezier outlines. Painted in order: <paramref name="Outline"/> in the solid's own
/// colour, then <paramref name="Faces"/> over it, then the ink - <paramref name="Outline"/> again and
/// the <paramref name="Edges"/> inside it, which are open lines.
/// </summary>
/// <param name="Outline">The closed ring round everything that shows.</param>
/// <param name="Faces">What's lighter or darker than the front, back to front; the front itself is the outline's own fill, so no seams show between faces.</param>
/// <param name="Edges">Where two visible faces meet: each line once, so dashes don't double up.</param>
public sealed record SolidDrawing(IReadOnlyList<ShapeAnchor> Outline, IReadOnlyList<SolidFace> Faces, IReadOnlyList<IReadOnlyList<ShapeAnchor>> Edges);

/// <summary>
/// Draws solids (issue #137, docs/solid-shapes.md): a pure function from kind, view and box to flat
/// outlines that fill the box exactly. It's a drawing convention, not a 3D engine: the depth shown
/// follows the box's shorter side, so a tall tower doesn't get a tall roof.
/// </summary>
public static class SolidShapes
{
    /// <summary>How far back a box's far side is drawn, as a fraction of its box's shorter side.</summary>
    private const double BoxDepth = 0.26;

    // The light comes from above, a little to the left.
    private const double TopShade = 0.4;
    private const double LeftShade = -0.14;
    private const double RightShade = -0.28;
    private const double BottomShade = -0.42;
    private const double ShineShade = 0.6;

    private static readonly SolidView[] AllViews = Enum.GetValues<SolidView>();
    private static readonly SolidView[] RoundViews = [SolidView.Above, SolidView.Front, SolidView.Below];

    /// <summary>The views that look different for <paramref name="kind"/>: a round solid is the same from the left as from the right.</summary>
    public static IReadOnlyList<SolidView> Views(SolidKind kind) => IsRound(kind) ? RoundViews : AllViews;

    /// <summary>The one of <see cref="Views"/> that <paramref name="view"/> comes to for <paramref name="kind"/>. A solid keeps the view it was given, so a box made a cylinder and then a box again is where it was.</summary>
    public static SolidView Shown(SolidKind kind, SolidView view) => !IsRound(kind) ? view : Up(view) switch
    {
        > 0 => SolidView.Above,
        < 0 => SolidView.Below,
        _ => SolidView.Front
    };

    public static SolidDrawing Draw(SolidKind kind, SolidView view, Rect2D box) => kind switch
    {
        SolidKind.Cylinder => Cylinder(Up(view), box),
        SolidKind.Cone => Cone(Up(view), box),
        SolidKind.Sphere => Sphere(Up(view), box),
        _ => Polyhedron(kind, Across(view), Up(view), box)
    };

    private static bool IsRound(SolidKind kind) => kind is SolidKind.Cylinder or SolidKind.Cone or SolidKind.Sphere;

    /// <summary>1 looking at the right side, -1 at the left, 0 at neither.</summary>
    private static int Across(SolidView view) => (int)view % 3 - 1;

    /// <summary>1 looking down from above, -1 up from below, 0 level.</summary>
    private static int Up(SolidView view) => 1 - (int)view / 3;

    // ---------------------------------------------------------------- flat-sided solids

    /// <summary>A corner in the solid's own space, each way from 0 to 1: left to right, bottom to top, front to back.</summary>
    private readonly record struct Corner3(double Across, double Up, double Back);

    /// <summary>
    /// The solid's corners go onto a front rectangle and a back one, set apart by the view; a face
    /// shows if its corners still run clockwise there, an edge between two faces that show is drawn
    /// as a line, and the edges with only one make the outline.
    /// </summary>
    private static SolidDrawing Polyhedron(SolidKind kind, int across, int up, Rect2D box)
    {
        var (corners, faces) = Corners(kind);
        var points = Project(kind, corners, across, up, box);

        var visible = faces.Where(f => Area(f.Corners.Select(i => points[i]).ToList()) > 1e-6 * box.Width * box.Height).ToList();
        if (visible.Count == 0) // a box with no size at all
            return new SolidDrawing(AnchorRing.Rectangle(box), [], []);

        var sides = visible.SelectMany(f => f.Corners.Select((from, i) => (From: from, To: f.Corners[(i + 1) % f.Corners.Length]))).ToHashSet();
        var next = sides.Where(s => !sides.Contains((s.To, s.From))).ToDictionary(s => s.From, s => s.To);
        var ring = new List<int> { next.Keys.Min() };
        while (next[ring[^1]] != ring[0])
            ring.Add(next[ring[^1]]);

        // The corners that show are fitted to the box, so it's always filled exactly (a pyramid's tip sits between the two rectangles).
        var drawn = Rect2D.FromEdges(ring.Min(i => points[i].X), ring.Min(i => points[i].Y), ring.Max(i => points[i].X), ring.Max(i => points[i].Y));
        IReadOnlyList<ShapeAnchor> Path(IEnumerable<int> corner) => AnchorRing.Rescale(corner.Select(i => AnchorRing.Corner(points[i])).ToList(), drawn, box);

        return new SolidDrawing(
            Path(ring),
            visible.Where(f => f.Shade != 0).Select(f => new SolidFace(Path(f.Corners), f.Shade)).ToList(),
            sides.Where(s => s.From < s.To && sides.Contains((s.To, s.From))).Select(s => Path([s.From, s.To])).ToList());
    }

    private static List<Point2D> Project(SolidKind kind, Corner3[] corners, int across, int up, Rect2D box)
    {
        var (w, h) = (box.Width, box.Height);
        var depth = BoxDepth * Math.Min(w, h);
        // Both sloping sides show from straight above only if it's looked at steeply enough - on a
        // tall one the lines would run together otherwise.
        var drop = across == 0 && up > 0 && kind != SolidKind.Box ? 0.3 * h : depth;
        var (left, right, top, bottom) = (0.0, w, 0.0, h);
        // How far back the rear rectangle is moved, and drawn in on each side for distance: a
        // view from a corner is drawn the plain way, its far edges parallel to its near ones.
        var (shiftX, shiftY, inX, inY) = (across * depth, -up * drop, 0.0, 0.0);
        if (across > 0)
            right -= depth;
        else if (across < 0)
            left += depth;
        if (up > 0)
            top += drop;
        else if (up < 0)
            bottom -= drop;
        if (across == 0 && up != 0)
            inX = kind == SolidKind.Box ? 0.7 * depth : 0.04 * w;
        else if (across != 0 && up == 0)
            inY = 0.45 * depth;

        return corners.Select(c =>
        {
            var x = left + c.Across * (right - left);
            var y = bottom - c.Up * (bottom - top);
            var farX = left + inX + c.Across * (right - left - 2 * inX) + shiftX;
            var farY = bottom - inY - c.Up * (bottom - top - 2 * inY) + shiftY;
            return new Point2D(x + (farX - x) * c.Back, y + (farY - y) * c.Back);
        }).ToList();
    }

    /// <summary>A solid's corners, and its faces but the back one as rings of them - clockwise seen from outside.</summary>
    private static (Corner3[] Corners, (int[] Corners, double Shade)[] Faces) Corners(SolidKind kind)
    {
        // The base first, the same for all: front left, front right, back right, back left.
        Corner3[] ground = [new(0, 0, 0), new(1, 0, 0), new(1, 0, 1), new(0, 0, 1)];
        (int[], double) bottom = ([3, 0, 1, 2], BottomShade);
        return kind switch
        {
            SolidKind.Pyramid => ([.. ground, new(0.5, 1, 0.5)],
                [([0, 4, 1], 0), ([1, 4, 2], RightShade), ([3, 4, 0], LeftShade), bottom]),
            SolidKind.Prism => ([.. ground, new(0.5, 1, 0), new(0.5, 1, 1)],
                [([0, 4, 1], 0), ([1, 4, 5, 2], RightShade), ([3, 5, 4, 0], LeftShade), bottom]),
            _ => ([.. ground, new(0, 1, 0), new(1, 1, 0), new(1, 1, 1), new(0, 1, 1)],
                [([0, 4, 5, 1], 0), ([1, 5, 6, 2], RightShade), ([3, 7, 4, 0], LeftShade), ([4, 7, 6, 5], TopShade), bottom])
        };
    }

    /// <summary>Twice the ring's area, positive when it runs clockwise on the page (y grows downwards).</summary>
    private static double Area(IReadOnlyList<Point2D> ring)
    {
        var sum = 0.0;
        for (var i = 0; i < ring.Count; i++)
        {
            var (a, b) = (ring[i], ring[(i + 1) % ring.Count]);
            sum += a.X * b.Y - b.X * a.Y;
        }
        return sum;
    }

    // ---------------------------------------------------------------- round solids

    /// <summary>Where a round side's shadow starts, in degrees round its base: 0 is the right edge, 90 the front.</summary>
    private const double ShadowAngle = 58;

    /// <summary>Half the height of a round end seen at an angle: in proportion to its width, but never taking over a flat coin's box.</summary>
    private static double EndHeight(Rect2D box) => Math.Min(0.3 * box.Width / 2, 0.28 * box.Height);

    private static SolidDrawing Cylinder(int up, Rect2D box)
    {
        var shadowX = box.MidX + box.Width / 2 * Math.Cos(Radians(ShadowAngle));
        if (up == 0)
            return new SolidDrawing(AnchorRing.Rectangle(box), [new(AnchorRing.Rectangle(Rect2D.FromEdges(shadowX, box.Top, box.Right, box.Bottom)), RightShade)], []);

        var ry = EndHeight(box);
        var top = new Ellipse(box.MidX, box.Top + ry, box.Width / 2, ry);
        var bottom = top with { Y = box.Bottom - ry };
        var end = up > 0 ? top : bottom;
        // The shadow runs on under the end, which is painted over it.
        var shadow = up > 0
            ? new Pen().Line(new Point2D(shadowX, top.Y)).Line(top.At(0)).Arc(bottom, 0, ShadowAngle)
            : new Pen().Arc(top, -ShadowAngle, 0).Line(bottom.At(0)).Line(new Point2D(shadowX, bottom.Y));
        return new SolidDrawing(
            new Pen().Arc(top, 180, 360).Arc(bottom, 0, 180).Done(),
            [new(shadow.Done(), RightShade), new(end.Ring(), up > 0 ? TopShade : BottomShade)],
            [(up > 0 ? new Pen().Arc(top, 0, 180) : new Pen().Arc(bottom, 180, 360)).Done()]);
    }

    private static SolidDrawing Cone(int up, Rect2D box)
    {
        var tip = new Point2D(box.MidX, box.Top);
        if (up == 0)
        {
            var (left, right) = (new Point2D(box.Left, box.Bottom), new Point2D(box.Right, box.Bottom));
            var shadowX = box.MidX + box.Width / 2 * Math.Cos(Radians(ShadowAngle));
            return new SolidDrawing(new Pen().Line(tip).Line(right).Line(left).Done(),
                [new(new Pen().Line(tip).Line(right).Line(new Point2D(shadowX, box.Bottom)).Done(), RightShade)], []);
        }

        var ry = EndHeight(box);
        var ground = new Ellipse(box.MidX, box.Bottom - ry, box.Width / 2, ry);
        // Where the lines from the tip just touch the base.
        var touch = -Math.Asin(Math.Min(1, ry / Math.Max(ground.Y - box.Top, 1e-9))) * 180 / Math.PI;
        var faces = new List<SolidFace> { new(new Pen().Line(tip).Arc(ground, touch, ShadowAngle).Done(), RightShade) };
        if (up < 0)
            faces.Add(new SolidFace(ground.Ring(), BottomShade));
        return new SolidDrawing(
            new Pen().Line(tip).Arc(ground, touch, 180 - touch).Done(),
            faces,
            up < 0 ? [new Pen().Arc(ground, 180 - touch, 360 + touch).Done()] : []);
    }

    private static SolidDrawing Sphere(int up, Rect2D box)
    {
        var ball = new Ellipse(box.MidX, box.MidY, box.Width / 2, box.Height / 2);
        // The shadow: a crescent down the lower right, its inner side a wider arc between the same two points.
        const double from = -38, to = 128, middle = (from + to) / 2, inner = 0.56;
        var half = Radians((to - from) / 2);
        var centre = (inner * inner - 1) / (2 * (inner - Math.Cos(half)));
        var reach = inner - centre;
        var spread = Math.Atan2(Math.Sin(half), Math.Cos(half) - centre) * 180 / Math.PI;
        var hollow = new Ellipse(
            ball.X + ball.Rx * centre * Math.Cos(Radians(middle)), ball.Y + ball.Ry * centre * Math.Sin(Radians(middle)),
            ball.Rx * reach, ball.Ry * reach);
        var shine = new Ellipse(ball.X - 0.4 * ball.Rx, ball.Y - 0.46 * ball.Ry, 0.2 * ball.Rx, 0.15 * ball.Ry);
        var girdle = ball with { Ry = 0.3 * ball.Ry };
        return new SolidDrawing(
            ball.Ring(),
            [new(new Pen().Arc(ball, from, to).Arc(hollow, middle + spread, middle - spread).Done(), RightShade), new(shine.Ring(), ShineShade)],
            up == 0 ? [] : [(up > 0 ? new Pen().Arc(girdle, 0, 180) : new Pen().Arc(girdle, 180, 360)).Done()]);
    }

    private static double Radians(double degrees) => degrees * Math.PI / 180;

    /// <summary>An upright ellipse; angles run clockwise from its right, 90 at the bottom.</summary>
    private readonly record struct Ellipse(double X, double Y, double Rx, double Ry)
    {
        public Point2D At(double degrees) => new(X + Rx * Math.Cos(Radians(degrees)), Y + Ry * Math.Sin(Radians(degrees)));

        public Point2D Tangent(double degrees) => new(-Rx * Math.Sin(Radians(degrees)), Ry * Math.Cos(Radians(degrees)));

        public IReadOnlyList<ShapeAnchor> Ring() => AnchorRing.Ellipse(new Rect2D(X - Rx, Y - Ry, 2 * Rx, 2 * Ry));
    }

    /// <summary>Strings straight lines and stretches of ellipse together into anchors.</summary>
    private sealed class Pen
    {
        private readonly List<ShapeAnchor> _anchors = [];

        public Pen Line(Point2D to)
        {
            if (_anchors.Count == 0 || !Same(_anchors[^1].Point, to))
                _anchors.Add(AnchorRing.Corner(to));
            return this;
        }

        /// <summary>A line to where the arc starts, and the arc - with a point wherever it's level or upright, so its bounds are exact.</summary>
        public Pen Arc(Ellipse ellipse, double from, double to)
        {
            Line(ellipse.At(from));
            var way = Math.Sign(to - from);
            for (var at = from; Math.Abs(to - at) > 1e-6;)
            {
                var stop = way > 0 ? Math.Min(to, (Math.Floor(at / 90 + 1e-9) + 1) * 90) : Math.Max(to, (Math.Ceiling(at / 90 - 1e-9) - 1) * 90);
                var pull = 4.0 / 3 * Math.Tan(Radians(stop - at) / 4);
                var (start, end) = (ellipse.Tangent(at), ellipse.Tangent(stop));
                var last = _anchors[^1];
                _anchors[^1] = last with { OutHandle = new Point2D(last.Point.X + pull * start.X, last.Point.Y + pull * start.Y) };
                var point = ellipse.At(stop);
                _anchors.Add(new ShapeAnchor(point, new Point2D(point.X - pull * end.X, point.Y - pull * end.Y), point,
                    Math.Abs(to - stop) > 1e-6 ? AnchorHandleKind.Smooth : AnchorHandleKind.Corner));
                at = stop;
            }
            return this;
        }

        /// <summary>The anchors; a ring that came back to its first point has it once.</summary>
        public IReadOnlyList<ShapeAnchor> Done()
        {
            if (_anchors.Count > 2 && Same(_anchors[0].Point, _anchors[^1].Point))
            {
                _anchors[0] = _anchors[0] with { InHandle = _anchors[^1].InHandle };
                _anchors.RemoveAt(_anchors.Count - 1);
            }
            return _anchors;
        }

        private static bool Same(Point2D a, Point2D b) => Math.Abs(a.X - b.X) < 1e-9 && Math.Abs(a.Y - b.Y) < 1e-9;
    }
}

using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;

namespace Stanley.Rendering;

/// <summary>Builds one tail's standalone polygon, to be unioned with its bubble's outline (<see cref="BubbleRenderer"/>).</summary>
public static class TailPath
{
    public static SKPath Generate(BubbleTail tail, BubbleShape shape, float baseHalfWidth = 16f)
    {
        if (tail.Kind == TailKind.ThoughtDots)
            return ThoughtDotsPath(tail, shape);
        if (tail.Kind == TailKind.Lightning || (tail.Kind != TailKind.JaggedTriangle && !HasPlainOutline(shape)))
            return ProfilePath(tail, shape, baseHalfWidth, tail.Kind == TailKind.Lightning ? BoltProfile : TaperProfile);
        if (tail.Bend != 0 && tail.Kind != TailKind.JaggedTriangle)
            return CurvedPath(tail, shape, UniformSpread(shape));

        // The widened spread (see SpreadFor) can absorb a concave stretch of a jagged
        // outline (e.g. a Shout tooth's inner notch) that no jag orientation can route
        // around without the tail crossing itself; retry at UniformSpread's narrower,
        // rarely-concave base. Even that can occasionally still cross itself (an acute
        // angle between the jag and the outline's own local direction), so the last
        // resort drops the jag/absorbed-anchor detail entirely for a plain 3-point
        // triangle - trivially simple, since 3 points can't self-intersect.
        var points =
            TryBuildSimplePolygon(tail, shape, SpreadFor(shape, tail.Kind, baseHalfWidth), baseHalfWidth) ??
            TryBuildSimplePolygon(tail, shape, UniformSpread(shape), baseHalfWidth) ??
            BuildPlainTriangle(tail, shape, UniformSpread(shape));

        using var builder = new SKPathBuilder();
        builder.MoveTo(points[0]);
        for (var i = 1; i < points.Count; i++)
            builder.LineTo(points[i]);
        builder.Close();
        return builder.Detach();
    }

    /// <summary>How far along a curved tail its edges have swung from the base it stands on to square across its centre line.</summary>
    private const double BaseBlend = 0.3;

    /// <summary>
    /// A tail bowed along its centre line (<see cref="BubbleTail.PointOn"/>): a ribbon as wide at
    /// the base as a straight tail, tapering evenly to the tip. Its width is measured square
    /// across the curve, so it never pinches however slantwise it leaves the bubble; only right
    /// at the bubble do the edges start from the outline itself, so there's no gap or step there.
    /// (A Shout's tail stays a zigzag - only its kink follows the bend, in <see cref="BuildPolygon"/>.)
    /// </summary>
    private static SKPath CurvedPath(BubbleTail tail, BubbleShape shape, double spread)
    {
        const int Steps = 32;
        var from = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT);
        var left = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT - spread);
        var right = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT + spread);
        var control = tail.Control(from);
        var halfWidth = Length(new Point2D(right.X - left.X, right.Y - left.Y)) / 2;

        Point2D Across(double t)
        {
            var along = new Point2D(
                (1 - t) * (control.X - from.X) + t * (tail.Target.X - control.X),
                (1 - t) * (control.Y - from.Y) + t * (tail.Target.Y - control.Y));
            var length = Length(along);
            return length < 0.0001 ? new Point2D(0, 0) : new Point2D(-along.Y / length * halfWidth, along.X / length * halfWidth);
        }

        // Which side of the curve the outline's left base point is on, once the curve is clear of the bubble.
        var square = Across(BaseBlend);
        var side = square.X * (left.X - from.X) + square.Y * (left.Y - from.Y) < 0 ? -1 : 1;
        SKPoint Edge(double t, Point2D basePoint, int sign)
        {
            var on = tail.PointOn(from, t);
            var across = Across(t);
            var blend = Math.Min(t / BaseBlend, 1);
            var x = (1 - blend) * (basePoint.X - from.X) + blend * across.X * sign;
            var y = (1 - blend) * (basePoint.Y - from.Y) + blend * across.Y * sign;
            return new SKPoint((float)(on.X + x * (1 - t)), (float)(on.Y + y * (1 - t)));
        }

        using var builder = new SKPathBuilder();
        builder.MoveTo(AnchorRingPath.ToSk(left));
        for (var i = 1; i <= Steps; i++)
            builder.LineTo(Edge((double)i / Steps, left, side));
        for (var i = Steps - 1; i >= 0; i--)
            builder.LineTo(Edge((double)i / Steps, right, -side));
        // Back through any outline points the base straddles, as BuildPolygon does.
        var absorbed = AnchorRing.AnchorsBetween(shape.Anchors, tail.AttachmentT - spread, tail.AttachmentT + spread);
        for (var i = absorbed.Count - 1; i >= 0; i--)
            builder.LineTo(AnchorRingPath.ToSk(absorbed[i]));
        builder.Close();
        return builder.Detach();
    }

    /// <summary>
    /// Whether the outline is one the classic tails were made for: an oval's few smooth anchors,
    /// where a fixed fraction of the ring is a sensible base for a tail. A box (all corners) or a
    /// ring of many anchors (a wavering outline) isn't - the same fraction is a third of a box's
    /// side, or a sliver of one wave - so those get <see cref="ProfilePath"/>, which measures the
    /// base in real distance.
    /// </summary>
    private static bool HasPlainOutline(BubbleShape shape) =>
        shape.Anchors.Count <= 8 && shape.Anchors.Any(a => a.HandleKind == AnchorHandleKind.Smooth);

    /// <summary>How wide a profiled tail's base is, in half widths: about what an oval's tail comes to at a new bubble's size.</summary>
    private const double ProfileWidth = 1.6;

    /// <summary>A plain tail's edges: straight in from the base to the tip. Each point is how far along the centre line, and how far out across it as a fraction of the base's half width.</summary>
    private static readonly (double Along, double Across)[] TaperProfile = [(0, 1), (1, 0)];

    /// <summary>
    /// A lightning bolt's two edges, as seen walking from the bubble to the tip with "out" on the
    /// right: a broad stroke leaning one way, a step back across, then a second stroke to the
    /// point. The left edge is the same list mirrored and taken at the other stroke's ends.
    /// </summary>
    private static readonly (double Along, double Across)[] BoltProfile = [(0, 1), (0.54, 1.4), (0.42, 0.3), (1, 0)];
    private static readonly (double Along, double Across)[] BoltProfileLeft = [(0, -1), (0.58, -0.3), (0.46, -1.4), (1, 0)];

    /// <summary>
    /// A tail drawn from a profile along its centre line (<see cref="BubbleTail.PointOn"/>, so a
    /// bent tail needs nothing more), its width measured square across that line. The base is
    /// the two points of the outline <paramref name="baseHalfWidth"/> either side of where the
    /// tail leaves it, and the polygon closes through the bubble's middle - inside the outline,
    /// whatever teeth or waves lie between the two - so the union has no gap and no sliver.
    /// </summary>
    private static SKPath ProfilePath(BubbleTail tail, BubbleShape shape, float baseHalfWidth, (double Along, double Across)[] profile)
    {
        var from = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT);
        var box = AnchorRing.BoundingBox(shape.Anchors);
        // No wider than the bubble can carry: a third of its smaller side.
        var half = Math.Min(baseHalfWidth * ProfileWidth, Math.Min(box.Width, box.Height) / 3);
        var before = AnchorRing.PointAt(shape.Anchors, OutlineStep(shape, tail.AttachmentT, -1, half));
        var after = AnchorRing.PointAt(shape.Anchors, OutlineStep(shape, tail.AttachmentT, 1, half));
        var control = tail.Control(from);

        Point2D Across(double t)
        {
            var along = new Point2D(
                (1 - t) * (control.X - from.X) + t * (tail.Target.X - control.X),
                (1 - t) * (control.Y - from.Y) + t * (tail.Target.Y - control.Y));
            var length = Length(along);
            return length < 0.0001 ? new Point2D(0, 0) : new Point2D(-along.Y / length * half, along.X / length * half);
        }

        // Which of the outline's two base points is on the profile's "out" side.
        var square = Across(0);
        var afterIsOut = square.X * (after.X - from.X) + square.Y * (after.Y - from.Y) >= 0;
        var (outBase, inBase) = afterIsOut ? (after, before) : (before, after);
        var right = profile;
        var left = ReferenceEquals(profile, BoltProfile) ? BoltProfileLeft : [.. profile.Select(p => (p.Along, -p.Across))];

        SKPoint At((double Along, double Across) p, Point2D basePoint)
        {
            if (p.Along <= 0)
                return AnchorRingPath.ToSk(basePoint);
            // A bent tail's edges curve with it: the centre line is sampled, the profile laid across it.
            var on = tail.PointOn(from, p.Along);
            var across = Across(p.Along);
            return new SKPoint((float)(on.X + across.X * p.Across), (float)(on.Y + across.Y * p.Across));
        }

        using var builder = new SKPathBuilder();
        builder.MoveTo(new SKPoint((float)box.MidX, (float)box.MidY));
        foreach (var p in Sampled(left, tail.Bend != 0))
            builder.LineTo(At(p, inBase));
        foreach (var p in Sampled(right, tail.Bend != 0).Reverse())
            builder.LineTo(At(p, outBase));
        builder.Close();
        return builder.Detach();
    }

    /// <summary>The profile as it is for a straight tail; for a bent one, with points added along each stretch so its edges follow the curve.</summary>
    private static IEnumerable<(double Along, double Across)> Sampled((double Along, double Across)[] profile, bool curved)
    {
        const int Steps = 12;
        yield return profile[0];
        for (var i = 1; i < profile.Length; i++)
        {
            var (a, b) = (profile[i - 1], profile[i]);
            for (var k = 1; k <= (curved ? Steps : 1); k++)
            {
                var u = (double)k / (curved ? Steps : 1);
                yield return (a.Along + (b.Along - a.Along) * u, a.Across + (b.Across - a.Across) * u);
            }
        }
    }

    /// <summary>The position on the outline <paramref name="distance"/> away from <paramref name="t"/> (straight-line), walking forwards or backwards along it.</summary>
    private static double OutlineStep(BubbleShape shape, double t, int direction, double distance)
    {
        const int Samples = 720;
        var from = AnchorRing.PointAt(shape.Anchors, t);
        // Never more than a quarter of the way round: a tiny bubble has no point that far off.
        for (var i = 1; i <= Samples / 4; i++)
        {
            var at = t + direction * (double)i / Samples;
            var p = AnchorRing.PointAt(shape.Anchors, at);
            if (Length(new Point2D(p.X - from.X, p.Y - from.Y)) >= distance)
                return at;
        }
        return t + direction * 0.25;
    }

    /// <summary>Radius of each thought dot as a fraction of the bubble's diagonal, biggest nearest the bubble (same look as <see cref="ThoughtTrailRenderer"/>, a little larger since a bubble is smaller than a panel).</summary>
    private static readonly double[] DotRadiusFractions = [0.06, 0.04, 0.025];

    /// <summary>Three separate circles, shrinking from the outline towards the target; unioned with the outline they stay detached dots.</summary>
    private static SKPath ThoughtDotsPath(BubbleTail tail, BubbleShape shape)
    {
        var basePoint = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT);
        var box = AnchorRing.BoundingBox(shape.Anchors);
        var scale = Math.Sqrt(box.Width * box.Width + box.Height * box.Height);
        using var builder = new SKPathBuilder();
        for (var i = 0; i < DotRadiusFractions.Length; i++)
        {
            var t = (i + 1.0) / DotRadiusFractions.Length;
            var at = tail.PointOn(basePoint, t);
            builder.AddCircle((float)at.X, (float)at.Y, (float)(scale * DotRadiusFractions[i]));
        }
        return builder.Detach();
    }

    /// <summary>The polygon at this spread, preferring whichever jag orientation (for <see cref="TailKind.JaggedTriangle"/>) keeps it simple; null if neither does.</summary>
    private static List<SKPoint>? TryBuildSimplePolygon(BubbleTail tail, BubbleShape shape, double spread, float baseHalfWidth)
    {
        var unflipped = BuildPolygon(tail, shape, spread, baseHalfWidth, jagFlipped: false);
        if (!HasSelfIntersection(unflipped))
            return unflipped;
        if (tail.Kind != TailKind.JaggedTriangle)
            return null;

        var flipped = BuildPolygon(tail, shape, spread, baseHalfWidth, jagFlipped: true);
        return HasSelfIntersection(flipped) ? null : flipped;
    }

    /// <summary>The guaranteed-simple last resort: no jag, no absorbed anchors, just the three points a triangle needs.</summary>
    private static List<SKPoint> BuildPlainTriangle(BubbleTail tail, BubbleShape shape, double spread) =>
    [
        AnchorRingPath.ToSk(AnchorRing.PointAt(shape.Anchors, tail.AttachmentT - spread)),
        AnchorRingPath.ToSk(tail.Target),
        AnchorRingPath.ToSk(AnchorRing.PointAt(shape.Anchors, tail.AttachmentT + spread))
    ];

    private static List<SKPoint> BuildPolygon(BubbleTail tail, BubbleShape shape, double spread, float baseHalfWidth, bool jagFlipped)
    {
        var left = AnchorRingPath.ToSk(AnchorRing.PointAt(shape.Anchors, tail.AttachmentT - spread));
        var right = AnchorRingPath.ToSk(AnchorRing.PointAt(shape.Anchors, tail.AttachmentT + spread));
        var target = AnchorRingPath.ToSk(tail.Target);
        var absorbed = AnchorRing.AnchorsBetween(shape.Anchors, tail.AttachmentT - spread, tail.AttachmentT + spread)
            .ConvertAll(AnchorRingPath.ToSk);

        var points = new List<SKPoint>(5 + absorbed.Count) { left };
        if (tail.Kind == TailKind.JaggedTriangle)
        {
            var from = AnchorRing.PointAt(shape.Anchors, tail.AttachmentT);
            var mid = AnchorRingPath.ToSk(from);
            var jag = PerpOffset(Sub(target, mid), baseHalfWidth * 0.6f);
            if (jagFlipped)
                jag = new SKPoint(-jag.X, -jag.Y);
            var kink = tail.Bend == 0 ? Lerp(mid, target, 0.45f) : AnchorRingPath.ToSk(tail.PointOn(from, 0.45));

            points.Add(Add(kink, jag));
            points.Add(target);
            points.Add(Sub(kink, jag));
        }
        else
        {
            points.Add(target);
        }
        points.Add(right);

        // The base (left..right) may straddle one or more outline vertices (e.g. a
        // Shout tooth) rather than sharing a single edge with the outline. Walk back
        // through them instead of chording straight from right to left, so that stretch
        // of the outline becomes part of the tail's own polygon and gets absorbed into
        // the union cleanly, rather than left as a sliver of the outline for the boolean
        // union to reconcile against a straight chord across it.
        for (var i = absorbed.Count - 1; i >= 0; i--)
            points.Add(absorbed[i]);

        return points;
    }

    private static bool HasSelfIntersection(List<SKPoint> polygon)
    {
        var n = polygon.Count;
        for (var i = 0; i < n; i++)
        {
            for (var j = i + 1; j < n; j++)
            {
                if (j == i + 1 || (i == 0 && j == n - 1))
                    continue;

                if (SegmentsIntersect(polygon[i], polygon[(i + 1) % n], polygon[j], polygon[(j + 1) % n]))
                    return true;
            }
        }
        return false;
    }

    private static bool SegmentsIntersect(SKPoint p1, SKPoint p2, SKPoint p3, SKPoint p4)
    {
        var d1 = Cross(Sub(p4, p3), Sub(p1, p3));
        var d2 = Cross(Sub(p4, p3), Sub(p2, p3));
        var d3 = Cross(Sub(p2, p1), Sub(p3, p1));
        var d4 = Cross(Sub(p2, p1), Sub(p4, p1));
        return ((d1 > 0 && d2 < 0) || (d1 < 0 && d2 > 0)) && ((d3 > 0 && d4 < 0) || (d3 < 0 && d4 > 0));
    }

    /// <summary>
    /// How far, as a fraction of the outline's parametric length, the tail's two base
    /// points straddle the attachment point. A jagged outline is made of many short
    /// straight edges, so this fraction alone collapses to a sliver pinched inside a
    /// single zigzag tooth instead of smoothly absorbing it into the tail; widen it to
    /// an absolute arc length there so the tail's base can blend across the jaggedness.
    /// </summary>
    private static double SpreadFor(BubbleShape shape, TailKind kind, float baseHalfWidth)
    {
        var uniform = UniformSpread(shape);
        if (kind != TailKind.JaggedTriangle)
            return uniform;

        var perimeter = EstimatePerimeter(shape);
        if (perimeter < 0.0001)
            return uniform;

        var arcSpread = Math.Min(baseHalfWidth * 2.0 / perimeter, 0.2);
        return Math.Max(uniform, arcSpread);
    }

    /// <summary>A spread narrow enough to never straddle a whole outline anchor, so the base is a single edge rather than a multi-anchor walk.</summary>
    private static double UniformSpread(BubbleShape shape) => 1.0 / (shape.Anchors.Count * 6.0);

    private static double EstimatePerimeter(BubbleShape shape, int samples = 64)
    {
        var total = 0.0;
        var prev = AnchorRing.PointAt(shape.Anchors, 0);
        for (var i = 1; i <= samples; i++)
        {
            var p = AnchorRing.PointAt(shape.Anchors, (double)i / samples);
            total += Length(new Point2D(p.X - prev.X, p.Y - prev.Y));
            prev = p;
        }
        return total;
    }

    private static double Length(Point2D v) => Math.Sqrt(v.X * v.X + v.Y * v.Y);

    private static SKPoint Lerp(SKPoint a, SKPoint b, float t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);
    private static SKPoint Sub(SKPoint a, SKPoint b) => new(a.X - b.X, a.Y - b.Y);
    private static SKPoint Add(SKPoint a, SKPoint b) => new(a.X + b.X, a.Y + b.Y);
    private static float Cross(SKPoint a, SKPoint b) => a.X * b.Y - a.Y * b.X;
    private static float Length(SKPoint v) => MathF.Sqrt(v.X * v.X + v.Y * v.Y);

    private static SKPoint PerpOffset(SKPoint direction, float length)
    {
        var len = Length(direction);
        if (len < 0.0001f)
            return new SKPoint(0, 0);
        return new SKPoint(-direction.Y / len * length, direction.X / len * length);
    }
}

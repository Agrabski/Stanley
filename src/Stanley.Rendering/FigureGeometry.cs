using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;

namespace Stanley.Rendering;

/// <summary>
/// Turns the rig's simple shapes (smoothed outlines, tapered capsules, turned ellipses)
/// into Skia paths, and combines paths. Shared by the bare body and by sticker covers,
/// which are the same shapes, clipped and grown.
/// </summary>
internal static class FigureGeometry
{
    public static SKPath Empty()
    {
        using var builder = new SKPathBuilder();
        return builder.Detach();
    }

    public static SKPath Copy(SKPath path)
    {
        using var builder = new SKPathBuilder(path);
        return builder.Detach();
    }

    /// <summary>Unions <paramref name="a"/> and <paramref name="b"/> and disposes both.</summary>
    public static SKPath Union(SKPath a, SKPath b)
    {
        if (a.IsEmpty)
        {
            a.Dispose();
            return b;
        }
        if (b.IsEmpty)
        {
            b.Dispose();
            return a;
        }
        var merged = Tangled(a, b) ? null : a.Op(b, SKPathOp.Union);
        if (merged is null || !Within(merged, SKRect.Union(a.Bounds, b.Bounds)) || !Covers(merged, a) || !Covers(merged, b) || Overfills(merged, a, b))
        {
            // Skia's path ops can fail - or, on warped art whose lines run along its own fills'
            // edges, silently drop a shape or its inside, or fill what's outside both. Union the two as regions instead.
            merged?.Dispose();
            merged = RegionUnion(a, b);
        }
        a.Dispose();
        b.Dispose();
        return merged;
    }

    /// <summary>
    /// Whether <paramref name="union"/> contains <paramref name="part"/>, going by its bounds
    /// (which catch a thin part dropped whole - a stick leg the grid's points all miss) and
    /// a 3 x 3 grid of sample points inside it (which catch a dropped inside).
    /// </summary>
    private static bool Covers(SKPath union, SKPath part)
    {
        var (outer, inner) = (union.TightBounds, part.TightBounds);
        var slack = 1e-3f * Math.Max(Math.Max(outer.Width, outer.Height), Math.Max(inner.Width, inner.Height));
        if (inner.Left < outer.Left - slack || inner.Top < outer.Top - slack || inner.Right > outer.Right + slack || inner.Bottom > outer.Bottom + slack)
            return false;
        var box = part.Bounds;
        for (var i = 1; i <= 3; i++)
        {
            for (var j = 1; j <= 3; j++)
            {
                var x = box.Left + box.Width * i / 4;
                var y = box.Top + box.Height * j / 4;
                if (part.Contains(x, y) && !union.Contains(x, y))
                    return false;
            }
        }
        return true;
    }

    /// <summary>Whether <paramref name="union"/> fills a gap neither <paramref name="a"/> nor <paramref name="b"/> does, going by a 5 x 5 grid of points.</summary>
    private static bool Overfills(SKPath union, SKPath a, SKPath b)
    {
        var box = union.TightBounds;
        var near = 1e-3f * Math.Max(box.Width, box.Height);
        for (var i = 1; i <= 5; i++)
        {
            for (var j = 1; j <= 5; j++)
            {
                var (x, y) = (box.Left + box.Width * i / 6, box.Top + box.Height * j / 6);
                if (union.Contains(x, y) && !a.Contains(x, y) && !b.Contains(x, y) && !OnEdge(a, x, y, near) && !OnEdge(b, x, y, near))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Whether <paramref name="path"/>'s outline passes within <paramref name="near"/> of a point: right on an edge, rounding alone can put it on either side.</summary>
    private static bool OnEdge(SKPath path, float x, float y, float near)
    {
        var inside = path.Contains(x, y);
        return path.Contains(x - near, y) != inside || path.Contains(x + near, y) != inside || path.Contains(x, y - near) != inside || path.Contains(x, y + near) != inside;
    }

    /// <summary>Whether <paramref name="result"/> fills nothing beyond <paramref name="limit"/>: not inside out, and no outline of its own reaching past it.</summary>
    private static bool Within(SKPath result, SKRect limit)
    {
        if (result.FillType is SKPathFillType.InverseWinding or SKPathFillType.InverseEvenOdd)
            return false;
        if (result.IsEmpty)
            return true;
        var box = result.TightBounds;
        var slack = 1e-3f * Math.Max(limit.Width, limit.Height);
        return box.Left >= limit.Left - slack && box.Top >= limit.Top - slack && box.Right <= limit.Right + slack && box.Bottom <= limit.Bottom + slack;
    }

    /// <summary>
    /// Whether <paramref name="result"/> can be <paramref name="a"/> with <paramref name="b"/> intersected or
    /// taken out: it stays within what it's cut from, and at points across that - a 5 x 5 grid, and midway
    /// between opposite points of the outline, which are inside even a stick of a leg - it covers what it should.
    /// </summary>
    private static bool Cuts(SKPath result, SKPath a, SKPath b, bool intersect)
    {
        var box = a.TightBounds;
        if (intersect && !box.IntersectsWithInclusive(b.TightBounds))
            return result.IsEmpty;
        var limit = intersect ? SKRect.Intersect(box, b.TightBounds) : box;
        if (!Within(result, limit))
            return false;
        for (var i = 1; i <= 5; i++)
        {
            for (var j = 1; j <= 5; j++)
            {
                if (!Right(limit.Left + limit.Width * i / 6, limit.Top + limit.Height * j / 6))
                    return false;
            }
        }
        var points = a.Points;
        var half = points.Length / 2;
        for (var i = 0; i < half; i += Math.Max(1, half / 12))
        {
            if (!Right((points[i].X + points[i + half].X) / 2, (points[i].Y + points[i + half].Y) / 2))
                return false;
        }
        return true;

        bool Right(float x, float y)
        {
            if (result.Contains(x, y) == (a.Contains(x, y) && b.Contains(x, y) == intersect))
                return true;
            var near = 1e-3f * Math.Max(limit.Width, limit.Height);
            return OnEdge(a, x, y, near) || OnEdge(b, x, y, near);
        }
    }

    /// <summary>
    /// Whether two outlines cross themselves and each other so often that Skia's path ops would
    /// take minutes or hours over them (a scribbled star of a thousand points in imported art):
    /// they're combined as regions then, coarser but in no time.
    /// </summary>
    public static bool Tangled(SKPath a, SKPath b) => a.PointCount + b.PointCount >= 250 && Crossings(a, b) is null;

    /// <summary>About how many pieces of the two outlines cross, which is what combining them takes its time over; null if it's too many (<see cref="Tangled"/>).</summary>
    public static int? Crossings(SKPath a, SKPath b)
    {
        const int tooLong = 20_000, tooManyCrossings = 60_000;
        if (a.PointCount + b.PointCount > tooLong)
            return null;
        // Pieces whose boxes overlap, which is what the path ops have to look into: a sweep from left to right.
        var pieces = new List<SKRect>();
        var ends = new SKPoint[4];
        foreach (var path in new[] { a, b })
        {
            using var iterator = path.CreateRawIterator();
            SKPathVerb verb;
            while ((verb = iterator.Next(ends)) != SKPathVerb.Done)
            {
                var count = verb switch { SKPathVerb.Line => 2, SKPathVerb.Quad or SKPathVerb.Conic => 3, SKPathVerb.Cubic => 4, _ => 0 };
                if (count == 0)
                    continue;
                var box = new SKRect(ends[0].X, ends[0].Y, ends[0].X, ends[0].Y);
                for (var i = 1; i < count; i++)
                    box = new SKRect(Math.Min(box.Left, ends[i].X), Math.Min(box.Top, ends[i].Y), Math.Max(box.Right, ends[i].X), Math.Max(box.Bottom, ends[i].Y));
                pieces.Add(box);
            }
        }
        pieces.Sort((x, y) => x.Left.CompareTo(y.Left));
        var crossings = 0;
        for (var i = 0; i < pieces.Count; i++)
        {
            for (var j = i + 1; j < pieces.Count && pieces[j].Left <= pieces[i].Right; j++)
            {
                if (pieces[j].Top <= pieces[i].Bottom && pieces[j].Bottom >= pieces[i].Top && ++crossings > tooManyCrossings)
                    return null;
            }
        }
        return crossings;
    }

    /// <summary>
    /// How much more combining a drawing's many outlines may take: Skia's path ops cost about
    /// the square of the points they get, so adding a thousand dots to each other one by one
    /// takes the better part of a minute though each step is quick.
    /// </summary>
    public sealed class Effort
    {
        private double _left = 5e8; // points squared: a second or a few

        /// <summary>Counts combining the two, and says whether that's now too much - from then on, combine as regions.</summary>
        public bool Spent(SKPath a, SKPath b)
        {
            if (_left > 0)
                _left -= Math.Pow(a.PointCount + b.PointCount, 2);
            return _left <= 0;
        }
    }

    /// <summary>All of <paramref name="paths"/> unioned as regions in one go, however many there are. None is disposed.</summary>
    public static SKPath RegionUnion(IReadOnlyList<SKPath> paths)
    {
        var box = SKRect.Empty;
        foreach (var path in paths.Where(p => !p.IsEmpty))
            box = box.IsEmpty ? path.Bounds : SKRect.Union(box, path.Bounds);
        var scale = RegionCells / Math.Max(Math.Max(box.Width, box.Height), 1e-6f);
        var toCells = SKMatrix.CreateTranslation(-box.Left, -box.Top).PostConcat(SKMatrix.CreateScale(scale, scale));
        using var clip = new SKRegion(new SKRectI(-2, -2, (int)Math.Ceiling(box.Width * scale) + 2, (int)Math.Ceiling(box.Height * scale) + 2));
        using var region = new SKRegion();
        foreach (var path in paths)
        {
            using var cells = Transformed(path, toCells);
            using var one = new SKRegion();
            one.SetPath(cells, clip);
            region.Op(one, SKRegionOperation.Union);
        }
        return Outline(region, toCells);
    }

    /// <summary>The outline of <paramref name="region"/>'s cells back in figure space; an empty region (shapes that barely touch) has none.</summary>
    private static SKPath Outline(SKRegion region, SKMatrix toCells)
    {
        using var boundary = region.IsEmpty ? null : region.GetBoundaryPath();
        return boundary is null ? Empty() : Transformed(boundary, toCells.Invert());
    }

    /// <summary>Cells across the larger side of a <see cref="RegionOp"/> - fine enough that its steps never show.</summary>
    private const float RegionCells = 512;

    /// <summary><paramref name="a"/> and <paramref name="b"/> unioned as rasterised regions (which never fail), traced back into a path.</summary>
    private static SKPath RegionUnion(SKPath a, SKPath b) => RegionOp(a, b, SKRegionOperation.Union, SKRect.Union(a.Bounds, b.Bounds));

    /// <summary>Where <paramref name="a"/> and <paramref name="b"/> overlap, as <see cref="RegionUnion"/> unions them: for when Skia's own intersection comes out wrong. Neither is disposed.</summary>
    public static SKPath RegionIntersect(SKPath a, SKPath b)
    {
        // Only where both are, so a small joint on a large body gets the cells to itself.
        var box = SKRect.Intersect(a.Bounds, b.Bounds);
        return box.IsEmpty ? Empty() : RegionOp(a, b, SKRegionOperation.Intersect, box);
    }

    private static SKPath RegionOp(SKPath a, SKPath b, SKRegionOperation op, SKRect box)
    {
        var scale = RegionCells / Math.Max(Math.Max(box.Width, box.Height), 1e-6f);
        var toCells = SKMatrix.CreateTranslation(-box.Left, -box.Top).PostConcat(SKMatrix.CreateScale(scale, scale));
        using var cellsA = Transformed(a, toCells);
        using var cellsB = Transformed(b, toCells);
        using var clip = new SKRegion(new SKRectI(-2, -2, (int)Math.Ceiling(box.Width * scale) + 2, (int)Math.Ceiling(box.Height * scale) + 2));
        using var region = new SKRegion();
        region.SetPath(cellsA, clip);
        using var other = new SKRegion();
        other.SetPath(cellsB, clip);
        region.Op(other, op);
        return Outline(region, toCells);
    }

    /// <summary>
    /// A new path: <paramref name="a"/> combined with <paramref name="b"/> by <paramref name="op"/> (neither is disposed).
    /// Skia's own path ops go wrong now and then, on thin shapes most of all: they give up, drop what's left, or hand back
    /// the cutting shape itself - which, being a band reaching far past the figure, floods the page.
    /// So a result that can't be right (<see cref="Cuts"/>) is worked out again as regions.
    /// </summary>
    /// <param name="effort">What combining this drawing's outlines may still take, if there may be very many.</param>
    public static SKPath Combine(SKPath a, SKPath b, SKPathOp op, Effort? effort = null)
    {
        if (op is not (SKPathOp.Union or SKPathOp.Intersect or SKPathOp.Difference))
            throw new ArgumentOutOfRangeException(nameof(op), op, "Only unions, intersections and differences are checked.");
        if (op == SKPathOp.Union)
            return effort?.Spent(a, b) == true ? RegionUnion(a, b) : Union(Copy(a), Copy(b));
        if (effort?.Spent(a, b) != true && !Tangled(a, b))
        {
            if (Exactly(a, b, op) is { } cut)
                return cut;
        }
        return op == SKPathOp.Intersect ? RegionIntersect(a, b) : RegionOp(a, b, SKRegionOperation.Difference, a.Bounds);
    }

    /// <summary>Skia's own intersection or difference of the two, or null if it can't be right.</summary>
    public static SKPath? Exactly(SKPath a, SKPath b, SKPathOp op)
    {
        var cut = a.Op(b, op);
        if (cut is not null && Cuts(cut, a, b, op == SKPathOp.Intersect))
            return cut;
        cut?.Dispose();
        return null;
    }

    public static SKPath Transformed(SKPath path, SKMatrix matrix)
    {
        using var builder = new SKPathBuilder();
        builder.FillType = path.FillType;
        builder.AddPath(path, in matrix);
        return builder.Detach();
    }

    /// <summary>A closed curve through the midpoints of <paramref name="points"/>, using each point as a control point - soft corners without extra data.</summary>
    public static SKPath SmoothClosed(IReadOnlyList<Point2D> points)
    {
        using var builder = new SKPathBuilder();
        if (points.Count >= 3)
        {
            SKPoint P(int i) => new((float)points[i % points.Count].X, (float)points[i % points.Count].Y);
            SKPoint Mid(SKPoint a, SKPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

            builder.MoveTo(Mid(P(0), P(1)));
            for (var i = 1; i <= points.Count; i++)
                builder.QuadTo(P(i), Mid(P(i), P(i + 1)));
            builder.Close();
        }
        return builder.Detach();
    }

    /// <summary>Two circles joined by their outer tangents: a limb segment that tapers from one radius to the other.</summary>
    public static SKPath Capsule(BodyCapsule c)
    {
        var (x1, y1, r1) = ((float)c.From.X, (float)c.From.Y, (float)c.FromRadius);
        var (x2, y2, r2) = ((float)c.To.X, (float)c.To.Y, (float)c.ToRadius);
        var dx = x2 - x1;
        var dy = y2 - y1;
        var d = MathF.Sqrt(dx * dx + dy * dy);
        var k = d > 1e-6f ? (r1 - r2) / d : 1;

        var circles = Union(Circle(x1, y1, r1), Circle(x2, y2, r2));
        if (MathF.Abs(k) >= 1)
            return circles; // one circle contains the other

        var (ux, uy) = (dx / d, dy / d);
        var (nx, ny) = (-uy, ux);
        var s = MathF.Sqrt(1 - k * k);
        var (ax, ay) = (k * ux + s * nx, k * uy + s * ny);
        var (bx, by) = (k * ux - s * nx, k * uy - s * ny);
        using var body = new SKPathBuilder();
        body.MoveTo(x1 + r1 * ax, y1 + r1 * ay);
        body.LineTo(x2 + r2 * ax, y2 + r2 * ay);
        body.LineTo(x2 + r2 * bx, y2 + r2 * by);
        body.LineTo(x1 + r1 * bx, y1 + r1 * by);
        body.Close();
        return Union(circles, body.Detach());
    }

    public static SKPath Circle(float x, float y, float r)
    {
        using var builder = new SKPathBuilder();
        builder.AddCircle(x, y, r);
        return builder.Detach();
    }

    public static SKPath Oval(BodyEllipse e)
    {
        using var builder = new SKPathBuilder();
        builder.AddOval(new SKRect(
            (float)(e.Center.X - e.RadiusX), (float)(e.Center.Y - e.RadiusY),
            (float)(e.Center.X + e.RadiusX), (float)(e.Center.Y + e.RadiusY)));
        var oval = builder.Detach();
        if (e.RotationDegrees == 0)
            return oval;
        using (oval)
            return Transformed(oval, SKMatrix.CreateRotationDegrees((float)e.RotationDegrees, (float)e.Center.X, (float)e.Center.Y));
    }

    public static SKPath Polygon(IReadOnlyList<Point2D> points)
    {
        using var builder = new SKPathBuilder();
        if (points.Count >= 3)
        {
            builder.MoveTo((float)points[0].X, (float)points[0].Y);
            for (var i = 1; i < points.Count; i++)
                builder.LineTo((float)points[i].X, (float)points[i].Y);
            builder.Close();
        }
        return builder.Detach();
    }

    /// <summary>Everything a layer's body covers, whatever its colour: its torso outline (smoothed), capsules, ellipses and shapes, as one path.</summary>
    public static SKPath LayerSkin(FigureLayer layer)
    {
        var all = Empty();
        foreach (var (_, path) in LayerFills(layer))
            all = Union(all, path);
        return all;
    }

    /// <summary>
    /// A layer's body split by the colour slot it's filled with, each as one path: first
    /// <see cref="CharacterDefinition.SkinSlot"/> - the torso outline (smoothed), capsules,
    /// ellipses and the shapes left in the skin colour - then every other slot its shapes
    /// use, in the order they first appear (docs/shape-characters.md §6). A generated body
    /// is all skin, so it comes out as one path. Slots that cover nothing are left out; the
    /// caller disposes the paths.
    /// </summary>
    public static List<(string Slot, SKPath Path)> LayerFills(FigureLayer layer)
    {
        var skin = layer.Torso is { Count: >= 3 } torso ? SmoothClosed(torso) : Empty();
        foreach (var capsule in layer.Capsules)
            skin = Union(skin, Capsule(capsule));
        foreach (var ellipse in layer.Ellipses)
            skin = Union(skin, Oval(ellipse));
        var fills = new List<(string Slot, SKPath Path)> { (CharacterDefinition.SkinSlot, skin) };
        foreach (var shape in layer.Shapes ?? [])
        {
            if (shape.Anchors.Count < 2)
                continue;
            var outline = AnchorRingPath.ToSkPath(shape.Anchors);
            var i = fills.FindIndex(f => f.Slot == shape.ColorSlot);
            if (i < 0)
                fills.Add((shape.ColorSlot, outline));
            else
                fills[i] = (shape.ColorSlot, Union(fills[i].Path, outline));
        }
        for (var i = fills.Count - 1; i >= 0; i--)
        {
            if (!fills[i].Path.IsEmpty)
                continue;
            fills[i].Path.Dispose();
            fills.RemoveAt(i);
        }
        return fills;
    }

    /// <summary>The union of the discs <paramref name="seams"/>.</summary>
    public static SKPath Discs(IReadOnlyList<BodyEllipse> seams)
    {
        var all = Empty();
        foreach (var seam in seams)
            all = Union(all, Oval(seam));
        return all;
    }

    public static SKColor ToSk(ColorValue color) =>
        SKColor.TryParse(color.Hex.Length == 9 ? "#" + color.Hex[7..] + color.Hex[1..7] : color.Hex, out var parsed) ? parsed : SKColors.BurlyWood;
}

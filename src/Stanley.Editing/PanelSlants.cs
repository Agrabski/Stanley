using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// A slanted gutter between two <see cref="PanelKind.Slanted"/> halves: <paramref name="First"/> is
/// the half before it (left of a <see cref="BoundaryOrientation.Vertical"/> one, above a
/// horizontal one), <paramref name="Second"/> the half after. The line down the middle of the
/// gutter runs from <see cref="StartPoint"/> to <see cref="EndPoint"/>: for a vertical slant
/// <paramref name="Start"/> is its X at the top (<paramref name="From"/>, a Y) and
/// <paramref name="End"/> its X at the bottom (<paramref name="To"/>); for a horizontal one they
/// are its Y at the left and right (From and To being X). <paramref name="Gap"/> is the gutter's
/// width, measured square to the line.
/// </summary>
public sealed record PanelSlant(PanelId First, PanelId Second, BoundaryOrientation Orientation, double Start, double End, double From, double To, double Gap)
{
    public Point2D StartPoint => Orientation == BoundaryOrientation.Vertical ? new Point2D(Start, From) : new Point2D(From, Start);

    public Point2D EndPoint => Orientation == BoundaryOrientation.Vertical ? new Point2D(End, To) : new Point2D(To, End);
}

/// <summary>Which part of a slanted gutter is dragged: one of its ends, sliding along the edge it's on, or the whole gutter.</summary>
public enum SlantGrip
{
    Start,
    End,
    Whole
}

/// <summary>
/// Diagonal splits (docs/panel-shapes.md): a rectangular panel cut in two along a slanted line,
/// and that line dragged afterwards. Nothing links the two halves in the file - each is its own
/// panel of four corners, and a slant is found again from the geometry (<see cref="Find"/>): two
/// slanted halves whose facing sides run a gutter apart. So a half can be moved, deleted or
/// reshaped on its own like any panel; the slant between them is simply there as long as they
/// still face each other.
/// </summary>
public static class PanelSlants
{
    /// <summary>The shortest a slanted half's top or bottom (or left or right) side may get: it can come close to a triangle, never quite to one.</summary>
    public const double MinSideMm = 5;

    private const double AlignEpsilon = 0.5;
    private const double MaxGapMm = 20;

    /// <summary>How far each end of a new slant sits from the middle: enough to read as slanted, kept shallow on a narrow panel.</summary>
    public static double DefaultLean(Rect2D bounds, BoundaryOrientation orientation) =>
        orientation == BoundaryOrientation.Vertical ? Math.Min(bounds.Width * 0.12, bounds.Height * 0.25) : Math.Min(bounds.Height * 0.12, bounds.Width * 0.25);

    /// <summary>
    /// Divides a rectangular panel in two along a slanted line through its middle, leaving a gutter
    /// <paramref name="gutter"/> wide (measured square to the line) between the halves:
    /// side by side for <see cref="BoundaryOrientation.Vertical"/>, one above the other for
    /// horizontal. Everything else is as <see cref="PanelLayoutEditing.Split"/>: each bubble,
    /// character and element goes to the half its reference point is in and stays where it was on
    /// the page, the first half keeps the id.
    /// </summary>
    public static EditResult<(Panel First, Panel Second)> Split(Panel panel, BoundaryOrientation orientation, double gutter = 0)
    {
        if (panel.Kind != PanelKind.Rectangle)
            return EditResult<(Panel, Panel)>.Failure(T("Only a rectangular panel can be split along a slant - make it a rectangle first (Panel › Shape)."));

        var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
        var vertical = orientation == BoundaryOrientation.Vertical;
        var lean = DefaultLean(bounds, orientation);
        var middle = vertical ? bounds.MidX : bounds.MidY;
        var (from, to) = vertical ? (bounds.Top, bounds.Bottom) : (bounds.Left, bounds.Right);
        // "/" either way: the top end to the right, the right end up.
        var (start, end) = (middle + lean, middle - lean);

        var corners = PanelShapes.Rectangle(bounds).Anchors;
        var halves = Halves(corners, corners, orientation, start, end, from, to, gutter);
        if (!halves.IsValid)
            return EditResult<(Panel, Panel)>.Failure(halves.Error!);
        var (firstShape, secondShape) = halves.Value;
        var firstBox = AnchorRing.BoundingBox(firstShape.Anchors);
        var secondBox = AnchorRing.BoundingBox(secondShape.Anchors);

        // Past the line down the middle of the gutter, at this point's own height (or, for a horizontal slant, its own X).
        bool InSecond(Point2D p)
        {
            var along = vertical ? p.Y : p.X;
            var line = start + (end - start) * (along - from) / (to - from);
            return (vertical ? p.X : p.Y) >= line;
        }

        static Point2D Middle(Rect2D box) => new(box.MidX, box.MidY);
        bool BubbleInSecond(Bubble b) => InSecond(Middle(AnchorRing.BoundingBox(b.Shape.Anchors)));
        bool CharacterInSecond(CharacterInstance c) => InSecond(c.Placement.Ground);
        bool ElementInSecond(PanelElement e) => InSecond(Middle(PanelElements.Bounds(e)));

        var first = panel with
        {
            Kind = PanelKind.Slanted,
            Shape = firstShape,
            CharacterInstances = panel.CharacterInstances.Where(c => !CharacterInSecond(c)).ToList(),
            Bubbles = panel.Bubbles.Where(b => !BubbleInSecond(b)).Select(b => BubbleEditing.KeepInside(b, firstBox)).ToList(),
            Elements = panel.Elements.Where(e => !ElementInSecond(e)).Select(e => ElementEditing.KeepReachable(e, firstBox)).ToList()
        };
        var second = new Panel(
            PanelId.New(),
            secondShape,
            Background: panel.Background is ColorBackground or GradientBackground ? panel.Background : null,
            CharacterInstances: panel.CharacterInstances.Where(CharacterInSecond).ToList(),
            Bubbles: panel.Bubbles.Where(BubbleInSecond).Select(b => BubbleEditing.KeepInside(b, secondBox)).ToList(),
            Elements: panel.Elements.Where(ElementInSecond).Select(e => ElementEditing.KeepReachable(e, secondBox)).ToList(),
            Borderless: panel.Borderless,
            BorderStyle: panel.BorderStyle,
            Kind: PanelKind.Slanted,
            Stack: panel.Stack);
        return EditResult<(Panel, Panel)>.Success((first, second));
    }

    /// <summary>Every slanted gutter on the page: each pair of slanted halves whose facing sides start and end level with each other, no more than a wide gutter apart.</summary>
    public static IReadOnlyList<PanelSlant> Find(IEnumerable<Panel> panels)
    {
        var halves = panels.Where(p => p.Kind == PanelKind.Slanted && p.Shape.Anchors.Count == 4).ToList();
        var found = new List<PanelSlant>();
        foreach (var a in halves)
        {
            foreach (var b in halves)
            {
                if (a.Id.Equals(b.Id))
                    continue;
                var (p, q) = (a.Shape.Anchors, b.Shape.Anchors);
                // Side by side: a's right side (top right, bottom right) faces b's left (top left, bottom left).
                if (Facing(p[1].Point.Y, q[0].Point.Y, p[2].Point.Y, q[3].Point.Y, p[1].Point.X, q[0].Point.X, p[2].Point.X, q[3].Point.X) is { } beside)
                    found.Add(new PanelSlant(a.Id, b.Id, BoundaryOrientation.Vertical, beside.Start, beside.End, beside.From, beside.To, beside.Gap));
                // One above the other: a's bottom (bottom left, bottom right) faces b's top (top left, top right).
                else if (Facing(p[3].Point.X, q[0].Point.X, p[2].Point.X, q[1].Point.X, p[3].Point.Y, q[0].Point.Y, p[2].Point.Y, q[1].Point.Y) is { } stacked)
                    found.Add(new PanelSlant(a.Id, b.Id, BoundaryOrientation.Horizontal, stacked.Start, stacked.End, stacked.From, stacked.To, stacked.Gap));
            }
        }
        return found;
    }

    /// <summary>The slanted gutters <paramref name="panel"/> is one half of.</summary>
    public static IReadOnlyList<PanelSlant> Of(IEnumerable<Panel> panels, PanelId panel) =>
        Find(panels).Where(s => s.First.Equals(panel) || s.Second.Equals(panel)).ToList();

    /// <summary>
    /// Two facing sides, each given by where its ends are along the slant (<c>From</c>/<c>To</c>:
    /// level with each other, or they don't face) and across it (the before half's, then the after
    /// half's: a gutter's width apart, or thereabouts).
    /// </summary>
    private static (double Start, double End, double From, double To, double Gap)? Facing(
        double beforeFrom, double afterFrom, double beforeTo, double afterTo, double beforeStart, double afterStart, double beforeEnd, double afterEnd)
    {
        static bool IsGap(double d) => d is >= -AlignEpsilon and <= MaxGapMm;
        if (Math.Abs(beforeFrom - afterFrom) > AlignEpsilon || Math.Abs(beforeTo - afterTo) > AlignEpsilon || !IsGap(afterStart - beforeStart) || !IsGap(afterEnd - beforeEnd))
            return null;
        var (from, to) = ((beforeFrom + afterFrom) / 2, (beforeTo + afterTo) / 2);
        if (to - from < 1)
            return null;
        var (start, end) = ((beforeStart + afterStart) / 2, (beforeEnd + afterEnd) / 2);
        var across = Math.Max(0, ((afterStart - beforeStart) + (afterEnd - beforeEnd)) / 2);
        // The halves sit `across` apart along the edge the slant ends on; square to the slant that's narrower.
        return (start, end, from, to, across * (to - from) / Math.Sqrt((to - from) * (to - from) + (end - start) * (end - start)));
    }

    /// <summary>The slanted gutter under <paramref name="point"/>, within <paramref name="tolerance"/> of the gap itself.</summary>
    public static PanelSlant? FindAt(IEnumerable<Panel> panels, Point2D point, double tolerance)
    {
        PanelSlant? best = null;
        var bestDistance = double.MaxValue;
        foreach (var slant in Find(panels))
        {
            var distance = DistanceToSegment(point, slant.StartPoint, slant.EndPoint);
            if (distance <= slant.Gap / 2 + tolerance && distance < bestDistance)
                (best, bestDistance) = (slant, distance);
        }
        return best;
    }

    private static double DistanceToSegment(Point2D p, Point2D a, Point2D b)
    {
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = dx * dx + dy * dy;
        var t = length < 1e-12 ? 0 : Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / length, 0, 1);
        return Math.Sqrt(Math.Pow(p.X - (a.X + dx * t), 2) + Math.Pow(p.Y - (a.Y + dy * t), 2));
    }

    /// <summary>
    /// Puts the slant's ends at <paramref name="start"/> and <paramref name="end"/> (as
    /// <see cref="PanelSlant.Start"/> and <see cref="PanelSlant.End"/>), both halves' facing
    /// corners moving to keep the gutter its width. Nothing in either half moves - like a split,
    /// and unlike a resize, this only changes which half shows what - beyond bubbles being kept
    /// inside their half's box. Fails rather than let a half get too narrow.
    /// </summary>
    public static EditResult<IReadOnlyDictionary<PanelId, Panel>> Move(IReadOnlyDictionary<PanelId, Panel> panels, PanelSlant slant, double start, double end)
    {
        if (!panels.TryGetValue(slant.First, out var first) || !panels.TryGetValue(slant.Second, out var second)
            || first.Shape.Anchors.Count != 4 || second.Shape.Anchors.Count != 4)
            return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Failure(T("That slant is gone."));

        var halves = Halves(first.Shape.Anchors, second.Shape.Anchors, slant.Orientation, start, end, slant.From, slant.To, slant.Gap);
        if (!halves.IsValid)
            return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Failure(halves.Error!);

        static Panel With(Panel panel, PanelShape shape)
        {
            var box = AnchorRing.BoundingBox(shape.Anchors);
            return panel with
            {
                Shape = shape,
                Bubbles = panel.Bubbles.Select(b => BubbleEditing.KeepInside(b, box)).ToList(),
                Elements = panel.Elements.Select(e => ElementEditing.KeepReachable(e, box)).ToList()
            };
        }

        return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Success(new Dictionary<PanelId, Panel>(panels)
        {
            [first.Id] = With(first, halves.Value.First),
            [second.Id] = With(second, halves.Value.Second)
        });
    }

    /// <summary>
    /// The two halves' outlines with the slant between them from <paramref name="start"/> to
    /// <paramref name="end"/>: <paramref name="before"/> and <paramref name="after"/> are their
    /// corners now (top left, top right, bottom right, bottom left), of which only the facing ones
    /// move - along the edge they're on, never off it.
    /// </summary>
    private static EditResult<(PanelShape First, PanelShape Second)> Halves(
        IReadOnlyList<ShapeAnchor> before, IReadOnlyList<ShapeAnchor> after, BoundaryOrientation orientation, double start, double end, double from, double to, double gap)
    {
        var length = to - from;
        // Half the gutter, measured along the edge the slant ends on: wider than half its width the more it leans.
        var half = gap / 2 * Math.Sqrt(length * length + (end - start) * (end - start)) / length;

        Point2D[] first, second;
        double firstStartSide, firstEndSide, secondStartSide, secondEndSide;
        if (orientation == BoundaryOrientation.Vertical)
        {
            first = [before[0].Point, new(start - half, before[1].Point.Y), new(end - half, before[2].Point.Y), before[3].Point];
            second = [new(start + half, after[0].Point.Y), after[1].Point, after[2].Point, new(end + half, after[3].Point.Y)];
            (firstStartSide, firstEndSide) = (first[1].X - first[0].X, first[2].X - first[3].X);
            (secondStartSide, secondEndSide) = (second[1].X - second[0].X, second[2].X - second[3].X);
        }
        else
        {
            first = [before[0].Point, before[1].Point, new(before[2].Point.X, end - half), new(before[3].Point.X, start - half)];
            second = [new(after[0].Point.X, start + half), new(after[1].Point.X, end + half), after[2].Point, after[3].Point];
            (firstStartSide, firstEndSide) = (first[3].Y - first[0].Y, first[2].Y - first[1].Y);
            (secondStartSide, secondEndSide) = (second[3].Y - second[0].Y, second[2].Y - second[1].Y);
        }

        const double tooSmall = 1e-9;
        if (Math.Min(Math.Min(firstStartSide, firstEndSide), Math.Min(secondStartSide, secondEndSide)) < MinSideMm - tooSmall)
            return EditResult<(PanelShape, PanelShape)>.Failure(T("A slant can't cut a panel's side shorter than that."));

        var shapes = (First: Shape(first), Second: Shape(second));
        foreach (var shape in new[] { shapes.First, shapes.Second })
        {
            var box = AnchorRing.BoundingBox(shape.Anchors);
            if (box.Width < PanelLayoutEditing.MinPanelSizeMm - tooSmall || box.Height < PanelLayoutEditing.MinPanelSizeMm - tooSmall)
                return EditResult<(PanelShape, PanelShape)>.Failure(T("That would leave a panel under {0}x{0}mm.", PanelLayoutEditing.MinPanelSizeMm));
        }
        return EditResult<(PanelShape, PanelShape)>.Success(shapes);

        static PanelShape Shape(Point2D[] corners) => new(corners.Select(AnchorRing.Corner).ToList());
    }
}

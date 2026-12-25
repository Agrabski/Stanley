using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors;

/// <summary>
/// Where a panel that isn't a rectangle can be pressed (docs/panel-shapes.md): inside its outline
/// rather than its box - two slanted halves' boxes overlap, and the corner of an ellipse's box
/// isn't in it - and by which corners. Shared by the page canvas's hit testing and the handles
/// it draws, so what shows is what can be grabbed.
/// </summary>
public static class PanelShapeHits
{
    /// <summary>Whether the panel's outline, not its box, says what's inside it. A rectangle's are the same; a thought cloud keeps being picked by its box, as it always was.</summary>
    public static bool IsShaped(Panel panel) => panel.Kind is not (PanelKind.Rectangle or PanelKind.Cloud);

    /// <summary>Whether <paramref name="p"/> is in the panel: inside its outline, where what's in it shows.</summary>
    public static bool Contains(Panel panel, Point2D p)
    {
        var box = AnchorRing.BoundingBox(panel.Shape.Anchors);
        if (p.X < box.Left || p.X > box.Right || p.Y < box.Top || p.Y > box.Bottom)
            return false;
        if (!IsShaped(panel))
            return true;
        using var path = PanelRenderer.ToSkPath(panel.Shape);
        return path.Contains((float)p.X, (float)p.Y);
    }

    /// <summary>
    /// Which edges of its box a press on a shaped panel's border resizes, where the border runs
    /// inside the box rather than along it: within <paramref name="band"/> of the outline, the
    /// edges of the third of the box the press is in (the lower right of an ellipse drags its
    /// right and bottom edges, a slanted side the edge it's nearest) - none further in.
    /// </summary>
    public static RectEdges BorderEdges(Panel panel, Point2D p, double band)
    {
        if (ShapePointEditing.Nearest(PanelShapeEditing.Outline(panel), p) is not { } spot || spot.Distance > band)
            return RectEdges.None;
        var box = AnchorRing.BoundingBox(panel.Shape.Anchors);
        var edges = RectEdges.None;
        if (p.X < box.Left + box.Width / 3) edges |= RectEdges.Left;
        if (p.X > box.Right - box.Width / 3) edges |= RectEdges.Right;
        if (p.Y < box.Top + box.Height / 3) edges |= RectEdges.Top;
        if (p.Y > box.Bottom - box.Height / 3) edges |= RectEdges.Bottom;
        return edges;
    }

    /// <summary>How far <paramref name="p"/> is from the panel's outline.</summary>
    public static double DistanceToBorder(Panel panel, Point2D p) =>
        ShapePointEditing.Nearest(PanelShapeEditing.Outline(panel), p) is { } spot ? spot.Distance : double.MaxValue;

    /// <summary>
    /// The corners of its box a panel is resized by. All four, except for a slanted half: there
    /// only the corners that are corners of the panel itself, and not the ends of a slant it
    /// shares - those are dragged by the slant's own dots, both halves together.
    /// </summary>
    public static IReadOnlyList<(Point2D Point, RectEdges Edges)> CornerHandles(IEnumerable<Panel> panels, Panel panel)
    {
        var box = AnchorRing.BoundingBox(panel.Shape.Anchors);
        (Point2D Point, RectEdges Edges)[] corners =
        [
            (new(box.Left, box.Top), RectEdges.Left | RectEdges.Top),
            (new(box.Right, box.Top), RectEdges.Right | RectEdges.Top),
            (new(box.Right, box.Bottom), RectEdges.Right | RectEdges.Bottom),
            (new(box.Left, box.Bottom), RectEdges.Left | RectEdges.Bottom)
        ];
        if (panel.Kind != PanelKind.Slanted || panel.Shape.Anchors.Count != 4)
            return corners;

        var shared = new HashSet<int>();
        foreach (var slant in PanelSlants.Of(panels, panel.Id))
        {
            var first = slant.First.Equals(panel.Id);
            // The facing corners, in the half's own order: top left, top right, bottom right, bottom left.
            foreach (var index in slant.Orientation == BoundaryOrientation.Vertical ? (first ? [1, 2] : [0, 3]) : first ? [3, 2] : new[] { 0, 1 })
                shared.Add(index);
        }
        return corners.Where((corner, index) => !shared.Contains(index) && Same(panel.Shape.Anchors[index].Point, corner.Point)).ToList();

        static bool Same(Point2D a, Point2D b) => Math.Abs(a.X - b.X) < 1e-6 && Math.Abs(a.Y - b.Y) < 1e-6;
    }
}

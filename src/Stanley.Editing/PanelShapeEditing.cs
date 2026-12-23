using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Panels that aren't rectangles (docs/panel-shapes.md): a shape picked from a small gallery
/// (<see cref="SetKind"/>), or an outline edited point by point with the same operations a drawn
/// shape's points have (<see cref="EditOutline"/> over <see cref="ShapePointEditing"/>). Either way
/// the panel stays in the page's grid by its box - the box of its outline's points - so moving,
/// resizing, gutters, snapping and re-tiling all carry on as for a rectangle
/// (<see cref="Resized"/> says what its outline does then). Slanted halves are
/// <see cref="PanelSlants"/>'; thought clouds keep their own shape.
/// </summary>
public static class PanelShapeEditing
{
    /// <summary>The shapes Panel › Shape offers, in the gallery's order; Rectangle first, which brings any panel back to the usual box.</summary>
    public static IReadOnlyList<PanelKind> Gallery { get; } =
        [PanelKind.Rectangle, PanelKind.Rounded, PanelKind.Ellipse, PanelKind.Diamond, PanelKind.Hexagon, PanelKind.Burst];

    /// <summary>What the gallery and the Layers pane call a panel of <paramref name="kind"/>.</summary>
    public static string Name(PanelKind kind) => kind switch
    {
        PanelKind.Rectangle => T("Rectangle"),
        PanelKind.Cloud => T("Thought cloud"),
        PanelKind.Rounded => T("Rounded"),
        PanelKind.Ellipse => T("Ellipse"),
        PanelKind.Diamond => T("Diamond"),
        PanelKind.Hexagon => T("Hexagon"),
        PanelKind.Burst => T("Burst"),
        PanelKind.Slanted => T("Slanted"),
        _ => T("Your own outline")
    };

    /// <summary>
    /// A panel's outline once its box has gone from <paramref name="from"/> to <paramref name="to"/>:
    /// a gallery shape (and a cloud) is made again at the new box rather than stretched, a slanted
    /// half keeps its slant where it is on the page (<see cref="PanelShapes.Slanted"/>), and a
    /// hand-edited outline is stretched to fit - carried along exactly when the box only moved.
    /// </summary>
    public static PanelShape Resized(Panel panel, Rect2D from, Rect2D to) => panel.Kind switch
    {
        PanelKind.Slanted => PanelShapes.Slanted(panel.Shape, from, to),
        PanelKind.Custom => new PanelShape(Stretched(panel.Shape.Anchors, from, to)),
        var kind => PanelShapes.For(kind, to) ?? PanelShapes.Rectangle(to)
    };

    private static IReadOnlyList<ShapeAnchor> Stretched(IReadOnlyList<ShapeAnchor> anchors, Rect2D from, Rect2D to)
    {
        if (Math.Abs(from.Width - to.Width) > 1e-9 || Math.Abs(from.Height - to.Height) > 1e-9)
            return AnchorRing.Rescale(anchors, from, to);
        var (dx, dy) = (to.Left - from.Left, to.Top - from.Top);
        Point2D Moved(Point2D p) => new(p.X + dx, p.Y + dy);
        return anchors.Select(a => a with { Point = Moved(a.Point), InHandle = Moved(a.InHandle), OutHandle = Moved(a.OutHandle) }).ToList();
    }

    /// <summary>
    /// Panel › Shape: makes the panel one of the <see cref="Gallery"/>'s shapes, filling the box it
    /// has now. What's in it stays where it is - only the outline that clips it changes. A slanted
    /// half becomes the shape at the biggest upright box inside it (its contents fitted into that,
    /// <see cref="PanelLayoutEditing.Resize"/>), so it never spreads over the half across the slant.
    /// </summary>
    public static EditResult<Panel> SetKind(Panel panel, PanelKind kind, Rect2D pageBounds)
    {
        if (panel.Kind == PanelKind.Cloud)
            return EditResult<Panel>.Failure(T("A thought cloud keeps its shape."));
        if (!Gallery.Contains(kind))
            return EditResult<Panel>.Failure(T("That isn't a shape a panel can be given."));

        if (panel.Kind == PanelKind.Slanted && panel.Shape.Anchors.Count == 4)
        {
            var inside = Inside(panel.Shape.Anchors);
            var box = AnchorRing.BoundingBox(panel.Shape.Anchors);
            if (inside.Width < PanelLayoutEditing.MinPanelSizeMm || inside.Height < PanelLayoutEditing.MinPanelSizeMm)
                inside = box;
            return PanelLayoutEditing.Resize(panel with { Kind = kind, Shape = PanelShapes.Rectangle(box) }, inside, pageBounds);
        }

        var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
        return EditResult<Panel>.Success(panel with { Kind = kind, Shape = PanelShapes.For(kind, bounds)! });
    }

    /// <summary>The biggest upright box inside a slanted half's four corners (top left, top right, bottom right, bottom left).</summary>
    private static Rect2D Inside(IReadOnlyList<ShapeAnchor> corners) => Rect2D.FromEdges(
        Math.Max(corners[0].Point.X, corners[3].Point.X),
        Math.Max(corners[0].Point.Y, corners[1].Point.Y),
        Math.Min(corners[1].Point.X, corners[2].Point.X),
        Math.Min(corners[3].Point.Y, corners[2].Point.Y));

    /// <summary>A re-tile gives every panel a cell of its own: a slanted half is straightened into its cell rather than keeping a slant with nothing across it. Other shapes are kept.</summary>
    public static Panel Straightened(Panel panel) =>
        panel.Kind == PanelKind.Slanted
            ? panel with { Kind = PanelKind.Rectangle, Shape = PanelShapes.Rectangle(AnchorRing.BoundingBox(panel.Shape.Anchors)) }
            : panel;

    /// <summary>Whether a panel's outline can be edited point by point: any but a thought cloud's, which is made of its scallops.</summary>
    public static bool CanEditOutline(Panel panel) => panel.Kind != PanelKind.Cloud;

    /// <summary>The panel's outline as a closed shape, for <see cref="ShapePointEditing"/> to work on (and the canvas to show the points of).</summary>
    public static ShapeElement Outline(Panel panel) =>
        new(default, ElementLayer.Background, panel.Shape.Anchors, Closed: true, new ShapeStyle(null, null, 0));

    /// <summary>
    /// One point edit on the panel's outline (Panel › Edit Outline): <paramref name="edit"/> is any
    /// of <see cref="ShapePointEditing"/>'s operations. The outline stays closed, at least
    /// <see cref="PanelLayoutEditing.MinPanelSizeMm"/> each way and on the page; what's in the panel
    /// stays where it is. Once its outline has really changed the panel is
    /// <see cref="PanelKind.Custom"/> - a resize stretches the outline from then on instead of
    /// making a rectangle (or a slant) of it again.
    /// </summary>
    public static EditResult<Panel> EditOutline(Panel panel, Func<ShapeElement, EditResult<ShapeElement>> edit, Rect2D pageBounds)
    {
        if (!CanEditOutline(panel))
            return EditResult<Panel>.Failure(T("A thought cloud keeps its shape."));

        var edited = edit(Outline(panel));
        if (!edited.IsValid)
            return EditResult<Panel>.Failure(edited.Error!);
        if (!edited.Value.Closed || edited.Value.Anchors.Count < ShapePointEditing.MinPoints(closed: true))
            return EditResult<Panel>.Failure(T("A panel's outline is a closed shape of at least three points."));
        if (edited.Value.Anchors.SequenceEqual(panel.Shape.Anchors))
            return EditResult<Panel>.Success(panel);

        var box = AnchorRing.BoundingBox(edited.Value.Anchors);
        if (box.Width < PanelLayoutEditing.MinPanelSizeMm - 1e-9 || box.Height < PanelLayoutEditing.MinPanelSizeMm - 1e-9)
            return EditResult<Panel>.Failure(T("A panel must be at least {0}x{0}mm.", PanelLayoutEditing.MinPanelSizeMm));
        const double epsilon = 0.01;
        if (box.Left < pageBounds.Left - epsilon || box.Top < pageBounds.Top - epsilon || box.Right > pageBounds.Right + epsilon || box.Bottom > pageBounds.Bottom + epsilon)
            return EditResult<Panel>.Failure(T("A panel can't extend past the page."));

        return EditResult<Panel>.Success(panel with { Kind = PanelKind.Custom, Shape = new PanelShape(edited.Value.Anchors) });
    }
}

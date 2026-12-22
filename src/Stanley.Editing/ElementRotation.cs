using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing;

/// <summary>
/// Turning panel elements (issue #138, docs/rotation.md). An element's geometry is always kept
/// unturned, with <see cref="PanelElement.Rotation"/> about the middle of its box on top - so a
/// turned text still wraps in an upright box, and straightening gives back exactly what was
/// drawn. Pure functions, like <see cref="ElementEditing"/>.
/// </summary>
public static class ElementRotation
{
    /// <summary>Everything turns but speed lines, which radiate every way from a point already.</summary>
    public static bool CanRotate(PanelElement element) => element is not SpeedLinesElement;

    /// <summary>The element turned to <paramref name="degrees"/> clockwise from upright, about its middle.</summary>
    public static PanelElement SetRotation(PanelElement element, double degrees)
    {
        var rotation = RotatedRect.Normalize(degrees);
        return !CanRotate(element) || rotation == element.Rotation ? element : element with { Rotation = rotation };
    }

    /// <summary>
    /// An element turns about the middle of its box, so changing the box would swing the whole
    /// thing: this slides <paramref name="after"/> so that whatever stayed put in its unturned
    /// frame stays put on the page - the corner opposite the one being dragged, the first line of
    /// a text growing downwards.
    /// </summary>
    public static T KeepAnchored<T>(PanelElement before, T after) where T : PanelElement
    {
        if (before.Rotation == 0)
            return after;
        var (was, now) = (PanelElements.Frame(before).Centre, PanelElements.Frame(after).Centre);
        var swung = RotatedRect.Rotate(now, was, before.Rotation);
        var (dx, dy) = (swung.X - now.X, swung.Y - now.Y);
        return dx == 0 && dy == 0 ? after : (T)ElementEditing.Move(after, dx, dy);
    }

    /// <summary>The shape with its turn worked into its points - what's on the page, with nothing turned - for editing the points where they're seen. <see cref="FromBaked"/> takes it back.</summary>
    public static ShapeElement Baked(ShapeElement shape) => shape.Rotation == 0
        ? shape
        : shape with { Anchors = Turned(shape.Anchors, PanelElements.Frame(shape).Centre, shape.Rotation), Rotation = 0 };

    /// <summary>A shape drawn as <paramref name="baked"/> is, but turned to <paramref name="rotation"/>: points straightened by as much, so it looks the same.</summary>
    public static ShapeElement FromBaked(ShapeElement baked, double rotation)
    {
        if (rotation == 0)
            return baked;
        var straight = baked with { Anchors = Turned(baked.Anchors, default, -rotation), Rotation = rotation };
        var centre = PanelElements.Frame(straight).Centre;
        var on = RotatedRect.Rotate(centre, default, rotation);
        return (ShapeElement)ElementEditing.Move(straight, on.X - centre.X, on.Y - centre.Y);
    }

    /// <summary>A group with its own turn handed down to its children, each turned as much and swung round the group's middle: it looks the same, and taken apart its pieces stay where they are.</summary>
    public static GroupElement HandedDown(GroupElement group)
    {
        if (group.Rotation == 0)
            return group;
        var middle = PanelElements.Frame(group).Centre;
        return group with
        {
            Rotation = 0,
            Children = group.Children.Select(child =>
            {
                var from = PanelElements.Frame(child).Centre;
                var to = RotatedRect.Rotate(from, middle, group.Rotation);
                return SetRotation(ElementEditing.Move(child, to.X - from.X, to.Y - from.Y), child.Rotation + group.Rotation);
            }).ToList()
        };
    }

    private static IReadOnlyList<ShapeAnchor> Turned(IReadOnlyList<ShapeAnchor> anchors, Point2D centre, double degrees) => anchors
        .Select(a => a with
        {
            Point = RotatedRect.Rotate(a.Point, centre, degrees),
            InHandle = RotatedRect.Rotate(a.InHandle, centre, degrees),
            OutHandle = RotatedRect.Rotate(a.OutHandle, centre, degrees)
        })
        .ToList();
}

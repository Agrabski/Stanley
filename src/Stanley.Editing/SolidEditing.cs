using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>Placing and changing shapes that look solid (<see cref="SolidElement"/>, docs/solid-shapes.md): pure functions, like <see cref="ShapeEditing"/>.</summary>
public static class SolidEditing
{
    public static EditResult<SolidElement> Create(Rect2D bounds, SolidKind kind, SolidView view, ShapeStyle style, ElementLayer layer) =>
        TooSmall(bounds) ?? EditResult<SolidElement>.Success(new SolidElement(ElementId.New(), layer, bounds, kind, view, style));

    public static SolidElement Move(SolidElement solid, double dx, double dy) =>
        solid with { Bounds = solid.Bounds with { X = solid.Bounds.X + dx, Y = solid.Bounds.Y + dy } };

    public static EditResult<SolidElement> Resize(SolidElement solid, Rect2D bounds) =>
        TooSmall(bounds) ?? EditResult<SolidElement>.Success(solid with { Bounds = bounds });

    public static EditResult<SolidElement> SetStyle(SolidElement solid, ShapeStyle style) =>
        style.StrokeWidthMm is < 0 or > ShapeEditing.MaxStrokeWidthMm
            ? EditResult<SolidElement>.Failure(T("A line can be at most {0}mm thick.", ShapeEditing.MaxStrokeWidthMm))
            : EditResult<SolidElement>.Success(solid with { Style = style });

    /// <summary>
    /// The solid taken down to the ordinary shapes it's drawn with, welded into a group that looks
    /// exactly the same: every point and every face's colour can then be changed by hand, once it's
    /// ungrouped. The group takes the solid's place altogether - its id, so a panel stacked by hand
    /// (<see cref="Panel.Stack"/>) needs no change, its turn and its link.
    /// </summary>
    public static GroupElement ToShapes(SolidElement solid) =>
        new(solid.Id, solid.Layer, SolidElements.Shapes(solid)) { Rotation = solid.Rotation, Link = solid.Link };

    private static EditResult<SolidElement>? TooSmall(Rect2D bounds) =>
        bounds.Width < ShapeEditing.MinSizeMm || bounds.Height < ShapeEditing.MinSizeMm
            ? EditResult<SolidElement>.Failure(T("A shape must be at least {0}x{0}mm.", ShapeEditing.MinSizeMm))
            : null;
}

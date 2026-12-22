using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>3D shapes through what every panel element can do, and taken down to ordinary shapes.</summary>
public class SolidEditingTests
{
    private static readonly ShapeStyle Blue = new(ColorValue.FromHex("#1c1c1c"), ColorValue.FromHex("#4a90d9"), 0.7);

    private static SolidElement Solid(ShapeStyle? style = null) =>
        SolidEditing.Create(new Rect2D(20, 20, 30, 30), SolidKind.Box, SolidView.AboveRight, style ?? Blue, ElementLayer.Foreground).Value;

    [Fact]
    public void It_moves_resizes_and_scales_as_its_box()
    {
        var solid = Solid();

        Assert.Equal(new Rect2D(25, 17, 30, 30), PanelElements.Bounds(ElementEditing.Move(solid, 5, -3)));
        var resized = ElementEditing.Resize(solid, new Rect2D(10, 10, 60, 20));
        Assert.Equal(solid with { Bounds = new Rect2D(10, 10, 60, 20) }, resized.Value);
        Assert.False(ElementEditing.Resize(solid, new Rect2D(10, 10, 60, 0.2)).IsValid);
        Assert.False(SolidEditing.SetStyle(solid, Blue with { StrokeWidthMm = 99 }).IsValid);

        var scale = PanelContentScale.Between(new Rect2D(0, 0, 100, 100), new Rect2D(0, 0, 50, 50));
        Assert.Equal(15, PanelElements.Bounds(ElementEditing.Scale(solid, scale)).Width, 1e-9);
    }

    [Fact]
    public void Converted_it_is_a_group_of_shapes_in_the_same_place_on_the_page_and_in_the_stack()
    {
        var solid = Solid() with { Rotation = 30, Link = GroupLinkId.New() };

        var group = SolidEditing.ToShapes(solid);

        Assert.Equal(solid.Id, group.Id);
        Assert.Equal((solid.Layer, solid.Rotation, solid.Link), (group.Layer, group.Rotation, group.Link));
        Assert.All(group.Children, c => Assert.Equal(solid.Layer, Assert.IsType<ShapeElement>(c).Layer));
        Assert.Equal(group.Children.Count, group.Children.Select(c => c.Id).Distinct().Count());
        var (was, now) = (PanelElements.Bounds(solid), PanelElements.Bounds(group));
        Assert.Equal((was.X, was.Y, was.Width, was.Height), (Math.Round(now.X, 6), Math.Round(now.Y, 6), Math.Round(now.Width, 6), Math.Round(now.Height, 6)));
        // The silhouette in the fill's own colour, its top and side, then the lines: the outline and three edges.
        Assert.Equal(3 + 4, group.Children.Count);
        Assert.Equal(Blue.Fill, ((ShapeElement)group.Children[0]).Style.Fill);
        Assert.Equal(3, group.Children.OfType<ShapeElement>().Count(s => !s.Closed));
    }

    [Fact]
    public void Unfilled_it_is_only_its_lines()
    {
        var parts = SolidElements.Shapes(Solid(Blue with { Fill = null }));

        Assert.Equal(4, parts.Count);
        Assert.All(parts, p => Assert.Null(p.Style.Fill));
    }
}

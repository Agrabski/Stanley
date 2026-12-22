using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Tests;

/// <summary>Panels that aren't rectangles (docs/panel-shapes.md): the outlines made from a box, and how they're written.</summary>
public class PanelShapesTests
{
    private static readonly Rect2D Bounds = new(12.5, 20, 83, 47.25);

    public static TheoryData<PanelKind> Generated => [PanelKind.Rectangle, PanelKind.Cloud, PanelKind.Rounded, PanelKind.Ellipse, PanelKind.Diamond, PanelKind.Hexagon, PanelKind.Burst];

    [Theory]
    [MemberData(nameof(Generated))]
    public void Every_shape_made_from_a_box_has_exactly_that_box(PanelKind kind)
    {
        var shape = PanelShapes.For(kind, Bounds);

        Assert.NotNull(shape);
        // Exactly: a panel's size is read back from this box at every move, so any shortfall would shrink it a little each time.
        Assert.Equal(Bounds, AnchorRing.BoundingBox(shape.Anchors));
        Assert.True(PanelShapes.IsGenerated(kind));
    }

    [Theory]
    [MemberData(nameof(Generated))]
    public void A_shape_made_again_at_the_same_box_is_the_same(PanelKind kind) =>
        Assert.Equivalent(PanelShapes.For(kind, Bounds), PanelShapes.For(kind, Bounds), strict: true);

    [Fact]
    public void A_slant_and_a_hand_edited_outline_are_not_made_from_a_box()
    {
        Assert.Null(PanelShapes.For(PanelKind.Slanted, Bounds));
        Assert.Null(PanelShapes.For(PanelKind.Custom, Bounds));
        Assert.False(PanelShapes.IsGenerated(PanelKind.Slanted));
        Assert.False(PanelShapes.IsGenerated(PanelKind.Custom));
    }

    [Fact]
    public void A_rounded_panels_curves_never_leave_its_box()
    {
        var shape = PanelShapes.Rounded(Bounds);

        Assert.Equal(8, shape.Anchors.Count);
        Assert.Equal(Bounds, AnchorRing.CurveBounds(shape.Anchors));
    }

    [Fact]
    public void A_big_rounded_panels_corners_stop_growing()
    {
        var shape = PanelShapes.Rounded(new Rect2D(0, 0, 400, 300));

        Assert.Equal(PanelShapes.MaxCornerRadiusMm, shape.Anchors[0].Point.X, 6);
    }

    // The left half of a panel split along a slant: top left, top right, bottom right, bottom left.
    private static PanelShape Half() => new(
    [
        AnchorRing.Corner(new Point2D(10, 10)), AnchorRing.Corner(new Point2D(60, 10)),
        AnchorRing.Corner(new Point2D(40, 90)), AnchorRing.Corner(new Point2D(10, 90))
    ]);

    private static Point2D[] Points(PanelShape shape) => shape.Anchors.Select(a => a.Point).ToArray();

    [Fact]
    public void Moving_a_slanted_half_carries_every_corner_along()
    {
        var moved = PanelShapes.Slanted(Half(), new Rect2D(10, 10, 50, 80), new Rect2D(15, 30, 50, 80));

        Assert.Equal([new(15, 30), new(65, 30), new(45, 110), new(15, 110)], Points(moved));
    }

    [Fact]
    public void Dragging_a_slanted_halfs_far_side_leaves_the_slant_where_it_is()
    {
        var resized = PanelShapes.Slanted(Half(), new Rect2D(10, 10, 50, 80), Rect2D.FromEdges(25, 10, 60, 90));

        Assert.Equal([new(25, 10), new(60, 10), new(40, 90), new(25, 90)], Points(resized));
    }

    [Fact]
    public void Dragging_the_edge_a_slant_ends_on_takes_its_end_along_and_nothing_else()
    {
        var resized = PanelShapes.Slanted(Half(), new Rect2D(10, 10, 50, 80), Rect2D.FromEdges(10, 2, 60, 90));

        Assert.Equal([new(10, 2), new(60, 2), new(40, 90), new(10, 90)], Points(resized));
    }

    [Fact]
    public void An_edge_dragged_past_a_slants_other_end_pushes_it_along()
    {
        // The box's right edge is the slant's top end (60); dragged in past its bottom end (40), both end up on it.
        var resized = PanelShapes.Slanted(Half(), new Rect2D(10, 10, 50, 80), Rect2D.FromEdges(10, 10, 35, 90));

        Assert.Equal([new(10, 10), new(35, 10), new(35, 90), new(10, 90)], Points(resized));
        Assert.Equal(Rect2D.FromEdges(10, 10, 35, 90), AnchorRing.BoundingBox(resized.Anchors));
    }

    [Fact]
    public void A_slanted_half_given_a_whole_new_box_is_stretched_to_it()
    {
        var resized = PanelShapes.Slanted(Half(), new Rect2D(10, 10, 50, 80), new Rect2D(100, 100, 100, 40));

        Assert.Equal([new(100, 100), new(200, 100), new(160, 140), new(100, 140)], Points(resized));
    }

    // ---------------------------------------------------------------- the file

    private static Panel PanelOf(PanelKind kind) =>
        new(PanelId.New(), PanelShapes.For(kind, Bounds) ?? Half(), null, [], [], Kind: kind);

    [Fact]
    public void A_rectangular_panel_is_written_exactly_as_before()
    {
        var json = ProjectJson.Serialize(PanelOf(PanelKind.Rectangle));

        Assert.DoesNotContain("kind", json, StringComparison.Ordinal);
        Assert.Equal(4, ProjectJson.Deserialize<Panel>(json).Shape.Anchors.Count);
    }

    [Theory]
    [InlineData(PanelKind.Rounded, "rounded")]
    [InlineData(PanelKind.Ellipse, "ellipse")]
    [InlineData(PanelKind.Diamond, "diamond")]
    [InlineData(PanelKind.Hexagon, "hexagon")]
    [InlineData(PanelKind.Burst, "burst")]
    [InlineData(PanelKind.Slanted, "slanted")]
    [InlineData(PanelKind.Custom, "custom")]
    public void Any_other_shape_says_what_it_is_and_reads_back_the_same(PanelKind kind, string written)
    {
        var panel = PanelOf(kind);

        var json = ProjectJson.Serialize(panel);

        Assert.Contains($"\"kind\": \"{written}\"", json, StringComparison.Ordinal);
        Assert.Equivalent(panel, ProjectJson.Deserialize<Panel>(json), strict: true);
    }
}

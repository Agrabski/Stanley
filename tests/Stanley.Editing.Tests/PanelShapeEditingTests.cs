using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>Panel › Shape and Edit Outline (docs/panel-shapes.md): a panel that isn't a rectangle, through every layout operation.</summary>
public class PanelShapeEditingTests
{
    private static readonly Rect2D Page = new(0, 0, 210, 297);
    private static readonly Rect2D Bounds = new(10, 10, 100, 80);

    private static Bubble BubbleAt(Rect2D bounds) =>
        new(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(bounds).Anchors), BubbleStylePreset.Speech, [], "Hi");

    private static Panel Rectangle(params Bubble[] bubbles) =>
        new(PanelId.New(), PanelShapes.Rectangle(Bounds), Background: null, CharacterInstances: [], Bubbles: bubbles);

    private static Rect2D Box(Panel panel) => AnchorRing.BoundingBox(panel.Shape.Anchors);

    [Fact]
    public void The_gallery_starts_with_the_rectangle_that_brings_a_panel_back()
    {
        Assert.Equal(PanelKind.Rectangle, PanelShapeEditing.Gallery[0]);
        Assert.DoesNotContain(PanelKind.Cloud, PanelShapeEditing.Gallery);
        Assert.All(PanelShapeEditing.Gallery, kind => Assert.True(PanelShapes.IsGenerated(kind)));
    }

    [Fact]
    public void A_panel_made_an_ellipse_keeps_its_box_and_everything_in_it()
    {
        var bubble = BubbleAt(new Rect2D(20, 20, 30, 15));
        var panel = Rectangle(bubble);

        var ellipse = PanelShapeEditing.SetKind(panel, PanelKind.Ellipse, Page).Value;

        Assert.Equal(PanelKind.Ellipse, ellipse.Kind);
        Assert.Equal(Bounds, Box(ellipse));
        Assert.Equivalent(AnchorRing.Ellipse(Bounds), ellipse.Shape.Anchors, strict: true);
        Assert.Same(bubble, ellipse.Bubbles[0]);
    }

    [Fact]
    public void Rectangle_brings_a_shaped_panel_back_to_exactly_what_it_was()
    {
        var panel = Rectangle();

        var back = PanelShapeEditing.SetKind(PanelShapeEditing.SetKind(panel, PanelKind.Burst, Page).Value, PanelKind.Rectangle, Page).Value;

        Assert.Equivalent(panel, back, strict: true);
    }

    [Fact]
    public void A_thought_cloud_keeps_its_shape()
    {
        var cloud = ThoughtCloudEditing.Create(new Rect2D(20, 20, 60, 40)).Value;

        Assert.False(PanelShapeEditing.SetKind(cloud, PanelKind.Ellipse, Page).IsValid);
        Assert.False(PanelShapeEditing.CanEditOutline(cloud));
        Assert.False(PanelShapeEditing.EditOutline(cloud, s => ShapePointEditing.MovePoint(s, 0, new Point2D(0, 0)), Page).IsValid);
    }

    [Fact]
    public void A_panel_cant_be_given_a_shape_that_isnt_in_the_gallery()
    {
        Assert.False(PanelShapeEditing.SetKind(Rectangle(), PanelKind.Cloud, Page).IsValid);
        Assert.False(PanelShapeEditing.SetKind(Rectangle(), PanelKind.Custom, Page).IsValid);
    }

    [Theory]
    [InlineData(PanelKind.Rounded)]
    [InlineData(PanelKind.Ellipse)]
    [InlineData(PanelKind.Diamond)]
    [InlineData(PanelKind.Hexagon)]
    [InlineData(PanelKind.Burst)]
    public void Resizing_a_shaped_panel_makes_its_outline_again_at_the_new_box(PanelKind kind)
    {
        var panel = PanelShapeEditing.SetKind(Rectangle(), kind, Page).Value;
        var target = new Rect2D(30, 40, 150, 60);

        var resized = PanelLayoutEditing.Resize(panel, target, Page).Value;

        Assert.Equal(kind, resized.Kind);
        Assert.Equivalent(PanelShapes.For(kind, target), resized.Shape, strict: true);
    }

    [Fact]
    public void Moving_a_shaped_panel_back_and_forth_never_shrinks_it()
    {
        var panel = PanelShapeEditing.SetKind(Rectangle(), PanelKind.Burst, Page).Value;

        for (var i = 0; i < 50; i++)
            panel = PanelLayoutEditing.Move(panel, i % 2 == 0 ? 7.3 : -7.3, i % 2 == 0 ? 3.1 : -3.1, Page).Value;

        Assert.Equal(Bounds.Width, Box(panel).Width, 9);
        Assert.Equal(Bounds.Height, Box(panel).Height, 9);
    }

    [Fact]
    public void A_shaped_panel_splits_into_two_of_the_same_shape()
    {
        var panel = PanelShapeEditing.SetKind(Rectangle(), PanelKind.Rounded, Page).Value;

        var (first, second) = PanelLayoutEditing.Split(panel, BoundaryOrientation.Vertical, 0.5, gutter: 4).Value;

        Assert.Equal(PanelKind.Rounded, first.Kind);
        Assert.Equal(PanelKind.Rounded, second.Kind);
        Assert.Equivalent(PanelShapes.Rounded(Rect2D.FromEdges(10, 10, 58, 90)), first.Shape, strict: true);
        Assert.Equivalent(PanelShapes.Rounded(Rect2D.FromEdges(62, 10, 110, 90)), second.Shape, strict: true);
    }

    [Fact]
    public void A_rectangle_still_splits_into_two_plain_rectangles()
    {
        var (first, second) = PanelLayoutEditing.Split(Rectangle(), BoundaryOrientation.Horizontal, 0.5, gutter: 4).Value;

        Assert.Equal(PanelKind.Rectangle, first.Kind);
        Assert.Equal(PanelKind.Rectangle, second.Kind);
        Assert.Equivalent(PanelShapes.Rectangle(Rect2D.FromEdges(10, 10, 110, 48)), first.Shape, strict: true);
    }

    // ---------------------------------------------------------------- Edit Outline

    [Fact]
    public void Moving_a_point_of_the_outline_makes_it_the_panels_own()
    {
        var bubble = BubbleAt(new Rect2D(20, 20, 30, 15));
        var panel = Rectangle(bubble);

        var edited = PanelShapeEditing.EditOutline(panel, s => ShapePointEditing.MovePoint(s, 1, new Point2D(120, 25)), Page).Value;

        Assert.Equal(PanelKind.Custom, edited.Kind);
        Assert.Equal(new Point2D(120, 25), edited.Shape.Anchors[1].Point);
        Assert.Equal(Rect2D.FromEdges(10, 10, 120, 90), Box(edited));
        Assert.Same(bubble, edited.Bubbles[0]); // what's in it stays where it is
    }

    [Fact]
    public void An_edit_that_changes_nothing_leaves_the_panel_what_it_was()
    {
        var panel = Rectangle();

        var edited = PanelShapeEditing.EditOutline(panel, s => ShapePointEditing.MovePoint(s, 0, s.Anchors[0].Point), Page).Value;

        Assert.Same(panel, edited);
    }

    [Fact]
    public void Points_are_added_to_and_deleted_from_the_outline()
    {
        var panel = Rectangle();

        var added = PanelShapeEditing.EditOutline(panel, s =>
        {
            var inserted = ShapePointEditing.InsertPoint(s, 0, 0.5);
            return Abstractions.EditResult<ShapeElement>.Success(inserted.Value.Shape);
        }, Page).Value;
        Assert.Equal(5, added.Shape.Anchors.Count);
        Assert.Equal(new Point2D(60, 10), added.Shape.Anchors[1].Point);

        var deleted = PanelShapeEditing.EditOutline(added, s => ShapePointEditing.DeletePoint(s, 2), Page).Value;
        Assert.Equal(4, deleted.Shape.Anchors.Count);
        Assert.Equal(PanelKind.Custom, deleted.Kind);
    }

    [Fact]
    public void The_outline_stays_a_closed_shape_on_the_page_and_big_enough()
    {
        var panel = Rectangle();

        Assert.False(PanelShapeEditing.EditOutline(panel, s => ShapePointEditing.MovePoint(s, 0, new Point2D(-20, 10)), Page).IsValid);
        Assert.False(PanelShapeEditing.EditOutline(panel, s => Abstractions.EditResult<ShapeElement>.Success(ShapePointEditing.OpenAt(s, 0).Value.Shape), Page).IsValid);

        var triangle = PanelShapeEditing.EditOutline(panel, s => ShapePointEditing.DeletePoint(s, 0), Page).Value;
        Assert.False(PanelShapeEditing.EditOutline(triangle, s => ShapePointEditing.DeletePoint(s, 0), Page).IsValid);

        // Squashing it flat: under the smallest a panel can be.
        var flat = PanelShapeEditing.EditOutline(panel, s => ShapePointEditing.MovePoint(s, 3, new Point2D(10, 20)), Page).Value;
        Assert.False(PanelShapeEditing.EditOutline(flat, s => ShapePointEditing.MovePoint(s, 2, new Point2D(110, 20)), Page).IsValid);
    }

    private static Panel HandEdited() =>
        PanelShapeEditing.EditOutline(Rectangle(), s => ShapePointEditing.MovePoint(s, 1, new Point2D(90, 30)), Page).Value;

    [Fact]
    public void Resizing_a_hand_edited_panel_stretches_its_outline_to_the_new_box()
    {
        var panel = HandEdited(); // corners (10,10) (90,30) (110,90) (10,90)

        var resized = PanelLayoutEditing.Resize(panel, new Rect2D(10, 10, 200, 40), Page).Value;

        Assert.Equal(PanelKind.Custom, resized.Kind);
        Assert.Equal(new Rect2D(10, 10, 200, 40), Box(resized));
        Assert.Equal(new Point2D(170, 20), resized.Shape.Anchors[1].Point);
    }

    [Fact]
    public void Moving_a_hand_edited_panel_carries_its_outline_along_exactly()
    {
        var panel = HandEdited();

        var moved = PanelLayoutEditing.Move(panel, 20, 30, Page).Value;

        Assert.Equal(new Point2D(110, 60), moved.Shape.Anchors[1].Point);
        Assert.Equal(new Point2D(30, 40), moved.Shape.Anchors[0].Point);
    }

    [Fact]
    public void A_hand_edited_panel_cant_be_split_and_says_what_to_do()
    {
        var split = PanelLayoutEditing.Split(HandEdited(), BoundaryOrientation.Vertical, 0.5);

        Assert.False(split.IsValid);
        Assert.Contains("rectangle", split.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void A_hand_edited_panel_forms_gutters_by_its_box()
    {
        var panel = HandEdited();
        var neighbour = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(114, 10, 80, 80)), null, [], []);

        var gutter = PanelGutters.FindAt([panel, neighbour], new Point2D(112, 50), tolerance: 1);

        Assert.NotNull(gutter);
        Assert.Equal([panel.Id], gutter.Drag.PanelsBefore);
        Assert.Equal(4, gutter.Drag.Gap, 6);
    }

    [Fact]
    public void A_re_tile_straightens_a_slanted_half_and_keeps_other_shapes()
    {
        var (half, _) = PanelSlants.Split(Rectangle(), BoundaryOrientation.Vertical, 4).Value;
        var ellipse = PanelShapeEditing.SetKind(Rectangle(), PanelKind.Ellipse, Page).Value;

        var straightened = PanelShapeEditing.Straightened(half);

        Assert.Equal(PanelKind.Rectangle, straightened.Kind);
        Assert.Equivalent(PanelShapes.Rectangle(Box(half)), straightened.Shape, strict: true);
        Assert.Same(ellipse, PanelShapeEditing.Straightened(ellipse));
    }
}

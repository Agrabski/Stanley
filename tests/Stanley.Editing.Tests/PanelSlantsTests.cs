using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>Diagonal splits (docs/panel-shapes.md): cutting a panel along a slanted line, finding that slant again and dragging it.</summary>
public class PanelSlantsTests
{
    private static readonly Rect2D Page = new(0, 0, 210, 297);
    private static readonly Rect2D Bounds = new(10, 10, 100, 80);
    private const double Gutter = 4;

    private static Bubble BubbleAt(double midX, double midY) =>
        new(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(new Rect2D(midX - 10, midY - 5, 20, 10)).Anchors), BubbleStylePreset.Speech, [], "Hi");

    private static Panel Rectangle(Rect2D? bounds = null, params Bubble[] bubbles) =>
        new(PanelId.New(), PanelShapes.Rectangle(bounds ?? Bounds), Background: null, CharacterInstances: [], Bubbles: bubbles);

    private static Point2D[] Points(Panel panel) => panel.Shape.Anchors.Select(a => a.Point).ToArray();

    /// <summary>How far apart the two halves' facing sides are, measured square to them.</summary>
    private static double GapBetween(Point2D a1, Point2D a2, Point2D b1)
    {
        var (dx, dy) = (a2.X - a1.X, a2.Y - a1.Y);
        return Math.Abs((b1.X - a1.X) * dy - (b1.Y - a1.Y) * dx) / Math.Sqrt(dx * dx + dy * dy);
    }

    [Fact]
    public void A_side_by_side_slanted_split_makes_two_halves_a_gutter_apart()
    {
        var panel = Rectangle();

        var (first, second) = PanelSlants.Split(panel, BoundaryOrientation.Vertical, Gutter).Value;

        Assert.Equal(panel.Id, first.Id);
        Assert.NotEqual(panel.Id, second.Id);
        Assert.Equal(PanelKind.Slanted, first.Kind);
        Assert.Equal(PanelKind.Slanted, second.Kind);
        var (a, b) = (Points(first), Points(second));
        // The outer corners stay the panel's own; the facing ones lean - the top end to the right of the bottom end.
        Assert.Equal(new Point2D(10, 10), a[0]);
        Assert.Equal(new Point2D(10, 90), a[3]);
        Assert.Equal(new Point2D(110, 10), b[1]);
        Assert.Equal(new Point2D(110, 90), b[2]);
        Assert.Equal(10, a[1].Y);
        Assert.Equal(90, a[2].Y);
        Assert.True(a[1].X > a[2].X);
        // Parallel, and the page's gutter apart measured square to the slant - not along the edge, which is wider.
        Assert.Equal(a[1].X - a[2].X, b[0].X - b[3].X, 9);
        Assert.Equal(Gutter, GapBetween(a[1], a[2], b[0]), 9);
        Assert.True(b[0].X - a[1].X > Gutter);
        // Through the middle of the panel.
        Assert.Equal(60, (a[1].X + a[2].X + b[0].X + b[3].X) / 4, 9);
    }

    [Fact]
    public void A_stacked_slanted_split_leans_the_line_across()
    {
        var (first, second) = PanelSlants.Split(Rectangle(), BoundaryOrientation.Horizontal, Gutter).Value;

        var (a, b) = (Points(first), Points(second));
        Assert.Equal(new Point2D(10, 10), a[0]);
        Assert.Equal(new Point2D(110, 10), a[1]);
        Assert.Equal(new Point2D(110, 90), b[2]);
        Assert.Equal(new Point2D(10, 90), b[3]);
        Assert.Equal(10, a[3].X);
        Assert.Equal(110, a[2].X);
        Assert.NotEqual(a[3].Y, a[2].Y);
        Assert.Equal(Gutter, GapBetween(a[3], a[2], b[0]), 9);
    }

    [Fact]
    public void Everything_goes_to_the_half_it_is_in_and_stays_where_it_was()
    {
        // The slant runs from (72, 10) down to (48, 90): at the top a bubble at x=62 is left of it, at the bottom right of it.
        var top = BubbleAt(62, 20);
        var bottom = BubbleAt(62, 80);
        var panel = Rectangle(null, top, bottom);

        var (first, second) = PanelSlants.Split(panel, BoundaryOrientation.Vertical, Gutter).Value;

        Assert.Equal(top.Id, Assert.Single(first.Bubbles).Id);
        Assert.Equal(bottom.Id, Assert.Single(second.Bubbles).Id);
    }

    [Fact]
    public void The_second_half_keeps_the_colour_and_the_border()
    {
        var panel = Rectangle() with { Background = new ColorBackground(ColorValue.FromHex("#ff0000")), Borderless = true };

        var (first, second) = PanelSlants.Split(panel, BoundaryOrientation.Vertical, Gutter).Value;

        Assert.Equal(panel.Background, first.Background);
        Assert.Equal(panel.Background, second.Background);
        Assert.True(second.Borderless);
    }

    [Fact]
    public void Only_a_rectangle_splits_along_a_slant()
    {
        var (half, _) = PanelSlants.Split(Rectangle(), BoundaryOrientation.Vertical, Gutter).Value;
        var ellipse = PanelShapeEditing.SetKind(Rectangle(), PanelKind.Ellipse, Page).Value;
        var cloud = ThoughtCloudEditing.Create(new Rect2D(20, 20, 60, 40)).Value;

        Assert.False(PanelSlants.Split(half, BoundaryOrientation.Horizontal, Gutter).IsValid);
        Assert.False(PanelSlants.Split(ellipse, BoundaryOrientation.Vertical, Gutter).IsValid);
        Assert.False(PanelSlants.Split(cloud, BoundaryOrientation.Vertical, Gutter).IsValid);
    }

    [Fact]
    public void A_panel_too_narrow_for_two_halves_is_not_split()
    {
        Assert.False(PanelSlants.Split(Rectangle(new Rect2D(10, 10, 30, 80)), BoundaryOrientation.Vertical, Gutter).IsValid);
    }

    private static (Dictionary<PanelId, Panel> Panels, PanelSlant Slant) SplitPage(BoundaryOrientation orientation = BoundaryOrientation.Vertical)
    {
        var (first, second) = PanelSlants.Split(Rectangle(), orientation, Gutter).Value;
        var panels = new Dictionary<PanelId, Panel> { [first.Id] = first, [second.Id] = second };
        return (panels, Assert.Single(PanelSlants.Find(panels.Values)));
    }

    [Theory]
    [InlineData(BoundaryOrientation.Vertical)]
    [InlineData(BoundaryOrientation.Horizontal)]
    public void The_slant_between_two_halves_is_found_from_where_they_are(BoundaryOrientation orientation)
    {
        var (panels, slant) = SplitPage(orientation);

        Assert.Equal(orientation, slant.Orientation);
        Assert.Equal(panels.Keys.First(), slant.First);
        Assert.Equal(panels.Keys.Last(), slant.Second);
        Assert.Equal(Gutter, slant.Gap, 9);
        var lean = PanelSlants.DefaultLean(Bounds, orientation);
        var middle = orientation == BoundaryOrientation.Vertical ? 60 : 50;
        Assert.Equal(middle + lean, slant.Start, 9);
        Assert.Equal(middle - lean, slant.End, 9);
        Assert.Equal(10, slant.From, 9);
        Assert.Equal(orientation == BoundaryOrientation.Vertical ? 90 : 110, slant.To, 9);
        Assert.Single(PanelSlants.Of(panels.Values, slant.Second));
    }

    [Fact]
    public void The_slant_is_found_under_the_pointer_along_its_whole_length_and_nowhere_else()
    {
        var (panels, slant) = SplitPage();

        Assert.Equal(slant, PanelSlants.FindAt(panels.Values, new Point2D((slant.Start + slant.End) / 2, 50), tolerance: 1));
        Assert.Equal(slant, PanelSlants.FindAt(panels.Values, new Point2D(slant.Start - 1, 12), tolerance: 1));
        Assert.Null(PanelSlants.FindAt(panels.Values, new Point2D(30, 50), tolerance: 1));
        // Straight below the slant's top end, well down: that's inside the first half, not on the slant.
        Assert.Null(PanelSlants.FindAt(panels.Values, new Point2D(slant.Start, 80), tolerance: 1));
    }

    [Fact]
    public void Dragging_one_end_leans_the_slant_and_both_halves_follow()
    {
        var (panels, slant) = SplitPage();

        var moved = PanelSlants.Move(panels, slant, slant.Start + 15, slant.End).Value;

        var (a, b) = (Points(moved[slant.First]), Points(moved[slant.Second]));
        // Outer corners untouched, the slant's ends still on the top and bottom edges.
        Assert.Equal(new Point2D(10, 10), a[0]);
        Assert.Equal(new Point2D(110, 90), b[2]);
        Assert.Equal(10, a[1].Y);
        Assert.Equal(10, b[0].Y);
        Assert.Equal(90, a[2].Y);
        Assert.Equal(90, b[3].Y);
        // The gutter is still the gutter, and the line down its middle went where it was dragged.
        Assert.Equal(Gutter, GapBetween(a[1], a[2], b[0]), 9);
        var again = Assert.Single(PanelSlants.Find(moved.Values));
        Assert.Equal(slant.Start + 15, again.Start, 9);
        Assert.Equal(slant.End, again.End, 9);
        Assert.Equal(Gutter, again.Gap, 9);
    }

    [Fact]
    public void A_slant_dragged_level_is_a_straight_gutter_and_can_be_leaned_again()
    {
        var (panels, slant) = SplitPage();

        var level = PanelSlants.Move(panels, slant, 60, 60).Value;

        var (a, b) = (Points(level[slant.First]), Points(level[slant.Second]));
        Assert.Equal(58, a[1].X, 9);
        Assert.Equal(58, a[2].X, 9);
        Assert.Equal(62, b[0].X, 9);
        Assert.Equal(62, b[3].X, 9);
        // Still two halves facing each other: the dots are still there to lean it again.
        var again = Assert.Single(PanelSlants.Find(level.Values));
        Assert.Equal(60, again.Start, 9);
        Assert.True(PanelSlants.Move(level, again, 70, 50).IsValid);
    }

    [Fact]
    public void A_slant_cant_cut_a_side_down_to_nothing()
    {
        var (panels, slant) = SplitPage();

        Assert.False(PanelSlants.Move(panels, slant, 12, slant.End).IsValid);
        Assert.False(PanelSlants.Move(panels, slant, slant.Start, 109).IsValid);
        // Close to a triangle is fine.
        Assert.True(PanelSlants.Move(panels, slant, 100, 20).IsValid);
    }

    [Fact]
    public void Dragging_the_edge_above_both_halves_keeps_them_facing_each_other()
    {
        var (panels, slant) = SplitPage();
        var above = Rectangle(new Rect2D(10, 100, 100, 60)); // below, really: its top edge faces the halves' bottom
        panels[above.Id] = above;
        var gutter = PanelGutters.FindAt(panels.Values, new Point2D(30, 95), tolerance: 1);
        Assert.NotNull(gutter);
        Assert.Equal(2, gutter.Drag.PanelsBefore.Count);

        var dragged = PanelLayoutEditing.DragBoundary(panels, gutter.Drag, 70, Page).Value;

        var again = Assert.Single(PanelSlants.Find(dragged.Values));
        Assert.Equal(70, again.To, 9);
        Assert.Equal(slant.Start, again.Start, 9);
        Assert.Equal(slant.End, again.End, 9);
    }

    [Fact]
    public void Dragging_a_halfs_far_side_leaves_the_slant_alone()
    {
        var (panels, slant) = SplitPage();

        var resized = PanelLayoutEditing.Resize(panels[slant.First], Rect2D.FromEdges(25, 10, AnchorRing.BoundingBox(panels[slant.First].Shape.Anchors).Right, 90), Page).Value;
        panels[slant.First] = resized;

        Assert.Equal(new Point2D(25, 10), Points(resized)[0]);
        Assert.Equal(slant, Assert.Single(PanelSlants.Find(panels.Values)));
    }

    [Fact]
    public void The_two_halves_form_no_ordinary_gutter_while_they_slant()
    {
        var (panels, slant) = SplitPage();

        Assert.Null(PanelGutters.FindAt(panels.Values, new Point2D((slant.Start + slant.End) / 2, 50), tolerance: 1));
    }

    [Fact]
    public void Rectangle_gives_a_half_the_biggest_upright_box_inside_it()
    {
        var (panels, slant) = SplitPage();
        var half = panels[slant.First];
        var corners = Points(half);

        var box = PanelShapeEditing.SetKind(half, PanelKind.Rectangle, Page).Value;

        Assert.Equal(PanelKind.Rectangle, box.Kind);
        // Up to the nearer end of the slant: it never spreads over the other half.
        Assert.Equivalent(PanelShapes.Rectangle(Rect2D.FromEdges(10, 10, Math.Min(corners[1].X, corners[2].X), 90)), box.Shape, strict: true);
    }

    [Fact]
    public void A_half_left_alone_has_no_slant_to_drag()
    {
        var (panels, slant) = SplitPage();
        panels.Remove(slant.Second);

        Assert.Empty(PanelSlants.Find(panels.Values));
    }
}

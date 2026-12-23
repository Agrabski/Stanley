using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Where a panel that isn't a rectangle can be pressed (docs/panel-shapes.md): inside its outline, by its border, by its own corners.</summary>
public class PanelShapeHitsTests
{
    private static readonly Rect2D Page = new(0, 0, 210, 297);
    private static readonly Rect2D Bounds = new(10, 10, 100, 80);

    private static Panel Rectangle() => new(PanelId.New(), PanelShapes.Rectangle(Bounds), null, [], []);

    private static Panel Shaped(PanelKind kind) => PanelShapeEditing.SetKind(Rectangle(), kind, Page).Value;

    [Fact]
    public void A_rectangle_and_a_cloud_are_picked_by_their_box_any_other_shape_by_its_outline()
    {
        var corner = new Point2D(13, 13);
        var cloud = ThoughtCloudEditing.Create(Bounds).Value;

        Assert.True(PanelShapeHits.Contains(Rectangle(), corner));
        Assert.True(PanelShapeHits.Contains(cloud, corner));
        Assert.False(PanelShapeHits.Contains(Shaped(PanelKind.Ellipse), corner));
        Assert.False(PanelShapeHits.Contains(Shaped(PanelKind.Diamond), corner));
        Assert.True(PanelShapeHits.Contains(Shaped(PanelKind.Ellipse), new Point2D(60, 50)));
        Assert.False(PanelShapeHits.Contains(Shaped(PanelKind.Ellipse), new Point2D(150, 50)));
    }

    [Fact]
    public void Every_point_is_in_exactly_one_of_two_slanted_halves_or_in_their_gutter()
    {
        var (first, second) = PanelSlants.Split(Rectangle(), BoundaryOrientation.Vertical, 4).Value;

        for (var x = 11.0; x < 110; x += 3)
        {
            for (var y = 11.0; y < 90; y += 3)
            {
                var p = new Point2D(x, y);
                Assert.False(PanelShapeHits.Contains(first, p) && PanelShapeHits.Contains(second, p), $"{p} is in both halves");
            }
        }
        Assert.True(PanelShapeHits.Contains(first, new Point2D(20, 50)));
        Assert.True(PanelShapeHits.Contains(second, new Point2D(100, 50)));
        Assert.False(PanelShapeHits.Contains(first, new Point2D(60, 50)));  // the middle of the gutter
        Assert.False(PanelShapeHits.Contains(second, new Point2D(60, 50)));
    }

    [Fact]
    public void A_press_on_a_shaped_panels_border_resizes_the_edges_it_is_nearest()
    {
        var ellipse = Shaped(PanelKind.Ellipse);
        // 45 degrees round from the right, on the ellipse itself.
        var lowerRight = new Point2D(60 + 50 * Math.Cos(Math.PI / 4), 50 + 40 * Math.Sin(Math.PI / 4));

        Assert.Equal(RectEdges.Right | RectEdges.Bottom, PanelShapeHits.BorderEdges(ellipse, lowerRight, band: 2));
        Assert.Equal(RectEdges.Left, PanelShapeHits.BorderEdges(ellipse, new Point2D(11, 50), band: 2));
        Assert.Equal(RectEdges.None, PanelShapeHits.BorderEdges(ellipse, new Point2D(60, 50), band: 2));
    }

    [Fact]
    public void A_slanted_half_is_resized_by_its_own_corners_not_by_the_slants_ends()
    {
        var (first, second) = PanelSlants.Split(Rectangle(), BoundaryOrientation.Vertical, 4).Value;
        Panel[] page = [first, second];

        var corners = PanelShapeHits.CornerHandles(page, first);

        Assert.Equal([(new Point2D(10, 10), RectEdges.Left | RectEdges.Top), (new Point2D(10, 90), RectEdges.Left | RectEdges.Bottom)], corners);
        Assert.Equal([RectEdges.Right | RectEdges.Top, RectEdges.Right | RectEdges.Bottom], PanelShapeHits.CornerHandles(page, second).Select(c => c.Edges));

        // Left on its own, its slanted side's far end is a corner of its box again, and its to drag.
        Assert.Equal(3, PanelShapeHits.CornerHandles([first], first).Count);
        Assert.Equal(4, PanelShapeHits.CornerHandles(page, Shaped(PanelKind.Ellipse)).Count);
    }
}

using Stanley.ProjectModel.Geometry;
using Xunit;

namespace Stanley.Editing.Tests;

public class SmartGuidesTests
{
    private static readonly Rect2D Panel = new(0, 0, 200, 100);
    private static readonly Rect2D Other = new(100, 50, 40, 20);

    [Fact]
    public void A_left_edge_near_anothers_left_edge_snaps_onto_it_and_shows_the_line_through_both()
    {
        var moving = new Rect2D(101.5, 10, 20, 10);

        var snap = SmartGuides.Snap(moving, [Other], tolerance: 2);

        Assert.Equal(-1.5, snap.Dx, 9);
        Assert.Equal(0, snap.Dy);
        var guide = Assert.Single(snap.Guides);
        Assert.True(guide.IsVertical);
        Assert.Equal(new GuideLine(new Point2D(100, 10), new Point2D(100, 70)), guide);
    }

    [Fact]
    public void An_edge_snaps_to_the_opposite_edge_too_so_things_sit_side_by_side()
    {
        var moving = new Rect2D(141, 80, 20, 10); // its left edge by Other's right edge

        var snap = SmartGuides.Snap(moving, [Other], tolerance: 2);

        Assert.Equal(-1, snap.Dx, 9);
        Assert.Equal(140, Assert.Single(snap.Guides).From.X);
    }

    [Fact]
    public void Middles_snap_to_middles_on_both_axes_at_once()
    {
        var moving = new Rect2D(109, 54.5, 20, 10); // middle at (119, 59.5); Other's is (120, 60)

        var snap = SmartGuides.Snap(moving, [Other], tolerance: 2);

        Assert.Equal(1, snap.Dx, 9);
        Assert.Equal(0.5, snap.Dy, 9);
        Assert.Contains(snap.Guides, g => g.IsVertical && g.From.X == 120);
        Assert.Contains(snap.Guides, g => !g.IsVertical && g.From.Y == 60);
    }

    [Fact]
    public void An_edge_does_not_snap_to_a_middle()
    {
        var moving = new Rect2D(120.5, 10, 9, 10); // left edge by Other's middle; nothing else near

        Assert.Same(GuideSnap.None, SmartGuides.Snap(moving, [Other], tolerance: 1));
    }

    [Fact]
    public void The_nearest_of_several_lines_wins()
    {
        var near = new Rect2D(31, 60, 10, 10);
        var nearer = new Rect2D(29.5, 80, 10, 10);
        var moving = new Rect2D(30, 10, 10, 10);

        var snap = SmartGuides.Snap(moving, [near, nearer], tolerance: 2);

        Assert.Equal(-0.5, snap.Dx, 9);
    }

    [Fact]
    public void The_panel_is_snapped_to_like_anything_else_its_middle_included()
    {
        var moving = new Rect2D(89, 0.75, 20, 10); // middle at x 99; the panel's is 100. Top by the panel's top.

        var snap = SmartGuides.Snap(moving, [Panel], tolerance: 2);

        Assert.Equal(1, snap.Dx, 9);
        Assert.Equal(-0.75, snap.Dy, 9);
        // The centre line runs the height of the panel.
        Assert.Contains(snap.Guides, g => g.IsVertical && g.From == new Point2D(100, 0) && g.To == new Point2D(100, 100));
    }

    [Fact]
    public void Two_things_on_the_same_line_share_one_guide_reaching_across_both()
    {
        var above = new Rect2D(50, 0, 10, 10);
        var below = new Rect2D(50, 80, 30, 10);
        var moving = new Rect2D(50.5, 40, 20, 10);

        var snap = SmartGuides.Snap(moving, [above, below], tolerance: 2);

        var guide = Assert.Single(snap.Guides);
        Assert.Equal(new GuideLine(new Point2D(50, 0), new Point2D(50, 90)), guide);
    }

    [Fact]
    public void Nothing_within_the_tolerance_leaves_the_drag_alone()
    {
        var moving = new Rect2D(10, 10, 20, 10);

        Assert.Same(GuideSnap.None, SmartGuides.Snap(moving, [Other], tolerance: 2));
        Assert.Same(GuideSnap.None, SmartGuides.Snap(new Rect2D(101, 10, 20, 10), [Other], tolerance: 0)); // Alt held
        Assert.Same(GuideSnap.None, SmartGuides.Snap(new Rect2D(101, 10, 20, 10), [], tolerance: 2));
    }

    [Fact]
    public void An_axis_something_else_settled_is_left_alone()
    {
        var moving = new Rect2D(101, 51, 20, 10);

        var snap = SmartGuides.Snap(moving, [Other], tolerance: 2, snapY: false);

        Assert.Equal(-1, snap.Dx, 9);
        Assert.Equal(0, snap.Dy);
        Assert.All(snap.Guides, g => Assert.True(g.IsVertical));
    }
}

using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.Editing.Tests;

/// <summary>Turning elements and characters (issue #138): what stays put when something turned changes, and turns handed from a group to its children.</summary>
public class ElementRotationTests
{
    private static readonly Rect2D Box = new(20, 30, 40, 20);

    private static ShapeElement Shape(Rect2D box, double rotation = 0) =>
        ShapeEditing.Rectangle(box, new ShapeStyle(null, ColorValue.FromHex("#ff0000"), 0), ElementLayer.Foreground).Value with { Rotation = rotation };

    private static TextElement Text(double rotation) =>
        new(ElementId.New(), ElementLayer.Foreground, Box, "Hello", new TextStyle(10, ColorValue.FromHex("#000000"), Align: TextAlign.Left)) { Rotation = rotation };

    private static void Same(Point2D expected, Point2D actual, double within = 1e-6) =>
        Assert.True(Math.Abs(expected.X - actual.X) < within && Math.Abs(expected.Y - actual.Y) < within, $"wanted {expected}, got {actual}");

    /// <summary>Where the corners of a shape are seen.</summary>
    private static List<Point2D> Seen(ShapeElement shape) => ElementRotation.Baked(shape).Anchors.Select(a => a.Point).ToList();

    [Theory]
    [InlineData(0, 0)]
    [InlineData(270, -90)]
    [InlineData(-270, 90)]
    [InlineData(725, 5)]
    [InlineData(180, 180)]
    [InlineData(double.NaN, 0)]
    public void An_angle_is_kept_between_minus_and_plus_180(double degrees, double expected) =>
        Assert.Equal(expected, ElementRotation.SetRotation(Shape(Box, 1), degrees).Rotation);

    [Fact]
    public void Speed_lines_do_not_turn()
    {
        var lines = SpeedLinesEditing.Place(Box);
        Assert.Same(lines, ElementRotation.SetRotation(lines, 45));
    }

    [Fact]
    public void A_quarter_turn_swaps_the_room_a_box_takes_up()
    {
        var turned = Shape(Box, 90);
        Assert.Equal(Box, PanelElements.Bounds(turned));
        Assert.Equal(new Rect2D(30, 20, 20, 40), PanelElements.VisualBounds(turned));
    }

    [Theory]
    [InlineData(30)]
    [InlineData(90)]
    [InlineData(-135)]
    public void Resizing_something_turned_leaves_the_opposite_corner_where_it_was(double rotation)
    {
        PanelElement[] elements = [Shape(Box, rotation), Text(rotation), new GroupElement(ElementId.New(), ElementLayer.Foreground, [Shape(Box), Text(20)]) { Rotation = rotation }];
        foreach (var element in elements)
        {
            var before = PanelElements.Frame(element);
            var grown = before.Rect with { Width = before.Rect.Width * 1.5, Height = before.Rect.Height * 1.5 };
            var after = PanelElements.Frame(ElementEditing.Resize(element, grown).Value);
            Same(before.ToPage(new(before.Rect.Left, before.Rect.Top)), after.ToPage(new(after.Rect.Left, after.Rect.Top)));
            Assert.Equal(grown.Width, after.Rect.Width, 6);
            Assert.Equal(rotation, after.Rotation);
        }
    }

    [Fact]
    public void Turned_text_grows_down_its_own_page_so_its_first_line_stays()
    {
        var text = Text(90);
        var before = PanelElements.Frame(text);
        foreach (var grown in new[] { TextEditing.GrowToFit(text, 45), TextEditing.FitToText(text, 60, 45, new Rect2D(0, 0, 50, 50)) })
        {
            var after = PanelElements.Frame(grown);
            Assert.Equal(45, grown.Bounds.Height);
            Same(before.ToPage(new(before.Rect.Left, before.Rect.Top)), after.ToPage(new(after.Rect.Left, after.Rect.Top)));
        }
    }

    [Fact]
    public void Editing_a_point_of_a_turned_shape_moves_that_point_alone()
    {
        var shape = Shape(Box, 40);
        var seen = Seen(shape);
        var to = new Point2D(seen[1].X + 12, seen[1].Y - 7);

        var edited = ElementRotation.FromBaked(ShapePointEditing.MovePoint(ElementRotation.Baked(shape), 1, to).Value, shape.Rotation);

        Assert.Equal(40, edited.Rotation);
        var now = Seen(edited);
        Same(to, now[1]);
        foreach (var i in new[] { 0, 2, 3 })
            Same(seen[i], now[i]);
    }

    [Fact]
    public void Taking_a_turned_group_apart_leaves_every_piece_where_it_was_seen()
    {
        var (a, b) = (Shape(Box, 10), Shape(new Rect2D(80, 60, 10, 30)));
        var group = new GroupElement(ElementId.New(), ElementLayer.Foreground, [a, b]) { Rotation = 50 };
        var frame = PanelElements.Frame(group);

        var pieces = Grouping.Ungroup(group).Cast<ShapeElement>().ToList();

        Assert.Equal([60, 50], pieces.Select(p => p.Rotation));
        foreach (var (was, now) in new[] { a, b }.Zip(pieces))
        {
            foreach (var (inGroup, alone) in Seen(was).Zip(Seen(now)))
                Same(frame.ToPage(inGroup), alone);
        }
        Assert.Same(group.Children, Grouping.Ungroup(group with { Rotation = 0 }));
    }

    [Fact]
    public void A_group_scaled_evenly_scales_its_turned_children_evenly()
    {
        var child = Shape(Box, 30);
        var group = new GroupElement(ElementId.New(), ElementLayer.Foreground, [child, Shape(new Rect2D(80, 60, 10, 30))]);
        var whole = PanelElements.Bounds(group);

        var bigger = (GroupElement)ElementEditing.Resize(group, whole with { Width = whole.Width * 2, Height = whole.Height * 2 }).Value;

        Assert.Equal(whole.Width * 2, PanelElements.Bounds(bigger).Width, 6);
        Assert.Equal(whole.Height * 2, PanelElements.Bounds(bigger).Height, 6);
        var box = PanelElements.Bounds(bigger.Children[0]);
        Assert.Equal((80.0, 40.0), (Math.Round(box.Width, 6), Math.Round(box.Height, 6)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_character_spins_about_its_middle_and_still_poses_where_its_dragged(bool mirrored)
    {
        var alice = CharacterDefinition.Create("Alice");
        var figure = CharacterRig.Extent(alice, ViewAngle.Front);
        var standing = new CharacterInstance(alice.Id, new CharacterPlacement(new Point2D(100, 200), 100, mirrored), null, new PoseData(ViewAngle.Front, [], []), null);
        var middle = standing.Placement.Frame(figure).Centre;

        var upsideDown = CharacterPlacementEditing.SetRotation(standing, figure, 180);
        Same(middle, upsideDown.Placement.Frame(figure).Centre);
        Assert.True(upsideDown.Placement.Ground.Y < middle.Y, "its feet are above its middle");
        Assert.Equal(standing.Placement, CharacterPlacementEditing.SetRotation(upsideDown, figure, 0).Placement with { Ground = standing.Placement.Ground });

        var turned = CharacterPlacementEditing.SetRotation(standing, figure, 70);
        var point = new Point2D(120, 150);
        Same(point, turned.Placement.ToPage(turned.Placement.ToFigure(point)));

        var hand = CharacterPosing.EndPoint(alice, turned, Limb.LeftArm);
        var upTheBody = RotatedRect.Rotate(new Point2D(2, -12), default, 70); // raised a little, so within reach
        var target = new Point2D(hand.X + upTheBody.X, hand.Y + upTheBody.Y);
        Same(target, CharacterPosing.EndPoint(alice, CharacterPosing.Reach(alice, turned, Limb.LeftArm, target, CharacterPosing.BendSign(alice, turned, Limb.LeftArm)), Limb.LeftArm), 0.05);

        // The hips follow the pointer down the character's own body, not down the page.
        var down = RotatedRect.Rotate(new Point2D(0, 8), default, 70);
        Assert.Equal(CharacterPosing.MoveHips(alice, standing, new Point2D(0, 8)).Pose.HipsShift!.Value.Y, CharacterPosing.MoveHips(alice, turned, down).Pose.HipsShift!.Value.Y, 6);
    }
}

using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>Changing faces and limbs of no character (docs/faces-and-limbs.md): what stays put, and how a limb bends.</summary>
public class FaceAndLimbEditingTests
{
    private static readonly Rect2D Panel = new(10, 10, 100, 80);

    private static FaceElement Face(params string[] slots) => FaceEditing.Place(Panel, slots.ToDictionary(s => s, _ => "any"), ElementLayer.Foreground);

    private static LimbElement Arm(double rotation = 0) => new(ElementId.New(), ElementLayer.Foreground, LimbPart.Arm, new Point2D(20, 20), new Point2D(30, 20), new Point2D(30, 30),
        new LimbForm(LimbStyle.Tube, 3), new ShapeStyle(null, ColorValue.FromHex("#f2c9a4"), 0)) { Rotation = rotation };

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static void Same(Point2D expected, Point2D actual, double within = 1e-6) =>
        Assert.True(Distance(expected, actual) < within, $"wanted {expected}, got {actual}");

    /// <summary>Where a point of a face (template units) is on the page.</summary>
    private static Point2D Seen(FaceElement face, double x, double y)
    {
        var frame = FaceFrames.Of(face);
        var u = (x - frame.Left) / frame.Width;
        return PanelElements.Frame(face).ToPage(new Point2D(face.Bounds.Left + (face.Flipped ? 1 - u : u) * face.Bounds.Width, face.Bounds.Top + (y - frame.Top) / frame.Height * face.Bounds.Height));
    }

    // ---------------------------------------------------------------- faces

    [Fact]
    public void Features_put_in_one_by_one_fit_together_like_a_face_put_in_whole()
    {
        var whole = Face("eyes", "brows", "mouth");
        var union = Rect2D.Union([Face("eyes").Bounds, Face("brows").Bounds, Face("mouth").Bounds]);

        Assert.Equal(whole.Bounds.Left, union.Left, 6);
        Assert.Equal(whole.Bounds.Top, union.Top, 6);
        Assert.Equal(whole.Bounds.Right, union.Right, 6);
        Assert.Equal(whole.Bounds.Bottom, union.Bottom, 6);
        Assert.Equal(Panel.MidX, whole.Bounds.MidX, 6);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(35, false)]
    [InlineData(-50, true)]
    public void Adding_removing_and_spacing_features_leaves_the_others_where_they_were(double rotation, bool flipped)
    {
        var face = Face("eyes", "mouth") with { Rotation = rotation, Flipped = flipped };
        var (eye, mouth) = (Seen(face, 21, -930), Seen(face, 0, -888));

        var nosed = FaceEditing.SetFeature(face, StickerSlots.Nose, "button").Value;
        Same(eye, Seen(nosed, 21, -930));
        Same(mouth, Seen(nosed, 0, -888));

        var mouthOnly = FaceEditing.SetFeature(face, StickerSlots.Eyes, null).Value;
        Same(mouth, Seen(mouthOnly, 0, -888));
        Assert.True(mouthOnly.Bounds.Height < face.Bounds.Height);

        var wide = FaceEditing.SetEyeSpacing(face, 3);
        Assert.Equal(3, wide.EyeSpacing);
        Same(mouth, Seen(wide, 0, -888));
        var back = FaceEditing.SetEyeSpacing(wide, 1);
        Assert.Null(back.EyeSpacing);
        Same(eye, Seen(back, 21, -930));
    }

    [Fact]
    public void A_face_keeps_at_least_one_feature_and_forgets_the_expression_of_one_taken_off()
    {
        var face = FaceEditing.Apply(Face("eyes", "mouth"), ExpressionPresets.Get(ExpressionPreset.Cheeky));
        Assert.Equal("wink", FaceEditing.VariantOf(face, "eyes"));
        Assert.Equal("long", FaceEditing.VariantOf(face, "tongue"));
        Assert.False(face.Expression!.ContainsKey("brows")); // it has none to raise

        var eyes = FaceEditing.SetFeature(face, "mouth", null).Value;
        Assert.Equal(["eyes"], eyes.Expression!.Keys);
        Assert.False(FaceEditing.SetFeature(eyes, "eyes", null).IsValid);
    }

    [Fact]
    public void A_preset_is_recognised_by_the_features_there_are_and_neutral_stores_nothing()
    {
        var eyes = Face("eyes", "mouth");
        foreach (var preset in new[] { ExpressionPreset.Happy, ExpressionPreset.Sinister, ExpressionPreset.Blushing })
            Assert.Equal(ExpressionPresets.Get(preset), FaceEditing.PresetOf(FaceEditing.Apply(eyes, ExpressionPresets.Get(preset))));
        Assert.Null(FaceEditing.Apply(FaceEditing.Apply(eyes, ExpressionPresets.Get(ExpressionPreset.Angry)), ExpressionPresets.Get(ExpressionPreset.Neutral)).Expression);
        Assert.Null(FaceEditing.PresetOf(FaceEditing.SetVariant(eyes, "eyes", "angry"))); // a mix of its own
        Assert.Equal(["eyes"], FaceEditing.ExpressionSlots(Face("eyes")));
        Assert.Empty(FaceEditing.ExpressionSlots(Face("nose")));
    }

    [Fact]
    public void A_corner_keeps_a_faces_shape_and_an_edge_stretches_it()
    {
        var face = Face("eyes", "mouth");
        var b = face.Bounds;

        var bigger = FaceEditing.Resize(face, new Rect2D(b.Left, b.Top, b.Width * 2, b.Height * 1.1)).Value.Bounds;
        Assert.Equal(b.Width / b.Height, bigger.Width / bigger.Height, 6);

        var stretched = FaceEditing.Resize(face, new Rect2D(b.Left, b.Top, b.Width * 2, b.Height)).Value.Bounds;
        Assert.Equal(new Rect2D(b.Left, b.Top, b.Width * 2, b.Height), stretched);
        Assert.False(FaceEditing.Resize(face, new Rect2D(b.Left, b.Top, 0.1, b.Height)).IsValid);
    }

    // ---------------------------------------------------------------- limbs

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    public void A_hand_reaches_where_it_is_dragged_its_bones_keeping_their_lengths(double rotation)
    {
        var arm = Arm(rotation);
        var before = LimbEditing.Baked(arm);
        var target = new Point2D(before.Root.X + 9, before.Root.Y + 8);

        var after = LimbEditing.Baked(LimbEditing.Reach(arm, target));

        Same(target, after.Tip);
        Same(before.Root, after.Root); // the shoulder stays put, turned or not
        Assert.Equal(10, Distance(after.Root, after.Joint), 6);
        Assert.Equal(10, Distance(after.Joint, after.Tip), 6);
        Assert.Equal(rotation, LimbEditing.Reach(arm, target).Rotation);
    }

    [Fact]
    public void The_elbow_stays_on_its_side_and_a_hand_out_of_reach_stretches_the_arm_straight_at_it()
    {
        double Side(LimbElement l) => Math.Sign((l.Tip.X - l.Root.X) * (l.Joint.Y - l.Root.Y) - (l.Tip.Y - l.Root.Y) * (l.Joint.X - l.Root.X));
        var arm = Arm();
        foreach (var target in new[] { new Point2D(10, 15), new Point2D(20, 5), new Point2D(35, 22) })
            Assert.Equal(Side(arm), Side(LimbEditing.Reach(arm, target)));

        var straight = LimbEditing.Reach(arm, new Point2D(120, 20));
        Same(new Point2D(40, 20), straight.Tip);
        Same(new Point2D(30, 20), straight.Joint);
        // Straight out isn't a dead end: it bends again.
        Same(new Point2D(32, 24), LimbEditing.Reach(straight, new Point2D(32, 24)).Tip);
    }

    [Fact]
    public void Dragging_the_elbow_swings_the_whole_arm_with_its_bend_kept()
    {
        var swung = LimbEditing.Swing(Arm(), new Point2D(20, 50));

        Same(new Point2D(20, 30), swung.Joint);
        Same(new Point2D(10, 30), swung.Tip);
    }

    [Fact]
    public void Length_and_thickness_change_without_moving_the_shoulder()
    {
        var arm = Arm(30);
        var root = LimbEditing.Baked(arm).Root;

        var longer = LimbEditing.SetLength(arm, 50);
        Assert.Equal(50, LimbEditing.Length(longer), 6);
        Same(root, LimbEditing.Baked(longer).Root);

        var thicker = LimbEditing.SetForm(arm, arm.Form with { ThicknessMm = 8 });
        Same(root, LimbEditing.Baked(thicker).Root);
        Same(LimbEditing.Baked(arm).Tip, LimbEditing.Baked(thicker).Tip);
        Assert.Equal(LimbEditing.MaxThicknessMm, LimbEditing.SetForm(arm, arm.Form with { ThicknessMm = 1e6 }).Form.ThicknessMm);
    }

    [Fact]
    public void Resizing_scales_all_of_a_limb_but_its_outline()
    {
        var arm = Arm() with { Form = new LimbForm(LimbStyle.Tube, 3, EndSizeMm: 6), Style = new ShapeStyle(ColorValue.FromHex("#000000"), null, 0.45) };
        var box = PanelElements.Bounds(arm);

        var bigger = (LimbElement)ElementEditing.Resize(arm, new Rect2D(box.Left, box.Top, box.Width * 2, box.Height * 2)).Value;

        Assert.Equal(40, LimbEditing.Length(bigger), 6);
        Assert.Equal(6, bigger.Form.ThicknessMm, 6);
        Assert.Equal(12, bigger.Form.EndSizeMm!.Value, 6);
        Assert.Equal(0.45, bigger.Style.StrokeWidthMm);
        var now = PanelElements.Bounds(bigger);
        Assert.Equal(box.Left, now.Left, 6);
        Assert.Equal(box.Top, now.Top, 6);
        Assert.Equal(box.Width * 2, now.Width, 6);
    }

    [Fact]
    public void Flipping_mirrors_in_place_and_back_again()
    {
        var arm = Arm(20);
        var flipped = LimbEditing.Flip(arm);
        Assert.True(flipped.Flipped);
        Assert.Equal(-20, flipped.Rotation);
        Assert.Equal(PanelElements.VisualBounds(arm).MidX, PanelElements.VisualBounds(flipped).MidX, 6);
        var back = LimbEditing.Flip(flipped);
        Same(arm.Tip, back.Tip);
        Assert.False(back.Flipped);

        var face = Face("eyes") with { Rotation = 20 };
        Assert.Equal(face, FaceEditing.Flip(FaceEditing.Flip(face)));
    }

    [Fact]
    public void They_group_move_and_scale_with_what_they_are_on()
    {
        var sun = ShapeEditing.Ellipse(new Rect2D(20, 20, 40, 40), new ShapeStyle(null, ColorValue.FromHex("#ffd23f"), 0), ElementLayer.Foreground).Value;
        var face = FaceEditing.Place(new Rect2D(20, 20, 40, 40), new Dictionary<string, string> { ["eyes"] = "round" }, ElementLayer.Foreground);
        var group = new GroupElement(ElementId.New(), ElementLayer.Foreground, [sun, face, Arm()]);

        var moved = (GroupElement)ElementEditing.Move(group, 5, 6);
        Assert.Equal(face.Bounds.X + 5, ((FaceElement)moved.Children[1]).Bounds.X, 6);
        Same(new Point2D(25, 26), ((LimbElement)moved.Children[2]).Root);

        var box = PanelElements.Bounds(group);
        var doubled = (GroupElement)ElementEditing.Resize(group, new Rect2D(box.Left, box.Top, box.Width * 2, box.Height * 2)).Value;
        Assert.Equal(face.Bounds.Width * 2, ((FaceElement)doubled.Children[1]).Bounds.Width, 6);
        Assert.Equal(40, LimbEditing.Length((LimbElement)doubled.Children[2]), 6);
    }
}

using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Tests;

/// <summary>The partly turned view (<see cref="ViewAngle.ThreeQuarter"/>, "Turned"): the front's figure turned towards +x (<see cref="FigureTurn"/>).</summary>
public class TurnedFigureTests
{
    private static readonly ModuleShape Block = new(PanelShapes.Rectangle(new Rect2D(0, 0, 1, 1)).Anchors);

    private static readonly ModularBody Creature = new(new ShapeModule(Block, 0.25, 0.25), new ShapeModule(Block, 0.3, 0.35), new LimbModule(LimbStyle.Tube, 0.3, 0.07), new LimbModule(LimbStyle.Tube, 0.3, 0.08));

    private static BodyFigure Turned(BodyShape body, PoseData? pose = null) => BodyRig.Build(body, ViewAngle.ThreeQuarter, null, pose);

    private static PoseData Pose(params BoneRotation[] rotations) => new(ViewAngle.ThreeQuarter, rotations, []);

    /// <summary>One number out of all a figure's coordinates, each weighted by where it comes, so any of them moving shows.</summary>
    private static double Fingerprint(BodyFigure figure)
    {
        double sum = 0;
        var n = 0;
        void Add(double value) => sum += value * (1 + n++ % 97);
        foreach (var bone in figure.Layout.Bones)
        {
            Add(bone.Position.X);
            Add(bone.Position.Y);
        }
        foreach (var layer in figure.Layers)
        {
            Add((int)layer.Kind);
            Add(layer.Seams.Count);
            var points = (layer.Torso ?? []).Concat((layer.Shapes ?? []).SelectMany(s => s.Anchors).Select(a => a.Point))
                .Concat(layer.Capsules.SelectMany(c => new[] { c.From, c.To, new Point2D(c.FromRadius, c.ToRadius) }))
                .Concat(layer.Ellipses.SelectMany(e => new[] { e.Center, new Point2D(e.RadiusX, e.RadiusY) }));
            foreach (var p in points)
            {
                Add(p.X);
                Add(p.Y);
            }
        }
        return sum;
    }

    [Fact]
    public void The_front_and_side_figures_are_what_they_were_before_there_was_a_turned_one()
    {
        double Sum(ViewAngle view) =>
            BodyPresets.All.Sum(p => Fingerprint(BodyRig.Build(BodyPresets.Shape(p), view))) + Fingerprint(ModularRig.Build(Creature, view));

        Assert.Equal(15664.557059, Sum(ViewAngle.Front), 5);
        Assert.Equal(7191.348833, Sum(ViewAngle.Profile), 5);
    }

    public static TheoryData<BodyPreset> Bodies() => new(BodyPresets.All.ToArray());

    [Theory]
    [MemberData(nameof(Bodies))]
    public void It_is_as_tall_as_from_the_front_and_as_wide_as_something_in_between(BodyPreset preset)
    {
        var body = BodyPresets.Shape(preset);
        var (front, turned, side) = (BodyRig.Build(body), Turned(body), BodyRig.Build(body, ViewAngle.Profile));

        Assert.Equal(ViewAngle.ThreeQuarter, turned.Angle);
        Assert.Equal(front.Extent.Height, turned.Extent.Height, 6);
        Assert.InRange(turned.Extent.Width, side.Regions.Torso.RestOutline.Max(p => p.X) - side.Regions.Torso.RestOutline.Min(p => p.X), front.Extent.Width);
        // The feet point the way it faces; the arms and legs are closer in.
        Assert.True(turned.Regions.RightFoot.Center.X > turned.Regions.RightLeg.Lower.To.X);
        Assert.True(turned.Regions.LeftFoot.Center.X > turned.Regions.LeftLeg.Lower.To.X);
        double Apart(BodyFigure f, Func<FigureRegions, double> left, Func<FigureRegions, double> right) => left(f.Regions) - right(f.Regions);
        Assert.InRange(Apart(turned, r => r.LeftLeg.Lower.To.X, r => r.RightLeg.Lower.To.X), 0.001, Apart(front, r => r.LeftLeg.Lower.To.X, r => r.RightLeg.Lower.To.X));
        Assert.InRange(Apart(turned, r => r.LeftArm.Lower.To.X, r => r.RightArm.Lower.To.X), 0.001, Apart(front, r => r.LeftArm.Lower.To.X, r => r.RightArm.Lower.To.X));
    }

    [Fact]
    public void The_far_arm_hangs_behind_the_body_and_comes_in_front_when_its_hand_is_brought_in_over_it()
    {
        var hanging = Turned(BodyShape.Default);
        Assert.True(hanging.IsFarArmBehind);
        Assert.Equal(FigureLayerKind.LeftArm, hanging.Layers.First(l => l.Kind != FigureLayerKind.Back).Kind);
        Assert.Equal(FigureLayerKind.RightArm, hanging.Layers.Last(l => l.Kind != FigureLayerKind.Front).Kind); // the near one is in front

        // Upper arm out and forearm folded back in across the chest.
        var folded = Turned(BodyShape.Default, Pose(new BoneRotation(HumanoidBone.LeftUpperArm, -40), new BoneRotation(HumanoidBone.LeftLowerArm, 130)));
        Assert.False(folded.IsFarArmBehind);
        Assert.True(folded.Layers.ToList().FindIndex(l => l.Kind == FigureLayerKind.LeftArm) > folded.Layers.ToList().FindIndex(l => l.Kind == FigureLayerKind.Torso));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Taken_apart_in_its_usual_order_every_part_stays_where_it_was(bool fromShapes)
    {
        var figure = fromShapes ? ModularRig.Build(Creature, ViewAngle.ThreeQuarter) : Turned(BodyShape.Default);
        var divided = figure.Divided(figure.UsualOrder);

        static IEnumerable<FigureLayerKind> Drawn(BodyFigure f) => f.Layers.Select(l => l.Kind).Where(k => k is not (FigureLayerKind.Back or FigureLayerKind.Front));
        Assert.Equal(Drawn(figure), Drawn(divided));
    }

    [Fact]
    public void A_body_built_from_shapes_turns_too()
    {
        var (front, turned) = (ModularRig.Build(Creature), ModularRig.Build(Creature, ViewAngle.ThreeQuarter));

        Assert.Equal(ViewAngle.ThreeQuarter, turned.Angle);
        Assert.Equal(front.Extent.Height, turned.Extent.Height, 2);
        Assert.True(turned.Extent.Width < front.Extent.Width);
        Assert.True(turned.IsFarArmBehind);
        var (wide, narrow) = (ModularRig.FrameOf(Creature, ModulePart.Torso)!.Value, ModularRig.FrameOf(Creature, ModulePart.Torso, ViewAngle.ThreeQuarter)!.Value);
        Assert.Equal(ModularRig.WidthShown(ModulePart.Torso, ViewAngle.ThreeQuarter), narrow.Width / wide.Width, 6);
        Assert.Equal(1, ModularRig.WidthShown(ModulePart.Torso, ViewAngle.Profile));
    }

    [Fact]
    public void The_face_slides_the_way_it_turns_and_stays_on_the_head()
    {
        // Across a head and just past it: always onwards (nothing folds over), what's outside where it was.
        var steps = Enumerable.Range(-20, 41).Select(i => FigureTurn.Across(i / 20.0 * FigureTurn.Edge, FigureTurn.FacePush)).ToList();
        Assert.Equal(-FigureTurn.Edge, steps[0], 6);
        Assert.Equal(FigureTurn.Edge, steps[^1], 6);
        Assert.Equal(1.5, FigureTurn.Across(1.5, FigureTurn.FacePush));
        Assert.All(steps.Zip(steps.Skip(1)), pair => Assert.True(pair.Second > pair.First));
        Assert.True(FigureTurn.Across(0, FigureTurn.FacePush) > 0.2);
        Assert.True(FigureTurn.Squeeze(0.4, FigureTurn.FacePush) < FigureTurn.Squeeze(-0.4, FigureTurn.FacePush), "the far eye is the narrower one");
    }

    [Fact]
    public void Its_limbs_are_called_near_and_far_as_side_on()
    {
        Assert.Equal("Near arm", BodyParts.Label(BodyPart.RightArm, ViewAngle.ThreeQuarter, mirrored: false));
        Assert.Equal("Near arm", BodyParts.Label(BodyPart.RightArm, ViewAngle.ThreeQuarter, mirrored: true));
        Assert.Equal("Far leg", BodyParts.Label(BodyPart.LeftLeg, ViewAngle.ThreeQuarter, mirrored: false));
        Assert.Equal("Arm on the left", BodyParts.Label(BodyPart.RightArm, ViewAngle.Front, mirrored: false));
    }

    [Fact]
    public void The_saved_view_is_the_value_the_format_always_had()
    {
        var json = ProjectJson.Serialize(Pose());

        Assert.Contains("\"viewAngle\": \"threeQuarter\"", json);
        Assert.Equal(ViewAngle.ThreeQuarter, ProjectJson.Deserialize<PoseData>(json).ViewAngle);
    }
}

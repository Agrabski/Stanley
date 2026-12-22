using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;
using Stanley.StickerLibrary;

namespace Stanley.Editing.Tests;

/// <summary>A pose kept from one character and put on another (docs/asset-packs.md §10.5): the same gesture, standing on the floor.</summary>
public class KeptPosesTests
{
    private static readonly CharacterDefinition Alice = CharacterDefinition.Create("Alice");

    private static CharacterInstance Placed(CharacterDefinition character, ViewAngle angle = ViewAngle.Front, bool mirrored = false) =>
        new(character.Id, new CharacterPlacement(new Point2D(100, 200), 100, mirrored), null, new PoseData(angle, [], []), null);

    /// <summary>Alice kneeling on one knee, side on, looking back at the reader, laughing.</summary>
    private static CharacterInstance Kneeling()
    {
        var posed = CharacterPosing.MoveHips(Alice, Placed(Alice, ViewAngle.Profile), new Point2D(3, 22));
        posed = CharacterPosing.Lean(Alice, posed, new Point2D(125, 140));
        posed = CharacterPosing.Reach(Alice, posed, Limb.RightArm, new Point2D(140, 110), -1);
        return posed with { Pose = posed.Pose with { HeadView = new HeadView(ViewAngle.ThreeQuarter, true), Expression = new() { ["mouth"] = "grin" } } };
    }

    private static Pose Keep(CharacterInstance instance) => KeptPoses.ToKeep(Alice, instance, PoseId.FromValue("pose000001"), "Pose");

    private static IEnumerable<CharacterDefinition> Bodies() =>
        BodyPresets.All.Select(p => CharacterDefinition.Create(p.ToString(), BodyPresets.Shape(p)))
            .Concat(CreaturePresets.All.Select(p => CharacterDefinition.Create(p.Name) with { Modules = p.Body }));

    private static double Lift(CharacterDefinition character, CharacterInstance instance)
    {
        double Lowest(CharacterInstance c) => new[] { Limb.LeftLeg, Limb.RightLeg }.Where(l => CharacterPosing.Limbs(character, c).Contains(l))
            .Max(l => Math.Max(CharacterPosing.EndPoint(character, c, l).Y, CharacterPosing.BendPoint(character, c, l).Y));
        return (Lowest(CharacterPosing.ResetPose(instance)) - Lowest(instance)) / instance.Placement.UnitHeightMm / CharacterRig.Height(character);
    }

    [Fact]
    public void Whoever_was_posed_gets_exactly_the_pose_back_the_head_and_face_too()
    {
        var kneeling = Kneeling();
        var kept = Keep(kneeling);
        Assert.Same(kneeling.Pose, kept.Data);
        var back = KeptPoses.Apply(Alice, Placed(Alice, mirrored: true), kept);
        Assert.Equal(ProjectJson.Serialize(kept), ProjectJson.Serialize(kept with { Data = back.Pose }));
        Assert.True(back.Placement.Mirrored); // facing the way it faced
        Assert.True(KeptPoses.IsIn(Alice, back, kept));
        Assert.False(KeptPoses.IsIn(Alice, Placed(Alice), kept));

        // And through its file.
        var read = ProjectJson.Deserialize<Pose>(ProjectJson.Serialize(kept));
        Assert.Equal(new HeadView(ViewAngle.ThreeQuarter, true), KeptPoses.Apply(Alice, Placed(Alice), read).Pose.HeadView);
    }

    [Fact]
    public void Every_body_makes_the_same_gesture_with_its_feet_on_the_floor()
    {
        var poses = PosePresets.All.SelectMany(p => new[] { ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile }.Select(v => PosePresets.Apply(Alice, Placed(Alice, v), p, v))).Append(Kneeling()).ToList();
        foreach (var body in Bodies())
        foreach (var posed in poses)
        {
            var taken = KeptPoses.Apply(body, Placed(body), Keep(posed));
            Assert.Equal(posed.Pose.BoneRotations, taken.Pose.BoneRotations);
            Assert.Equal(posed.Pose.ViewAngle, taken.Pose.ViewAngle);
            if (CharacterPosing.Limbs(body, taken).Any(l => l is Limb.LeftLeg or Limb.RightLeg))
            {
                Assert.Equal(0, Lift(Alice, posed) - Lift(body, taken), 0.004);
            }
        }
    }

    [Fact]
    public void Someone_in_the_air_stays_there()
    {
        // Both legs drawn up under a body that isn't lowered.
        var jump = Placed(Alice, ViewAngle.Profile) with
        {
            Pose = new PoseData(ViewAngle.Profile, [new(HumanoidBone.LeftUpperLeg, -40), new(HumanoidBone.LeftLowerLeg, 80), new(HumanoidBone.RightUpperLeg, -40), new(HumanoidBone.RightLowerLeg, 80)], [])
        };
        var kept = Keep(jump);
        Assert.InRange(kept.Lift!.Value, 0.05, 0.3);
        var child = CharacterDefinition.Create("Bo", BodyPresets.Shape(BodyPreset.Child));
        Assert.Equal(kept.Lift.Value, Lift(child, KeptPoses.Apply(child, Placed(child), kept)), 0.004);
    }

    /// <summary>A leap by somebody long-legged, the knees up by the chest: short legs drawn up as far don't lift the feet nearly as high, so the hips have to go up instead.</summary>
    [Fact]
    public void A_leap_is_as_high_whoever_takes_it_over()
    {
        var hero = CharacterDefinition.Create("Hero", BodyPresets.Shape(BodyPreset.Heroic));
        var leap = CharacterPosing.MoveHips(hero, Placed(hero, ViewAngle.Profile), new Point2D(0, -20));
        leap = leap with { Pose = leap.Pose with { BoneRotations = [new(HumanoidBone.LeftUpperLeg, -130), new(HumanoidBone.LeftLowerLeg, 100), new(HumanoidBone.RightUpperLeg, -130), new(HumanoidBone.RightLowerLeg, 100)] } };
        var kept = KeptPoses.ToKeep(hero, leap, PoseId.FromValue("pose000002"), "Leap");
        Assert.InRange(kept.Lift!.Value, 0.35, 0.6);
        foreach (var body in Bodies())
            Assert.Equal(kept.Lift.Value, Lift(body, KeptPoses.Apply(body, Placed(body), kept)), 0.01);
    }

    [Fact]
    public void On_the_floor_the_file_says_nothing_about_it() => Assert.DoesNotContain("lift", ProjectJson.Serialize(Keep(PosePresets.Apply(Alice, Placed(Alice), PosePresets.Get(PosePreset.Wave)))), StringComparison.Ordinal);

    [Fact]
    public void Without_legs_there_is_nothing_to_sink_on()
    {
        var ghost = Alice with { Modules = CreaturePresets.Default with { Legs = null } };
        Assert.Null(KeptPoses.Apply(ghost, Placed(ghost), Keep(PosePresets.Apply(Alice, Placed(Alice), PosePresets.Get(PosePreset.Crouch)))).Pose.HipsShift);
    }

    [Fact]
    public void A_pose_kept_without_a_face_leaves_the_one_there_is()
    {
        var sad = Placed(Alice) with { Pose = new PoseData(ViewAngle.Front, [], new() { ["mouth"] = "frown" }) };
        var wave = PosePresets.Apply(Alice, Placed(Alice), PosePresets.Get(PosePreset.Wave));
        Assert.Equal("frown", KeptPoses.Apply(Alice, sad, Keep(wave)).Pose.Expression["mouth"]);
        Assert.Equal("grin", KeptPoses.Apply(Alice, sad, Keep(Kneeling())).Pose.Expression["mouth"]);
    }

    [Fact]
    public void A_ready_made_pose_is_nobody_s_own_until_something_is_added()
    {
        Assert.False(KeptPoses.IsOwn(Alice, Placed(Alice)));
        Assert.False(KeptPoses.IsOwn(Alice, Placed(Alice) with { Pose = new PoseData(ViewAngle.Front, [], new() { ["mouth"] = "grin" }) })); // a face alone is no pose
        foreach (var preset in PosePresets.All)
        {
            var posed = PosePresets.Apply(Alice, Placed(Alice), preset);
            Assert.False(KeptPoses.IsOwn(Alice, posed), preset.Name);
            Assert.False(KeptPoses.IsOwn(Alice, CharacterPosing.MirrorPose(posed)), preset.Name);
        }
        var sitting = PosePresets.Apply(Alice, Placed(Alice), PosePresets.Get(PosePreset.Sit));
        Assert.True(KeptPoses.IsOwn(Alice, sitting with { Pose = sitting.Pose with { HeadView = new HeadView(ViewAngle.Front) } }));
        Assert.True(KeptPoses.IsOwn(Alice, sitting with { Pose = sitting.Pose with { Expression = new() { ["mouth"] = "frown" } } }));
        Assert.True(KeptPoses.IsOwn(Alice, Kneeling()));
    }
}

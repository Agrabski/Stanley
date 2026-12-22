using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.Editing.Tests;

/// <summary>Turning a placed character's head apart from its body: directions on the page, and what keeps it.</summary>
public class HeadTurningTests
{
    private static readonly CharacterDefinition Alice = CharacterDefinition.Create("Alice");

    private static CharacterInstance Placed(ViewAngle angle = ViewAngle.Front, bool mirrored = false) =>
        new(Alice.Id, new CharacterPlacement(new Point2D(100, 200), 100, mirrored), null, new PoseData(angle, [], []), null);

    [Fact]
    public void A_direction_is_the_pages_whichever_way_the_character_stands_and_flipping_takes_the_head_along()
    {
        foreach (var mirrored in new[] { false, true })
        foreach (var direction in Enum.GetValues<HeadDirection>())
        {
            var looking = HeadTurning.Look(Placed(ViewAngle.Profile, mirrored), direction);
            Assert.Equal(direction, HeadTurning.DirectionOf(looking));
            var flipped = Assert.IsType<HeadDirection>(HeadTurning.DirectionOf(CharacterPlacementEditing.Flip(looking)));
            Assert.Equal((int)HeadDirection.Right - (int)direction, (int)flipped);
        }
        Assert.Equal(new HeadView(ViewAngle.Profile, true), HeadTurning.Look(Placed(), HeadDirection.Left).Pose.HeadView);
        Assert.Equal(new HeadView(ViewAngle.Front), HeadTurning.Look(Placed(mirrored: true), HeadDirection.Reader).Pose.HeadView);
    }

    [Fact]
    public void With_the_body_again_nothing_is_left_of_it()
    {
        var start = Placed(ViewAngle.Profile);
        Assert.Null(HeadTurning.DirectionOf(start));
        Assert.Same(start, HeadTurning.Look(start, null));
        Assert.Equal(start, HeadTurning.Look(HeadTurning.Look(start, HeadDirection.Reader), null));
    }

    [Fact]
    public void Turning_the_body_a_gallery_pose_a_reset_and_dragging_leave_the_head_looking_where_it_looked()
    {
        var start = HeadTurning.Look(Placed(ViewAngle.Profile), HeadDirection.PartlyLeft);
        var head = start.Pose.HeadView;

        Assert.Equal(head, CharacterPosing.Turn(Alice, start, ViewAngle.Front).Pose.HeadView);
        Assert.Equal(head, CharacterPosing.Turn(Alice, start, ViewAngle.ThreeQuarter).Pose.HeadView);
        foreach (var preset in PosePresets.All)
            Assert.Equal(head, PosePresets.Apply(Alice, start, preset).Pose.HeadView);
        Assert.Equal(head, CharacterPosing.TiltHead(Alice, start, new Point2D(110, 100)).Pose.HeadView);
        var sitting = PosePresets.Apply(Alice, start, PosePresets.Get(PosePreset.Sit));
        Assert.Equal(head, CharacterPosing.ResetPose(sitting).Pose.HeadView);
        // And a pose is the pose it is whichever way the head looks.
        Assert.Equal(PosePresets.Recognize(Alice, sitting with { Pose = sitting.Pose with { HeadView = null } }), PosePresets.Recognize(Alice, sitting));
    }

    [Fact]
    public void Mirroring_a_pose_seen_from_the_front_has_the_head_look_the_other_way()
    {
        var left = HeadTurning.Look(Placed(), HeadDirection.Left);
        var mirrored = CharacterPosing.MirrorPose(left);
        Assert.Equal(HeadDirection.Right, HeadTurning.DirectionOf(mirrored));
        Assert.Equal(left.Pose.HeadView, CharacterPosing.MirrorPose(mirrored).Pose.HeadView);

        // From the side it's the arms and legs that swap; what faces where stays.
        var side = HeadTurning.Look(Placed(ViewAngle.Profile), HeadDirection.Left);
        Assert.Equal(HeadDirection.Left, HeadTurning.DirectionOf(CharacterPosing.MirrorPose(side)));
        Assert.Equal(HeadDirection.Reader, HeadTurning.DirectionOf(CharacterPosing.MirrorPose(HeadTurning.Look(Placed(), HeadDirection.Reader))));
    }
}

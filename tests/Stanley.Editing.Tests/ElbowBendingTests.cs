using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.StickerLibrary;

namespace Stanley.Editing.Tests;

/// <summary>
/// #188: bending an arm at the elbow by dragging its dots - reported on a character built from
/// shapes, partly turned, and true of the mannequin and of every view. A straight arm brought
/// in bent its elbow across the chest; an elbow pulled about took the whole straight arm with
/// it; and an elbow bent the wrong way couldn't be put right.
/// </summary>
public class ElbowBendingTests
{
    private static readonly CharacterDefinition Mannequin = CharacterDefinition.Create("Alice");
    private static readonly CharacterDefinition Shapes = CharacterDefinition.Create("Bob") with { Modules = CreaturePresets.Default };

    private static CharacterDefinition Character(bool shapes) => shapes ? Shapes : Mannequin;

    private static CharacterInstance Placed(CharacterDefinition character, ViewAngle angle, bool mirrored = false) =>
        new(character.Id, new CharacterPlacement(new Point2D(100, 200), 100, mirrored), null, new PoseData(angle, [], []), null);

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Point2D Root(CharacterDefinition character, CharacterInstance instance, Limb limb) =>
        instance.Placement.ToPage(CharacterPosing.Figure(character, instance).Layout.Bones.First(b => b.Bone == CharacterPosing.Chain(limb).Root).Position);

    private static Point2D Between(Point2D a, Point2D b, double t) => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    /// <summary>How far the elbow or knee is to the figure's +x of the line from the shoulder or hip to the hand or foot (figure units; mirroring undone).</summary>
    private static double JointAhead(CharacterDefinition character, CharacterInstance instance, Limb limb)
    {
        var figure = instance.Placement.ToFigure(CharacterPosing.BendPoint(character, instance, limb));
        var root = instance.Placement.ToFigure(Root(character, instance, limb));
        var end = instance.Placement.ToFigure(CharacterPosing.EndPoint(character, instance, limb));
        var t = Math.Abs(end.Y - root.Y) < 1e-9 ? 0.5 : (figure.Y - root.Y) / (end.Y - root.Y);
        return figure.X - (root.X + (end.X - root.X) * t);
    }

    /// <summary>How straight the limb is: 1 at its full length, less the more it's bent.</summary>
    private static double Extension(CharacterDefinition character, CharacterInstance instance, Limb limb)
    {
        var (root, joint, end) = (Root(character, instance, limb), CharacterPosing.BendPoint(character, instance, limb), CharacterPosing.EndPoint(character, instance, limb));
        return Distance(root, end) / (Distance(root, joint) + Distance(joint, end));
    }

    /// <summary>One whole drag of a hand or foot, as the page does it: the bend read when it's grabbed, then held through every pointer position.</summary>
    private static CharacterInstance DragEnd(CharacterDefinition character, CharacterInstance start, Limb limb, params Point2D[] pointer)
    {
        var bend = CharacterPosing.GrabbedBend(character, start, limb);
        var posed = start;
        foreach (var at in pointer)
            posed = CharacterPosing.Drag(character, start, limb, at, ref bend);
        return posed;
    }

    /// <summary>Which way (figure x) the limb's joint should stick out when it's bent from straight: out from the body from the front, back (elbows) or forward (knees) side on, and partly turned the near elbow back, the far one ahead, knees forward.</summary>
    private static int Natural(Limb limb, ViewAngle angle)
    {
        var leg = limb is Limb.LeftLeg or Limb.RightLeg;
        var left = limb is Limb.LeftArm or Limb.LeftLeg;
        return angle switch
        {
            ViewAngle.Profile => leg ? 1 : -1,
            ViewAngle.ThreeQuarter when leg => 1,
            _ => left ? 1 : -1
        };
    }

    public static TheoryData<bool, ViewAngle, Limb, bool> Limbs()
    {
        var data = new TheoryData<bool, ViewAngle, Limb, bool>();
        foreach (var shapes in new[] { true, false })
            foreach (var angle in Enum.GetValues<ViewAngle>())
                foreach (var limb in Enum.GetValues<Limb>())
                    foreach (var mirrored in new[] { false, true })
                        data.Add(shapes, angle, limb, mirrored);
        return data;
    }

    public static TheoryData<bool, ViewAngle, Limb, bool> ArmsNotSideOn()
    {
        var data = new TheoryData<bool, ViewAngle, Limb, bool>();
        // Side on an elbow only ever bends back, whichever way the hand went: nothing to choose.
        foreach (var row in Limbs().Where(r => r.Data.Item3 is Limb.LeftArm or Limb.RightArm && r.Data.Item2 != ViewAngle.Profile))
            data.Add(row);
        return data;
    }

    [Theory]
    [MemberData(nameof(Limbs))]
    public void A_straight_limb_brought_in_bends_the_way_a_body_does(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, end) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var target = Between(end, root, 0.3);

        var posed = DragEnd(character, standing, limb, target);

        Assert.True(Distance(CharacterPosing.EndPoint(character, posed, limb), target) < 0.05, "the hand or foot is where it was dragged");
        Assert.True(Extension(character, posed, limb) < 0.75, "bent, as far as the reach asks");
        Assert.True(JointAhead(character, posed, limb) * Natural(limb, angle) > 0.01, $"the joint sticks out the natural way ({JointAhead(character, posed, limb)})");
    }

    [Theory]
    [MemberData(nameof(ArmsNotSideOn))]
    public void A_straight_arm_raised_past_the_shoulder_and_then_brought_in_still_bends_its_elbow_the_natural_way(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, end) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var length = Distance(root, end);
        // Out past its reach, level with the shoulder and then well above it; then in, to a hand above the shoulder.
        var away = end.X >= root.X ? 1 : -1;
        var level = new Point2D(root.X + away * 2 * length, root.Y);
        var above = new Point2D(root.X + away * 0.3 * length, root.Y - 2 * length);
        var target = new Point2D(root.X + away * 0.2 * length, root.Y - 0.6 * length);

        var posed = DragEnd(character, standing, limb, level, above, target);

        Assert.True(Distance(CharacterPosing.EndPoint(character, posed, limb), target) < 0.05);
        Assert.True(JointAhead(character, posed, limb) * Natural(limb, angle) > 0.01, $"the elbow sticks out the natural way ({JointAhead(character, posed, limb)})");
    }

    [Theory]
    [MemberData(nameof(Limbs))]
    public void A_bent_limb_keeps_its_bend_through_one_drag_after_another_and_only_straightens_as_far_as_the_reach_asks(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, end) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var length = Distance(root, end);
        var posed = DragEnd(character, standing, limb, Between(end, root, 0.4));
        var side = Math.Sign(JointAhead(character, posed, limb));

        // Up and down and about, each a drag of its own, all well within reach.
        foreach (var (dx, dy) in new[] { (0.0, -0.1), (0.0, 0.2), (0.1, -0.05), (-0.15, -0.1), (0.05, 0.1) })
        {
            var from = CharacterPosing.EndPoint(character, posed, limb);
            var target = new Point2D(from.X + dx * length, from.Y + dy * length);
            var reach = Distance(root, target) / length;
            Assert.True(reach < 0.95, "the test's own targets stay in reach");

            posed = DragEnd(character, posed, limb, Between(from, target, 0.5), target);

            Assert.True(Distance(CharacterPosing.EndPoint(character, posed, limb), target) < 0.05, "the hand or foot is on the pointer");
            Assert.Equal(reach, Extension(character, posed, limb), 2);
            Assert.Equal(side, Math.Sign(JointAhead(character, posed, limb)));
        }
    }

    [Theory]
    [MemberData(nameof(ArmsNotSideOn))]
    public void An_elbow_bent_the_wrong_way_is_put_right_by_pulling_the_hand_out_straight_and_bringing_it_back(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, end) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var target = Between(end, root, 0.3);
        var natural = DragEnd(character, standing, limb, target);
        var wrong = CharacterPosing.Reach(character, standing, limb, target, -CharacterPosing.BendSign(character, natural, limb));
        Assert.True(JointAhead(character, wrong, limb) * Natural(limb, angle) < 0);

        // Just moved about, it stays as it is: the joint never snaps over.
        var nudged = DragEnd(character, wrong, limb, new Point2D(target.X + 1, target.Y - 1));
        Assert.True(JointAhead(character, nudged, limb) * Natural(limb, angle) < 0);

        var far = new Point2D(root.X + (end.X - root.X) * 3, root.Y + (end.Y - root.Y) * 3);
        var back = DragEnd(character, wrong, limb, far, target);

        Assert.True(Distance(CharacterPosing.EndPoint(character, back, limb), target) < 0.05);
        Assert.True(JointAhead(character, back, limb) * Natural(limb, angle) > 0.01);

        // Left straight, the next grab bends it the natural way too.
        var straight = DragEnd(character, wrong, limb, far);
        Assert.Equal(0, CharacterPosing.GrabbedBend(character, straight, limb));
        var again = DragEnd(character, straight, limb, target);
        Assert.True(JointAhead(character, again, limb) * Natural(limb, angle) > 0.01);
    }

    [Theory]
    [MemberData(nameof(Limbs))]
    public void Pulling_the_elbow_or_knee_of_a_straight_limb_bends_it_there_and_the_hand_or_foot_stays_about_where_it_was(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var root = Root(character, standing, limb);
        var rest = CharacterPosing.EndPoint(character, standing, limb);
        var length = Distance(root, rest);
        // A straight arm held out and up (a leg out and down): the case reported.
        var away = limb is Limb.LeftArm or Limb.LeftLeg ? 1 : -1;
        var held = CharacterPosing.Reach(character, standing, limb, new Point2D(root.X + away * 2 * length, root.Y + (limb is Limb.LeftArm or Limb.RightArm ? -1 : 1) * length), 1);
        Assert.True(Extension(character, held, limb) > 0.999);
        var (joint, end) = (CharacterPosing.BendPoint(character, held, limb), CharacterPosing.EndPoint(character, held, limb));
        var upper = Distance(root, joint);

        var straight = 0;
        foreach (var pull in new[] { new Point2D(0, 0.5 * upper), new Point2D(0, -0.5 * upper) })
        {
            var target = new Point2D(joint.X + pull.X, joint.Y + pull.Y);

            var bent = CharacterPosing.Bend(character, held, limb, target);

            var (newJoint, newEnd) = (CharacterPosing.BendPoint(character, bent, limb), CharacterPosing.EndPoint(character, bent, limb));
            Assert.True(Distance(newJoint, joint) > 0.3 * upper, "the joint went with the pointer");
            Assert.True(Math.Abs(Math.Atan2(target.Y - root.Y, target.X - root.X) - Math.Atan2(newJoint.Y - root.Y, newJoint.X - root.X)) < 0.01, "towards where it was pulled");
            Assert.Equal(upper, Distance(root, newJoint), 2);
            Assert.Equal(Distance(joint, end), Distance(newJoint, newEnd), 2);
            if (Extension(character, bent, limb) > 0.999)
            {
                straight++; // side on, pulled the way no elbow or knee bends: the limb swings there as it is
                continue;
            }
            Assert.True(Extension(character, bent, limb) < 0.97, $"the limb is bent ({Extension(character, bent, limb)})");
            // Swung with the limb it would go twice as far as the joint; aimed back, under half as far.
            Assert.True(Distance(newEnd, end) < 0.5 * Distance(newJoint, joint), $"the hand or foot hardly moved ({Distance(newEnd, end)} for the joint's {Distance(newJoint, joint)})");
            // The forearm or shin points at where the hand or foot was.
            var cross = (end.X - newJoint.X) * (newEnd.Y - newJoint.Y) - (end.Y - newJoint.Y) * (newEnd.X - newJoint.X);
            Assert.True(Math.Abs(cross) < 0.02 * length * length);
        }
        Assert.Equal(angle == ViewAngle.Profile ? 1 : 0, straight);
    }

    [Theory]
    [MemberData(nameof(Limbs))]
    public void Dragging_the_joint_of_a_bent_limb_across_bends_it_the_other_way_with_the_hand_or_foot_where_it_was(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, rest) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var posed = DragEnd(character, standing, limb, Between(rest, root, 0.3));
        var (joint, end) = (CharacterPosing.BendPoint(character, posed, limb), CharacterPosing.EndPoint(character, posed, limb));
        // The joint's other place for the same hand: its mirror image in the line from shoulder to hand.
        var (dx, dy) = (end.X - root.X, end.Y - root.Y);
        var t = ((joint.X - root.X) * dx + (joint.Y - root.Y) * dy) / (dx * dx + dy * dy);
        var foot = new Point2D(root.X + dx * t, root.Y + dy * t);
        var mirror = new Point2D(2 * foot.X - joint.X, 2 * foot.Y - joint.Y);

        var bent = CharacterPosing.Bend(character, posed, limb, mirror);

        Assert.True(Distance(CharacterPosing.BendPoint(character, bent, limb), mirror) < 0.05, "the joint is on the pointer");
        if (angle == ViewAngle.Profile)
        {
            // Side on a knee bends forward and an elbow back, and that's all: over the other way the limb is straight.
            Assert.True(Extension(character, bent, limb) > 0.999, $"straight ({Extension(character, bent, limb)})");
            return;
        }
        Assert.True(Distance(CharacterPosing.EndPoint(character, bent, limb), end) < 0.1, "the hand or foot is where it was");
        Assert.Equal(-Math.Sign(JointAhead(character, posed, limb)), Math.Sign(JointAhead(character, bent, limb)));

        // And half way across the limb is straight, pointing at where the hand was - never folded back.
        var straight = CharacterPosing.Bend(character, posed, limb, new Point2D(root.X + dx, root.Y + dy));
        Assert.True(Extension(character, straight, limb) > 0.999);
    }

    [Theory]
    [MemberData(nameof(Limbs))]
    public void Swinging_the_joint_takes_the_whole_limb_round_as_it_is_bent(bool shapes, ViewAngle angle, Limb limb, bool mirrored)
    {
        var character = Character(shapes);
        var standing = Placed(character, angle, mirrored);
        var (root, rest) = (Root(character, standing, limb), CharacterPosing.EndPoint(character, standing, limb));
        var posed = DragEnd(character, standing, limb, Between(rest, root, 0.3));
        var joint = CharacterPosing.BendPoint(character, posed, limb);
        var quarterTurn = new Point2D(root.X - (joint.Y - root.Y), root.Y + (joint.X - root.X));

        var swung = CharacterPosing.Swing(character, posed, limb, quarterTurn);

        Assert.True(Distance(CharacterPosing.BendPoint(character, swung, limb), quarterTurn) < 0.05);
        Assert.Equal(Extension(character, posed, limb), Extension(character, swung, limb), 3);
        Assert.NotEqual(CharacterPosing.EndPoint(character, posed, limb), CharacterPosing.EndPoint(character, swung, limb));
        var (upper, lower) = CharacterPosing.Chain(limb) is var chain ? (chain.Root, chain.Middle) : default;
        Assert.Equal(posed.Pose.BoneRotations.Single(r => r.Bone == lower), swung.Pose.BoneRotations.Single(r => r.Bone == lower));
        Assert.NotEqual(posed.Pose.BoneRotations.Single(r => r.Bone == upper), swung.Pose.BoneRotations.Single(r => r.Bone == upper));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Crouching_from_standing_bends_the_knees_out_from_the_front_and_forward_when_turned(bool shapes)
    {
        var character = Character(shapes);
        foreach (var angle in Enum.GetValues<ViewAngle>())
        {
            var crouched = CharacterPosing.MoveHips(character, Placed(character, angle), new Point2D(0, 6));
            foreach (var leg in new[] { Limb.LeftLeg, Limb.RightLeg })
                Assert.True(JointAhead(character, crouched, leg) * Natural(leg, angle) > 0.01, $"{angle} {leg}: {JointAhead(character, crouched, leg)}");
        }
    }
}

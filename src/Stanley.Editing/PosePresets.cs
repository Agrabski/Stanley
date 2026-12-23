using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>Ready-made poses - one click, then adjust by dragging.</summary>
public enum PosePreset
{
    Stand,
    Wave,
    Cheer,
    Point,
    HandsOnHips,
    Shrug,
    Think,
    Crouch,
    Walk,
    Run,
    Sit
}

/// <summary>
/// Where one hand or foot goes in a preset, relative to that limb's own root (shoulder or
/// hip) in units of the limb's own length - so a preset fits any body, child or giant.
/// <paramref name="Out"/> is away from the body's centre line (front view) or forward
/// (side view); <paramref name="Down"/> grows downwards. In a front view the elbow or
/// knee bends outwards, unless <paramref name="Tucked"/> keeps it in at the body.
/// </summary>
public sealed record LimbGoal(Limb Limb, double Out, double Down, bool Tucked = false);

/// <summary>
/// A preset as one view shows it: trunk (lean, head tilt, hips shift as a fraction of
/// height) and hand/foot goals. Feet with no goal stay planted where they stand.
/// </summary>
public sealed record PoseGoals(double Lean, double HeadTilt, Point2D HipsShift, IReadOnlyList<LimbGoal> Goals)
{
    public static PoseGoals None { get; } = new(0, 0, default, []);

    /// <summary>
    /// The same pose partly turned, with the legs' parts swapped: what the near leg did the far one
    /// does, going the same way across the page ("out" is the other way for it, and so is which side of
    /// the leg is its outside), <paramref name="reach"/> times as far, with the knee bent as much. The arms stay as they are: the near one
    /// swung forwards would lie across the chest, and the far one swung back be lost behind it.
    /// </summary>
    internal PoseGoals OtherLegFirst(double reach)
    {
        LimbGoal Swapped(LimbGoal g, Limb other) =>
            new(other, -g.Out * reach, Math.Sqrt(g.Down * g.Down + g.Out * g.Out * (1 - reach * reach)), !g.Tucked);
        return this with { Goals = Goals.Select(g => g.Limb switch { Limb.LeftLeg => Swapped(g, Limb.RightLeg), Limb.RightLeg => Swapped(g, Limb.LeftLeg), _ => g }).ToList() };
    }
}

/// <summary>
/// A preset pose, drawn for both views - a flat figure can't turn one set of goals round
/// (an arm raised in front of a side-on body reads across the face from the front), so
/// each view has its own <see cref="PoseGoals"/>. <paramref name="View"/> is the view the
/// preset turns the character to, if it needs one (walking reads side on). Applying one
/// solves the goals with the same inverse kinematics as dragging, so the result is
/// ordinary pose data the user can keep adjusting. <paramref name="Turned"/> is the partly
/// turned view's own, for a pose that goes somewhere (a step, a seat); in it "out" is still
/// away from the middle, so forwards is negative for the near (right) limbs.
/// </summary>
public sealed record PosePresetDefinition(
    PosePreset Preset,
    string Name,
    ViewAngle? View,
    PoseGoals Front,
    PoseGoals Side,
    PoseGoals? Turned = null)
{
    /// <summary>One a gallery no longer gives (<see cref="PosePresets.Former"/>).</summary>
    public bool IsFormer { get; init; }

    /// <summary>A preset that looks the same from the front and the side (limb goals are "out" and "down" in either).</summary>
    public PosePresetDefinition(PosePreset preset, string name, ViewAngle? view, PoseGoals both)
        : this(preset, name, view, both, both)
    {
    }

    /// <summary>The goals for <paramref name="view"/>; partly turned, the front's unless the preset goes somewhere (<see cref="Turned"/>).</summary>
    public PoseGoals In(ViewAngle view) => view switch
    {
        ViewAngle.Profile => Side,
        ViewAngle.ThreeQuarter => Turned ?? Front,
        _ => Front
    };

    /// <summary>The view the preset is given in to a character now seen from <paramref name="current"/>: every one reads partly turned, so that's kept.</summary>
    public ViewAngle ViewFor(ViewAngle current) => current == ViewAngle.ThreeQuarter ? current : View ?? current;
}

/// <summary>The same enum-plus-static-lookup shape as <c>BodyPresets</c>.</summary>
public static class PosePresets
{
    // Front goals, then side goals. Side on, the character's right limbs are the near ones
    // (facing right). A front view has no lean (it would be a sideways bend) and can't
    // foreshorten a thigh or forearm coming towards the reader, so what goes forward side
    // on is drawn from the front by what shows of it: a lifted foot, a knee out, a bent arm.
    public static IReadOnlyList<PosePresetDefinition> All { get; } =
    [
        new(PosePreset.Stand, N("Stand"), null, PoseGoals.None),
        new(PosePreset.Wave, N("Wave"), null, new PoseGoals(0, -6, default, [new(Limb.RightArm, 0.4, -0.8)])),
        new(PosePreset.Cheer, N("Cheer"), ViewAngle.Front,
            new PoseGoals(0, 0, default, [new(Limb.RightArm, 0.45, -0.85), new(Limb.LeftArm, 0.45, -0.85)]),
            // Both arms up in front of the face, a little apart so the far one shows; leaning back, looking up.
            new PoseGoals(-4, -10, default, [new(Limb.RightArm, 0.35, -0.85), new(Limb.LeftArm, 0.15, -0.92)])),
        new(PosePreset.Point, N("Point"), null, new PoseGoals(0, 0, default, [new(Limb.RightArm, 0.98, -0.12)]), new PoseGoals(0, 0, default, [new(Limb.RightArm, 0.98, -0.12)]),
            // The way the body faces, so with the far arm.
            new PoseGoals(0, 0, default, [new(Limb.LeftArm, 0.98, -0.12)])),
        new(PosePreset.HandsOnHips, N("Hands on hips"), ViewAngle.Front,
            new PoseGoals(0, 0, default, [new(Limb.RightArm, 0.05, 0.62), new(Limb.LeftArm, 0.05, 0.62)]),
            // The hands at the hip, the elbows back.
            new PoseGoals(0, 0, default, [new(Limb.RightArm, 0.02, 0.62), new(Limb.LeftArm, 0.06, 0.62)])),
        new(PosePreset.Shrug, N("Shrug"), ViewAngle.Front,
            new PoseGoals(0, 8, default, [new(Limb.RightArm, 0.48, 0.42, Tucked: true), new(Limb.LeftArm, 0.48, 0.42, Tucked: true)]),
            // The elbows at the sides, the forearms forward, palms up.
            new PoseGoals(0, -6, default, [new(Limb.RightArm, 0.5, 0.42), new(Limb.LeftArm, 0.42, 0.45)])),
        new(PosePreset.Think, N("Think"), null,
            // The hand under the chin with the elbow tucked down in front of the chest - bent
            // outwards, the elbow would fold up over the head (#31).
            new PoseGoals(0, 10, default, [new(Limb.RightArm, -0.3, -0.03, Tucked: true), new(Limb.LeftArm, 0.05, 0.55)]),
            // The near hand up at the chin, the far arm across the waist - both in front of the body.
            new PoseGoals(0, 10, default, [new(Limb.RightArm, 0.3, -0.2), new(Limb.LeftArm, 0.3, 0.5)])),
        new(PosePreset.Crouch, N("Crouch"), null, new PoseGoals(0, 0, new Point2D(0, 0.13), [new(Limb.RightArm, 0.25, 0.7), new(Limb.LeftArm, 0.25, 0.7)])),
        new(PosePreset.Walk, N("Walk"), ViewAngle.Profile,
            // Mid-step: one foot just off the floor, the arms swinging a little.
            new PoseGoals(0, 0, default, [new(Limb.RightLeg, 0.06, 0.95), new(Limb.RightArm, 0.18, 0.9), new(Limb.LeftArm, 0.3, 0.95)]),
            new PoseGoals(3, 0, new Point2D(0, 0.012),
                [new(Limb.RightLeg, 0.3, 0.95), new(Limb.LeftLeg, -0.28, 0.95), new(Limb.RightArm, -0.3, 0.93), new(Limb.LeftArm, 0.32, 0.92)]),
            new PoseGoals(2, 0, new Point2D(0, 0.012),
                [new(Limb.RightLeg, -0.36, 0.95, Tucked: true), new(Limb.LeftLeg, -0.4, 0.94), new(Limb.RightArm, 0.2, 0.94), new(Limb.LeftArm, 0.3, 0.92)])),
        new(PosePreset.Run, N("Run"), ViewAngle.Profile,
            // Coming at the reader: off the floor, one knee up with its shin folded back under, the arms pumping the other way round.
            new PoseGoals(3, -3, new Point2D(0, 0.02), [new(Limb.RightLeg, -0.05, 0.62), new(Limb.LeftLeg, 0.25, 0.93), new(Limb.RightArm, 0.35, 0.5), new(Limb.LeftArm, 0.45, 0.1, Tucked: true)]),
            // The longest stride there is, both feet off the floor: the near leg reaching out in front, the far one
            // stretched out behind, and each arm bent and swung opposite to its leg - so all four stand clear of the body.
            new PoseGoals(18, -10, new Point2D(0, 0.02),
                [new(Limb.RightLeg, 0.7, 0.42), new(Limb.LeftLeg, -0.72, 0.62), new(Limb.RightArm, -0.55, 0.35), new(Limb.LeftArm, 0.7, 0.1)]),
            new PoseGoals(12, -6, new Point2D(0, 0.02),
                [new(Limb.RightLeg, -0.62, 0.42, Tucked: true), new(Limb.LeftLeg, -0.68, 0.64), new(Limb.RightArm, 0.55, 0.35), new(Limb.LeftArm, 0.7, 0.1, Tucked: true)])),
        new(PosePreset.Sit, N("Sit"), ViewAngle.Profile,
            // Seated with the knees apart, the shins straight down to the floor, the hands on the knees.
            new PoseGoals(0, 0, new Point2D(0, 0.12), [new(Limb.RightLeg, 0.36, 0.9), new(Limb.LeftLeg, 0.36, 0.9), new(Limb.RightArm, 0.22, 0.82), new(Limb.LeftArm, 0.22, 0.82)]),
            new PoseGoals(-4, 0, new Point2D(-0.03, 0.24),
                [new(Limb.RightLeg, 0.62, 0.5), new(Limb.LeftLeg, 0.58, 0.52), new(Limb.RightArm, 0.55, 0.55), new(Limb.LeftArm, 0.5, 0.58)]),
            // Sitting the way the body faces, the thighs short of the side view's length.
            new PoseGoals(-2, 0, new Point2D(-0.02, 0.23),
                [new(Limb.RightLeg, -0.48, 0.52, Tucked: true), new(Limb.LeftLeg, 0.44, 0.52), new(Limb.RightArm, -0.4, 0.6), new(Limb.LeftArm, 0.4, 0.66, Tucked: true)])),
    ];

    /// <summary>
    /// Presets as they once were. A comic stores the bones a preset gave, not its name, so a pose from
    /// one of these stays as it was drawn - and is still recognised (<see cref="Recognize"/>), so
    /// turning the character still gives that preset's other views.
    /// Changed a preset? Put what it was here.
    /// </summary>
    public static IReadOnlyList<PosePresetDefinition> Former { get; } =
    [
        new(PosePreset.Run, N("Run"), ViewAngle.Profile,
            new PoseGoals(0, 0, default, [new(Limb.RightLeg, 0.2, 0.62), new(Limb.RightArm, 0.28, 0.2, Tucked: true), new(Limb.LeftArm, 0.42, 0.75)]),
            new PoseGoals(14, -5, new Point2D(0, 0.03),
                [new(Limb.RightLeg, 0.5, 0.55), new(Limb.LeftLeg, -0.55, 0.72), new(Limb.RightArm, 0.5, 0.15), new(Limb.LeftArm, -0.5, 0.55)]),
            new PoseGoals(9, -4, new Point2D(0, 0.03),
                [new(Limb.RightLeg, -0.36, 0.58, Tucked: true), new(Limb.LeftLeg, -0.42, 0.74), new(Limb.RightArm, -0.62, 0.2), new(Limb.LeftArm, -0.42, 0.45, Tucked: true)])) { IsFormer = true },
        // Only for legs it crossed: the other leg goes first there now (GoalsFor).
        Get(PosePreset.Walk) with { IsFormer = true },
    ];

    public static PosePresetDefinition Get(PosePreset preset) => All.First(p => p.Preset == preset);

    /// <summary>
    /// <paramref name="instance"/> posed as <paramref name="preset"/>: turned to the view the
    /// preset needs (if any), otherwise kept; standing where it stands, facing the way it
    /// faces - and, with a head view of its own, still looking where it looked. Replaces the whole pose.
    /// </summary>
    public static CharacterInstance Apply(CharacterDefinition character, CharacterInstance instance, PosePresetDefinition preset) =>
        Apply(character, instance, preset, preset.ViewFor(instance.Pose.ViewAngle));

    /// <summary><paramref name="instance"/> posed as <paramref name="preset"/> is seen in <paramref name="view"/> - whatever view the preset would pick.</summary>
    public static CharacterInstance Apply(CharacterDefinition character, CharacterInstance instance, PosePresetDefinition preset, ViewAngle view)
    {
        var side = view == ViewAngle.Profile;
        var goals = GoalsFor(character, instance, preset, view);
        var standing = CharacterPosing.ResetPose(instance) with { Pose = instance.Pose with { ViewAngle = view, BoneRotations = [], HipsShift = null } };
        // Where the feet stand at rest - where ungoaled feet stay planted.
        var planted = new[] { Limb.LeftLeg, Limb.RightLeg }.ToDictionary(leg => leg, leg => CharacterPosing.EndPoint(character, standing, leg));

        var posed = CharacterPosing.WithRotation(standing, ProjectModel.Geometry.HumanoidBone.Spine, goals.Lean);
        posed = CharacterPosing.WithRotation(posed, ProjectModel.Geometry.HumanoidBone.Head, goals.HeadTilt);
        if (goals.HipsShift != default)
        {
            var drop = Math.Min(goals.HipsShift.Y, CharacterPosing.MaxHipsDrop(character, standing));
            posed = posed with { Pose = posed.Pose with { HipsShift = goals.HipsShift with { Y = drop } } };
        }

        foreach (var limb in Enum.GetValues<Limb>())
        {
            var goal = goals.Goals.FirstOrDefault(g => g.Limb == limb);
            if (goal is null)
            {
                if (CharacterPosing.IsLeg(limb) && posed.Pose.HipsShift is not null)
                    posed = CharacterPosing.Reach(character, posed, limb, planted[limb], Bend(character, posed, limb, side, planted[limb]));
                continue;
            }

            var (root, length) = CharacterPosing.LimbFrame(character, posed, limb);
            if (length < 1e-9)
                continue; // a limb the character hasn't got (a body built from shapes may leave one out)
            var goalY = root.Y + goal.Down * length;
            // A foot never goes below the floor it stands on (the hips may have come down a long way, as in sitting).
            if (CharacterPosing.IsLeg(limb))
                goalY = Math.Min(goalY, posed.Placement.ToFigure(planted[limb]).Y);
            var target = posed.Placement.ToPage(new Point2D(root.X + goal.Out * length * Outward(character, posed, limb), goalY));
            posed = CharacterPosing.Reach(character, posed, limb, target, Bend(character, posed, limb, side, target, goal.Tucked));
        }
        return posed;
    }

    /// <summary>How far down the legs (a fraction of their length) a partly turned stride may cross them: under this it's up by the hips, where nobody sees it.</summary>
    private const double CrossesUnseen = 0.25;

    /// <summary>
    /// The preset's goals for <paramref name="view"/>, with the other leg first where the one it
    /// steps out with would cross the legs. Partly turned, the near leg is the one behind on the
    /// page, so stepping forwards with it takes it over the far one: with hips as narrow for the
    /// legs' length as most people's that's just a stride, but short legs far apart (a body built from
    /// shapes, a chibi) come out as an X. The far leg going forwards never meets the near one.
    /// </summary>
    private static PoseGoals GoalsFor(CharacterDefinition character, CharacterInstance instance, PosePresetDefinition preset, ViewAngle view)
    {
        var goals = preset.In(view);
        if (view != ViewAngle.ThreeQuarter || preset.IsFormer
            || goals.Goals.FirstOrDefault(g => g.Limb == Limb.LeftLeg) is not { Out: < 0 } far || goals.Goals.FirstOrDefault(g => g.Limb == Limb.RightLeg) is not { Out: < 0 } near)
            return goals; // no stride
        var standing = CharacterPosing.ResetPose(instance with { Pose = instance.Pose with { ViewAngle = view } });
        var (farHip, farLength) = CharacterPosing.LimbFrame(character, standing, Limb.LeftLeg);
        var (nearHip, nearLength) = CharacterPosing.LimbFrame(character, standing, Limb.RightLeg);
        // How far the feet go past each other; the legs meet as far down as the hips' gap is of that.
        var past = -(far.Out * farLength + near.Out * nearLength);
        var gap = farHip.X - nearHip.X;
        if (gap <= past * CrossesUnseen)
            return goals;
        // The hips' gap is part of the stride now, not taken off it: it comes out as long as it was meant (on legs very far apart, half as long still).
        return goals.OtherLegFirst(Math.Max(1 - gap / past, 0.5));
    }

    /// <summary>
    /// The preset <paramref name="instance"/>'s pose is, as its view shows it - or the same
    /// preset mirrored (<see cref="CharacterPosing.MirrorPose"/>) - or null for a pose of
    /// its own (or one adjusted since). Standing at rest is <see cref="PosePreset.Stand"/>.
    /// </summary>
    public static (PosePresetDefinition Preset, bool Mirrored)? Recognize(CharacterDefinition character, CharacterInstance instance)
    {
        var view = instance.Pose.ViewAngle;
        foreach (var preset in All.Concat(Former))
        {
            var posed = Apply(character, instance, preset, view).Pose;
            if (SamePose(posed, instance.Pose))
                return (preset, false);
            if (preset.Preset != PosePreset.Stand && SamePose(CharacterPosing.MirrorPose(instance with { Pose = posed }).Pose, instance.Pose))
                return (preset, true);
        }
        return null;
    }

    /// <summary>Whether two poses put every bone the same way (to rounding) with the hips in the same place - the view and expression aside.</summary>
    private static bool SamePose(PoseData a, PoseData b)
    {
        const double degrees = 0.05, shift = 1e-6;
        double Of(PoseData pose, ProjectModel.Geometry.HumanoidBone bone) => pose.BoneRotations.LastOrDefault(r => r.Bone == bone)?.Degrees ?? 0;
        var ha = a.HipsShift ?? default;
        var hb = b.HipsShift ?? default;
        return Math.Abs(ha.X - hb.X) < shift && Math.Abs(ha.Y - hb.Y) < shift
            && a.BoneRotations.Select(r => r.Bone).Concat(b.BoneRotations.Select(r => r.Bone)).Distinct()
                .All(bone => Math.Abs(Math.IEEERemainder(Of(a, bone) - Of(b, bone), 360)) < degrees);
    }

    /// <summary>+1 or -1: which way on the figure's x axis is "out" for a limb - forward side on (the figure faces +x), away from the body's centre line from the front.</summary>
    internal static int Outward(CharacterDefinition character, CharacterInstance instance, Limb limb)
    {
        if (instance.Pose.ViewAngle == ViewAngle.Profile)
            return 1;
        if (instance.Pose.ViewAngle == ViewAngle.ThreeQuarter)
            return limb is Limb.LeftArm or Limb.LeftLeg ? 1 : -1; // whichever way a leaning trunk carries the shoulder over the narrow hips
        // Standing: a lean carries both shoulders of a narrow figure over to one side of the hips.
        var rest = CharacterPosing.Figure(character, instance).RestLayout;
        var sign = Math.Sign(CharacterPosing.Joint(rest, CharacterPosing.Chain(limb).Root).X - CharacterPosing.Joint(rest, ProjectModel.Geometry.HumanoidBone.Hips).X);
        return sign == 0 ? 1 : sign;
    }

    /// <summary>
    /// Which way a preset bends a joint: anatomical side on; in a front view whichever
    /// solution puts the elbow or knee further out from the body's centre line (elbows out
    /// on hips, knees out in a crouch) - or further in, when tucked (a shrug).
    /// </summary>
    internal static int Bend(CharacterDefinition character, CharacterInstance instance, Limb limb, bool side, Point2D target, bool tucked = false)
    {
        if (side)
            return CharacterPosing.IsLeg(limb) ? 1 : -1;

        var hips = CharacterPosing.Joint(CharacterPosing.Figure(character, instance).BaseLayout, ProjectModel.Geometry.HumanoidBone.Hips).X;
        var outward = Outward(character, instance, limb);
        var (middleBone, best, bestOut) = (CharacterPosing.Chain(limb).Middle, 1, double.MinValue);
        foreach (var sign in new[] { 1, -1 })
        {
            var tried = CharacterPosing.Reach(character, instance, limb, target, sign);
            var middle = CharacterPosing.Joint(CharacterPosing.Figure(character, tried).Layout, middleBone);
            var outness = (middle.X - hips) * outward * (tucked ? -1 : 1);
            if (outness > bestOut)
                (best, bestOut) = (sign, outness);
        }
        return best;
    }
}

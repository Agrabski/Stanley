using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;

namespace Stanley.Editing;

/// <summary>
/// Poses in My Assets (docs/asset-packs.md §10.5): a character's whole pose - every bone, the
/// view, where the head looks, the face - put on another one. Bone angles fit any body as they
/// are; what doesn't is how far the hips came down, as somebody with short legs who bends their
/// knees as far comes down less. So a kept pose also knows how far its lowest foot (or knee) is
/// off the floor, and the hips go where that is so again (as near as hips can go).
/// </summary>
public static class KeptPoses
{
    /// <summary>Less than this fraction of the height isn't seen.</summary>
    private const double Unseen = 0.002;

    /// <summary>The pose <paramref name="instance"/> is in, to keep.</summary>
    public static Pose ToKeep(CharacterDefinition character, CharacterInstance instance, PoseId id, string name) =>
        new(id, name, instance.Pose, LiftOf(character, instance) is { } lift && Math.Abs(lift) >= Unseen ? Math.Round(lift, 4) : null);

    /// <summary>
    /// <paramref name="instance"/> in a kept pose, where it stands and facing the way it faces;
    /// adjustable like any other. A pose kept without a face leaves the face it has.
    /// </summary>
    public static CharacterInstance Apply(CharacterDefinition character, CharacterInstance instance, Pose kept)
    {
        var posed = instance with { Pose = kept.Data with { Expression = HasFace(kept.Data) ? kept.Data.Expression : instance.Pose.Expression } };
        var range = BodyRig.HipsShiftRange;
        var shift = posed.Pose.HipsShift is { } s ? new Point2D(Math.Clamp(s.X, range.Left, range.Right), Math.Clamp(s.Y, range.Top, range.Bottom)) : default;
        if (LiftOf(character, posed) is { } lift)
        {
            var tooHigh = lift - (kept.Lift ?? 0);
            if (Math.Abs(tooHigh) < Unseen)
                return posed;
            shift = shift with { Y = Math.Clamp(Math.Round(shift.Y + tooHigh, 4), range.Top, range.Bottom) };
        }
        else
        {
            shift = shift with { Y = Math.Min(shift.Y, 0) }; // no legs to bend: it doesn't sink into the floor
        }
        return posed with { Pose = posed.Pose with { HipsShift = shift == default ? null : shift } };
    }

    /// <summary>Whether <paramref name="instance"/> is in the kept pose already.</summary>
    public static bool IsIn(CharacterDefinition character, CharacterInstance instance, Pose kept) =>
        ProjectJson.Serialize(kept with { Data = Apply(character, instance, kept).Pose }) == ProjectJson.Serialize(kept with { Data = instance.Pose });

    /// <summary>
    /// Whether there's anything of the user's own in the pose: not just standing, nor one of the
    /// ready-made poses, either way round, that every character has anyway.
    /// </summary>
    public static bool IsOwn(CharacterDefinition character, CharacterInstance instance) =>
        instance.Pose.HeadView is not null
        || CharacterPosing.IsPosed(instance.Pose) && (HasFace(instance.Pose) || PosePresets.Recognize(character, instance) is null);

    private static bool HasFace(PoseData pose) => pose.Expression?.Values.Any(v => v != ExpressionPresets.Neutral) == true;

    /// <summary>How far the lowest foot or knee is above where the feet are when the character just stands, as a fraction of its height; null without legs.</summary>
    private static double? LiftOf(CharacterDefinition character, CharacterInstance instance)
    {
        var figure = CharacterPosing.Figure(character, instance);
        var legs = new[] { Limb.LeftLeg, Limb.RightLeg }.Where(l => CharacterPosing.Has(figure, l) && CharacterPosing.LimbFrame(character, instance, l).Length > 1e-9).Select(CharacterPosing.Chain).ToList();
        if (legs.Count == 0)
            return null;
        var standing = CharacterPosing.Figure(character, CharacterPosing.ResetPose(instance));
        var floor = legs.Max(l => CharacterPosing.Joint(standing.Layout, l.End).Y);
        var lowest = legs.Max(l => Math.Max(CharacterPosing.Joint(figure.Layout, l.End).Y, CharacterPosing.Joint(figure.Layout, l.Middle).Y));
        return (floor - lowest) / Math.Max(CharacterRig.Height(character), 1e-6);
    }
}

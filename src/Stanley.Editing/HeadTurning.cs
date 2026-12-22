using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.Editing;

/// <summary>Where a character's head looks, as it's seen on the page - left is the page's left, whichever way the character stands.</summary>
public enum HeadDirection
{
    Left,
    PartlyLeft,
    Reader,
    PartlyRight,
    Right
}

/// <summary>
/// Turning a placed character's head apart from its body (#110, docs/turned-view.md §7). What's
/// stored (<see cref="PoseData.HeadView"/>) goes by the body, so flipping the character
/// takes the head along; what people pick is a direction on the page.
/// </summary>
public static class HeadTurning
{
    /// <summary>The head looking <paramref name="direction"/>, or - null - seen as the body is, whichever way that turns.</summary>
    public static CharacterInstance Look(CharacterInstance instance, HeadDirection? direction)
    {
        var view = direction is { } to ? ViewFor(to, instance.Placement.Mirrored) : null;
        return view == instance.Pose.HeadView ? instance : instance with { Pose = instance.Pose with { HeadView = view } };
    }

    /// <summary>Where the head was set to look; null when it goes with the body.</summary>
    public static HeadDirection? DirectionOf(CharacterInstance instance)
    {
        if (instance.Pose.HeadView is not { } head)
            return null;
        var left = head.IsMirrored() != instance.Placement.Mirrored; // an unmirrored figure faces right
        return head.Angle switch
        {
            ViewAngle.Profile => left ? HeadDirection.Left : HeadDirection.Right,
            ViewAngle.ThreeQuarter => left ? HeadDirection.PartlyLeft : HeadDirection.PartlyRight,
            _ => HeadDirection.Reader
        };
    }

    /// <summary>The view that has a head on a body that's <paramref name="mirrored"/> on the page look <paramref name="direction"/>.</summary>
    public static HeadView ViewFor(HeadDirection direction, bool mirrored)
    {
        var angle = direction switch
        {
            HeadDirection.Reader => ViewAngle.Front,
            HeadDirection.PartlyLeft or HeadDirection.PartlyRight => ViewAngle.ThreeQuarter,
            _ => ViewAngle.Profile
        };
        var flipped = angle != ViewAngle.Front && (direction is HeadDirection.Left or HeadDirection.PartlyLeft) != mirrored;
        return new HeadView(angle, flipped ? true : null);
    }
}

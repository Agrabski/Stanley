using Stanley.ProjectModel.Geometry;
using static Stanley.Localization.Loc;

namespace Stanley.ProjectModel.Characters;

/// <summary>
/// A part of a placed character that can be given its own place among a panel's layers
/// (docs/limb-layers.md), apart from the rest of the body. Left and right are the character's
/// own; seen from the side or partly turned, the right ones are the near ones.
/// </summary>
public enum BodyPart
{
    Head,
    LeftArm,
    RightArm,
    LeftLeg,
    RightLeg
}

public static class BodyParts
{
    public static bool IsArm(this BodyPart part) => part is BodyPart.LeftArm or BodyPart.RightArm;

    public static bool IsLeg(this BodyPart part) => part is BodyPart.LeftLeg or BodyPart.RightLeg;

    /// <summary>The part a body region goes with when that part is taken out of the body; null for what always stays with the body (the neck, the torso, a skirt).</summary>
    public static BodyPart? Of(BodyRegion region, LimbSide side) => region switch
    {
        BodyRegion.Head => BodyPart.Head,
        BodyRegion.Arm or BodyRegion.Hand => side == LimbSide.Left ? BodyPart.LeftArm : BodyPart.RightArm,
        BodyRegion.Leg or BodyRegion.Foot => side == LimbSide.Left ? BodyPart.LeftLeg : BodyPart.RightLeg,
        _ => null
    };

    /// <summary>
    /// What to call the part of a character seen from <paramref name="angle"/>: near and far from
    /// the side or partly turned; from the front, by where it is on the page - "the arm on the left" can't be taken
    /// for the wrong one, as "the left arm" can. In English, as it's told apart by its words too: put it through <c>T</c> where it's shown.
    /// </summary>
    public static string Label(BodyPart part, ViewAngle angle, bool mirrored)
    {
        if (part == BodyPart.Head)
            return N("Head");
        var arm = part.IsArm();
        var right = part is BodyPart.RightArm or BodyPart.RightLeg;
        if (angle != ViewAngle.Front)
            return right ? (arm ? N("Near arm") : N("Near leg")) : (arm ? N("Far arm") : N("Far leg"));
        // Facing the reader, the character's right is on the page's left - unless it's flipped.
        return right != mirrored ? (arm ? N("Arm on the left") : N("Leg on the left")) : (arm ? N("Arm on the right") : N("Leg on the right"));
    }
}

/// <summary>
/// What a rig says about taking its figure apart (<see cref="BodyFigure.Divided"/>).
/// </summary>
/// <param name="Available">The parts that can be taken out: those the figure has, joined to a body or not.</param>
/// <param name="Joints">Where each part joins the body, as a seam (<see cref="FigureLayer.Seams"/>); none for a figure whose pieces keep their whole outlines.</param>
/// <param name="SideLegs">Side on, where both legs are drawn as one shape with the torso: the same shapes sorted by leg. Null from the front, where each leg is a layer already.</param>
public sealed record FigureParts(IReadOnlyList<BodyPart> Available, IReadOnlyDictionary<BodyPart, BodyEllipse> Joints, SideLegs? SideLegs = null);

/// <summary>A side view's legs apart from its torso: <paramref name="Trunk"/> without either, and each whole leg, foot included. <paramref name="NearBones"/> is the near (right) leg without its foot, which is a layer of its own.</summary>
public sealed record SideLegs(FigureLayer Trunk, FigureLayer Far, FigureLayer Near, FigureLayer NearBones);

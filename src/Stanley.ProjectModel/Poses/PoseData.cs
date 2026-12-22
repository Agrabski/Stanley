using Stanley.ProjectModel.Geometry;

namespace Stanley.ProjectModel.Poses;

/// <summary>One bone's rotation, in degrees, relative to its parent.</summary>
public sealed record BoneRotation(HumanoidBone Bone, double Degrees);

/// <summary>
/// The head seen from another side than the body (#110): sitting side on, looking at the reader.
/// </summary>
/// <param name="Angle">The view the head, and everything worn on it, is drawn in.</param>
/// <param name="Flipped">Whether it faces the other way than the body does - back over a shoulder. Absent = the same way; it means nothing for a head seen from the front.</param>
public sealed record HeadView(ViewAngle Angle, bool? Flipped = null)
{
    /// <summary>Whether the head really faces the other way: turned or side on, and <see cref="Flipped"/>.</summary>
    public bool IsMirrored() => Flipped == true && Angle != ViewAngle.Front;
}

/// <summary>
/// Pure pose data: bone rotations, a view angle, and an expression preset (face slot
/// name -&gt; active sticker variant name, e.g. "surprised" = wide eyes + open mouth).
/// Independent of any one character's artwork identity and angle-agnostic - rotations
/// apply relative to whichever angle's rest layout is active, and slot/variant names
/// line up across characters, so this same shape works both as a library entry
/// (wrapped by <see cref="Pose"/>) and embedded inline in a panel's character instance.
/// </summary>
/// <param name="HipsShift">How far the hips have moved from standing (a crouch, sitting, shifting weight), as a fraction of the character's own height so a pose fits any body; y grows downwards. Null (absent from the file) = standing.</param>
/// <param name="HeadView">The head's own view (docs/turned-view.md §7); null (absent from the file) = seen as the body is.</param>
public sealed record PoseData(
    ViewAngle ViewAngle,
    IReadOnlyList<BoneRotation> BoneRotations,
    SortedDictionary<string, string> Expression,
    Point2D? HipsShift = null,
    HeadView? HeadView = null)
{
    /// <summary>The view the head is drawn in: its own, else the body's.</summary>
    public ViewAngle HeadAngle() => HeadView?.Angle ?? ViewAngle;
}

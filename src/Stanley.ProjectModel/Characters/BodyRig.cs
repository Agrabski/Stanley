using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Poses;

namespace Stanley.ProjectModel.Characters;

/// <summary>A tapered limb segment: two circles and everything between them.</summary>
public sealed record BodyCapsule(Point2D From, Point2D To, double FromRadius, double ToRadius);

/// <summary>An ellipse - head, hands, feet - turned <paramref name="RotationDegrees"/> clockwise about its centre.</summary>
public sealed record BodyEllipse(Point2D Center, double RadiusX, double RadiusY, double RotationDegrees = 0);

/// <summary>
/// A generated body in <b>figure space</b>: the unit is <see cref="BodyShape.Height"/>
/// (1.0 = an average adult's height), y points down, and the origin is the ground point
/// between the feet - so the top of the head is at <c>y = -Height</c>. A side or partly turned view faces
/// +x (right); mirroring the placement makes it face left. <see cref="Extent"/> is the
/// exact bounding box of every shape.
/// </summary>
/// <param name="RestLayout">The joints standing at rest (after any skeleton override) - what pose rotations are measured from.</param>
/// <param name="BaseLayout">The joints with only the trunk posed (hips shifted, spine leaned, head tilted) and the limbs still at rest relative to it - what limb rotations, and so inverse kinematics, are measured from.</param>
/// <param name="Layout">The joints as posed - where the shapes are actually drawn. Equal to <paramref name="RestLayout"/> with no pose.</param>
/// <param name="Torso">A closed outline (clockwise from the neck), meant to be drawn smoothed.</param>
/// <param name="Limbs">Unioned with the torso and <paramref name="Blobs"/> into the body's one silhouette.</param>
/// <param name="NearLimbs">The parts nearest the viewer in a side view (the near arm, with <paramref name="NearBlobs"/> its hand and foot): drawn on top as their own outlined shape, so they still read against the body behind them. Empty in the front view.</param>
/// <param name="Layers">The same shapes sorted into depth layers, back to front - what the renderer paints (docs/sticker-system.md §4.2).</param>
/// <param name="Regions">Where each body region is, for attaching sticker parts.</param>
/// <param name="Absent">
/// The regions a body built from shapes leaves out (no torso, one arm, ...): each still has a
/// small frame in <paramref name="Regions"/> at its socket so nothing downstream breaks, but
/// sticker parts on it aren't drawn and posing offers no handle for it. Null = none absent.
/// </param>
/// <param name="Parts">Which limbs can be given a place of their own among a panel's layers, and where they join (<see cref="Divided"/>).</param>
public sealed record BodyFigure(
    ViewAngle Angle,
    ViewAngleRestLayout RestLayout,
    ViewAngleRestLayout BaseLayout,
    ViewAngleRestLayout Layout,
    IReadOnlyList<Point2D> Torso,
    IReadOnlyList<BodyCapsule> Limbs,
    IReadOnlyList<BodyEllipse> Blobs,
    IReadOnlyList<BodyCapsule> NearLimbs,
    IReadOnlyList<BodyEllipse> NearBlobs,
    Rect2D Extent,
    IReadOnlyList<FigureLayer> Layers,
    FigureRegions Regions,
    IReadOnlySet<FigurePart>? Absent = null,
    FigureParts? Parts = null)
{
    /// <summary>The head's own view (<see cref="PoseData.HeadView"/>), or null when it's seen as the body is - always, for one built from shapes that is all head or has none (<see cref="CharacterRig.CanTurnHead"/>).</summary>
    public HeadView? HeadView { get; init; }

    /// <summary>The view <paramref name="region"/> is drawn in, and so which art goes on it: the head's own, else the body's (<see cref="Angle"/>).</summary>
    public ViewAngle AngleOf(BodyRegion region) => region == BodyRegion.Head && HeadView is { } head ? head.Angle : Angle;

    /// <summary>Whether <paramref name="region"/> faces -x, the other way than the body: only ever a head looking back.</summary>
    public bool IsMirrored(BodyRegion region) => region == BodyRegion.Head && HeadView?.IsMirrored() == true;

    /// <summary>The parts taken out of the body, back to front, null standing for the rest of the body (<see cref="Divided"/>); null for a figure in one piece.</summary>
    public IReadOnlyList<BodyPart?>? Order { get; private init; }

    /// <summary>Whether <paramref name="part"/> has been taken out of the body.</summary>
    public bool IsApart(BodyPart part) => Order is { } order && order.Contains(part);

    /// <summary>Whether the figure has <paramref name="region"/> (on the character's <paramref name="side"/>, for a limb region) at all.</summary>
    public bool Has(BodyRegion region, LimbSide side = LimbSide.Left) =>
        Absent is null || (!Absent.Contains(new FigurePart(region)) && !Absent.Contains(new FigurePart(region, side)));

    /// <summary>
    /// The layer a region is painted in: front view, or partly turned - legs and feet behind the torso (and
    /// neck, and skirt), then the head, then the arms and hands in front, each limb in a
    /// layer of its own, the character's right over its left; side view - the
    /// far arm behind everything, then the body (torso, neck, legs, far foot), the head,
    /// the near foot and the near arm. The character's right side is the near one. A leg taken
    /// out of a side view's body (<see cref="Divided"/>) is a layer of its own there too.
    /// </summary>
    public FigureLayerKind LayerOf(BodyRegion region, LimbSide side = LimbSide.Left) =>
        Angle == ViewAngle.Profile && region is BodyRegion.Leg or BodyRegion.Foot && BodyParts.Of(region, side) is { } leg && IsApart(leg)
            ? KindOf(leg)
            : Angle == ViewAngle.Profile
            ? region switch
            {
                BodyRegion.Head => FigureLayerKind.Head,
                BodyRegion.Arm or BodyRegion.Hand => side == LimbSide.Right ? FigureLayerKind.NearArm : FigureLayerKind.FarArm,
                BodyRegion.Foot => side == LimbSide.Right ? FigureLayerKind.NearFoot : FigureLayerKind.Body,
                _ => FigureLayerKind.Body
            }
            : region switch
            {
                BodyRegion.Head => FigureLayerKind.Head,
                BodyRegion.Arm or BodyRegion.Hand => side == LimbSide.Right ? FigureLayerKind.RightArm : FigureLayerKind.LeftArm,
                BodyRegion.Leg or BodyRegion.Foot => side == LimbSide.Right ? FigureLayerKind.RightLeg : FigureLayerKind.LeftLeg,
                _ => FigureLayerKind.Torso
            };

    /// <summary>
    /// The limbs and the head in the order the figure draws them anyway, back to front, null
    /// standing for the rest of the body - every one taken out where it already is.
    /// </summary>
    public IReadOnlyList<BodyPart?> UsualOrder => Angle switch
    {
        ViewAngle.Profile => [BodyPart.LeftArm, BodyPart.LeftLeg, null, BodyPart.RightLeg, BodyPart.Head, BodyPart.RightArm],
        ViewAngle.ThreeQuarter when IsFarArmBehind =>
            [BodyPart.LeftArm, BodyPart.LeftLeg, BodyPart.RightLeg, null, BodyPart.Head, BodyPart.RightArm],
        _ => [BodyPart.LeftLeg, BodyPart.RightLeg, null, BodyPart.Head, BodyPart.LeftArm, BodyPart.RightArm]
    };

    /// <summary>Whether this is a partly turned figure whose far arm is behind its body (<see cref="FigureTurn.FarArmInFront"/>).</summary>
    public bool IsFarArmBehind => Angle == ViewAngle.ThreeQuarter
        && Layers.TakeWhile(l => l.Kind != FigureLayerKind.Torso).Any(l => l.Kind == FigureLayerKind.LeftArm);

    /// <summary>Whether the far arm's hand is over the body and its shoulder is not: the renderer leaves out what of the upper arm the torso hides (<see cref="FigureTurn.FarShoulderBehind"/>).</summary>
    public bool IsFarShoulderBehind { get; init; }

    /// <summary>A front view's layers with the left arm moved behind the body, its outline whole - the back's line runs between them, as with the side view's far arm.</summary>
    internal static List<FigureLayer> FarArmBehind(List<FigureLayer> layers)
    {
        var arm = layers.First(l => l.Kind == FigureLayerKind.LeftArm);
        var rest = layers.Where(l => l != arm).ToList();
        rest.Insert(rest.FindIndex(l => l.Kind == FigureLayerKind.LeftLeg), arm with { Seams = [] });
        return rest;
    }

    /// <summary>The part of the body <paramref name="layer"/> is, in a figure taken apart; null for one that stays with the body.</summary>
    public BodyPart? PartOf(FigureLayerKind layer) => Order?.FirstOrDefault(part => part is { } p && KindOf(p) == layer);

    /// <summary>Whether <paramref name="part"/> has been taken out and put in front of the rest of the body.</summary>
    public bool IsInFront(BodyPart part) => Order is { } order && order.SkipWhile(p => p is not null).Contains(part);

    /// <summary>The layer that is <paramref name="part"/> and nothing else.</summary>
    private FigureLayerKind KindOf(BodyPart part) => part switch
    {
        BodyPart.Head => FigureLayerKind.Head,
        BodyPart.LeftLeg => FigureLayerKind.LeftLeg,
        BodyPart.RightLeg => FigureLayerKind.RightLeg,
        BodyPart.LeftArm => Angle == ViewAngle.Profile ? FigureLayerKind.FarArm : FigureLayerKind.LeftArm,
        _ => Angle == ViewAngle.Profile ? FigureLayerKind.NearArm : FigureLayerKind.RightArm
    };

    /// <summary>
    /// The same figure with some limbs taken out of it, so something can be drawn between them and
    /// the body: <paramref name="order"/> lists them back to front, null standing for the rest of
    /// the body. Its layers come in that order - all of the body's together - and wherever a limb
    /// meets the body, the later of the two has the joint among its seams, so with nothing
    /// in between they still read as one. Parts the figure hasn't got are passed over; the
    /// figure itself if none are left.
    /// </summary>
    public BodyFigure Divided(IReadOnlyList<BodyPart?>? order)
    {
        if (order is null || Parts is not { } parts)
            return this;
        order = order.Where(part => part is not { } p || parts.Available.Contains(p)).Distinct().ToList();
        if (order.All(part => part is null))
            return this;
        if (!order.Contains(null))
            order = [null, .. order];

        var body = Layers.ToList();
        var apart = new Dictionary<BodyPart, FigureLayer>();
        var divided = this with { Order = order };
        if (parts.SideLegs is { } legs && (order.Contains(BodyPart.LeftLeg) || order.Contains(BodyPart.RightLeg)))
        {
            var (farApart, nearApart) = (order.Contains(BodyPart.LeftLeg), order.Contains(BodyPart.RightLeg));
            var trunk = legs.Trunk;
            if (farApart)
                apart[BodyPart.LeftLeg] = legs.Far with { Kind = FigureLayerKind.LeftLeg };
            else
                trunk = trunk.With(legs.Far);
            if (nearApart)
                apart[BodyPart.RightLeg] = legs.Near with { Kind = FigureLayerKind.RightLeg };
            else
                trunk = trunk.With(legs.NearBones);
            body[body.FindIndex(l => l.Kind == FigureLayerKind.Body)] = trunk;
            if (nearApart)
                body.RemoveAll(l => l.Kind == FigureLayerKind.NearFoot);
        }
        foreach (var part in order.OfType<BodyPart>().Where(p => !apart.ContainsKey(p)))
        {
            var kind = divided.KindOf(part);
            apart[part] = body.First(l => l.Kind == kind);
            body.RemoveAll(l => l.Kind == kind);
        }

        // The joints: on the limb if it's in front of the body, else on what of the body it hangs from
        // (the torso; the head of a body built without one).
        var at = order.ToList().IndexOf(null);
        var trunkKind = (body.FirstOrDefault(l => l.Kind is FigureLayerKind.Torso or FigureLayerKind.Body && l.HasBody)
            ?? body.FirstOrDefault(l => l.Kind == FigureLayerKind.Head))?.Kind;
        var layers = new List<FigureLayer>();
        for (var i = 0; i < order.Count; i++)
        {
            if (order[i] is { } part)
                layers.Add(i > at && parts.Joints.TryGetValue(part, out var joint) ? apart[part].Joined([joint]) : apart[part]);
            else
            {
                // A leg behind the body is where a front view has it anyway: a plain seam, like the hips'.
                // The far arm of a side or partly turned view is always behind it, with the back's outline between them.
                var behind = order.Take(at).OfType<BodyPart>().Where(p => parts.Joints.ContainsKey(p) && !(p == BodyPart.LeftArm && Angle != ViewAngle.Front)).ToList();
                var legsBehind = behind.Where(p => p.IsLeg()).Select(p => parts.Joints[p]).ToList();
                var others = behind.Where(p => !p.IsLeg()).ToDictionary(p => p, p => parts.Joints[p]);
                layers.AddRange(body.Select(l => l.Kind == trunkKind ? l.Joined(legsBehind) with { Joints = others } : l));
            }
        }
        return divided with { Layers = layers };
    }
}

/// <summary>
/// Turns a <see cref="BodyShape"/> into a skeleton rest layout and a set of simple shapes
/// (the flat cartoon mannequin the V1 renderer draws), for a front, partly turned or side view. Pure
/// math, like <see cref="AnchorRing"/>: no stored geometry, everything recomputed from
/// the handful of body numbers, so a file only ever holds those numbers.
///
/// Both views share one set of measurements, so a character is the same height, with
/// the same head and legs, from either side: heights depend only on
/// <see cref="BodyShape.Height"/> and <see cref="BodyShape.HeadsTall"/>, while build,
/// muscle and frame change widths (front) and depths - chest, belly, seat (side). The
/// layout is a relaxed standing rest pose; a <see cref="Skeleton"/> override for that
/// view (the rig-editor escape hatch) moves individual joints, and the head, neck and
/// limbs follow them. The partly turned view (<see cref="ViewAngle.ThreeQuarter"/>) is the front
/// view's figure turned a little (<see cref="FigureTurn"/>), not a third set of measurements.
/// </summary>
public static class BodyRig
{
    public static BodyFigure Build(BodyShape body, Skeleton? overrides = null) => Build(body, ViewAngle.Front, overrides);

    /// <param name="pose">
    /// The pose (its <see cref="PoseData.ViewAngle"/> is ignored - <paramref name="angle"/> decides):
    /// <see cref="PoseData.HipsShift"/> moves the hips; <see cref="HumanoidBone.Spine"/>,
    /// <see cref="HumanoidBone.Chest"/> and <see cref="HumanoidBone.UpperChest"/> rotations
    /// bend the back joint by joint (<see cref="SpineJoints"/>) and the upper body curves
    /// with them; <see cref="HumanoidBone.Neck"/> and <see cref="HumanoidBone.Head"/> bend the
    /// neck and tilt the head; limb rotations turn the arms and legs (<see cref="ApplyPose"/>).
    /// Degrees, clockwise on the page, each relative to its parent. <see cref="PoseData.HeadView"/>
    /// draws the head from another side than the body. Null stands at rest.
    /// </param>
    public static BodyFigure Build(BodyShape body, ViewAngle angle, Skeleton? overrides = null, PoseData? pose = null)
    {
        var m = new Measures(body.Normalized());
        return angle == ViewAngle.Profile ? BuildProfile(m, overrides, pose) : BuildFront(m, overrides, pose, turned: angle == ViewAngle.ThreeQuarter);
    }

    /// <summary>
    /// How far each trunk joint may bend either way (degrees): the lower back
    /// (<see cref="HumanoidBone.Spine"/>, about the hips), the mid back
    /// (<see cref="HumanoidBone.Chest"/>, about the spine joint), the upper chest
    /// (<see cref="HumanoidBone.UpperChest"/>, about the chest joint), the neck
    /// (<see cref="HumanoidBone.Neck"/>, about its base) and the head
    /// (<see cref="HumanoidBone.Head"/>, about the chin).
    /// </summary>
    public const double MaxLean = 100;
    public const double MaxBackBend = 50;
    public const double MaxNeckBend = 40;
    public const double MaxHeadTilt = 50;

    /// <summary>The trunk joints a pose bends, bottom to top, each with its limit.</summary>
    public static IReadOnlyList<(HumanoidBone Bone, double Limit)> SpineJoints { get; } =
    [
        (HumanoidBone.Spine, MaxLean),
        (HumanoidBone.Chest, MaxBackBend),
        (HumanoidBone.UpperChest, MaxBackBend),
    ];

    /// <summary>The neck and head joints, with their limits.</summary>
    public static IReadOnlyList<(HumanoidBone Bone, double Limit)> NeckJoints { get; } =
    [
        (HumanoidBone.Neck, MaxNeckBend),
        (HumanoidBone.Head, MaxHeadTilt),
    ];

    /// <summary>
    /// How far a pose may move the hips, as a fraction of the character's height (y: up / down): anything
    /// past it is drawn at its edge. Up is as far as a leap needs that somebody with long legs made and
    /// somebody with none to speak of takes over (<c>KeptPoses</c>), whose hips go as much higher as their
    /// legs draw up less; dragging the hips stops at <see cref="HipsDragRise"/>.
    /// </summary>
    public static Rect2D HipsShiftRange { get; } = Rect2D.FromEdges(-0.3, -0.6, 0.3, 0.45);

    /// <summary>How far above standing the hips can be dragged (a fraction of the height, up being negative): onto tiptoe, no further.</summary>
    public const double HipsDragRise = -0.05;

    /// <summary>
    /// The trunk part of a pose: the hips shifted, the spine bent joint by joint (each
    /// rotation relative to the one below), the neck bent at its base and the head tilted
    /// at the chin. The upper body's outline and the arms' roots follow the bend smoothly
    /// (<see cref="TrunkBend"/>); each arm turns with the body at its shoulder, rigidly.
    /// </summary>
    internal sealed class Trunk
    {
        /// <summary>
        /// The trunk of any figure (a body built from shapes too, docs/shape-characters.md §5):
        /// <paramref name="height"/> is what <see cref="PoseData.HipsShift"/> is a fraction of;
        /// the hips, spine, chest and neck joints and the chin are read from
        /// <paramref name="rest"/>, or <paramref name="fallbackKnots"/> and
        /// <paramref name="fallbackChin"/> where it has none.
        /// </summary>
        internal Trunk(double height, ViewAngleRestLayout rest, PoseData? pose, IReadOnlyList<Point2D> fallbackKnots, Point2D fallbackChin)
        {
            var rotations = pose?.BoneRotations ?? [];
            var shift = pose?.HipsShift ?? default;
            Shift = new Point2D(
                Math.Clamp(shift.X, HipsShiftRange.Left, HipsShiftRange.Right) * height,
                Math.Clamp(shift.Y, HipsShiftRange.Top, HipsShiftRange.Bottom) * height);
            Point2D RestAt(HumanoidBone bone, Point2D fallback) => rest.Bones.FirstOrDefault(b => b.Bone == bone)?.Position ?? fallback;

            // Knots up the spine: hips, spine, chest, neck base.
            var knots = new[]
            {
                RestAt(HumanoidBone.Hips, fallbackKnots[0]),
                RestAt(HumanoidBone.Spine, fallbackKnots[1]),
                RestAt(HumanoidBone.Chest, fallbackKnots[2]),
                RestAt(HumanoidBone.Neck, fallbackKnots[3]),
            };
            var chin = RestAt(HumanoidBone.Head, fallbackChin);

            // Each joint turns everything above it; the segment ending at knot i+1 is turned by the sum below.
            var joints = new List<Point2D> { knots[0] };
            var transforms = new List<SegmentTransform> { SegmentTransform.Identity(knots[0]) };
            double angle = 0;
            for (var i = 0; i < SpineJoints.Count; i++)
            {
                var (bone, limit) = SpineJoints[i];
                angle += Math.Clamp(Degrees(rotations, bone), -limit, limit);
                transforms.Add(new SegmentTransform(knots[i], joints[i], angle));
                joints.Add(transforms[^1].Apply(knots[i + 1]));
            }
            Bend = new TrunkBend(knots.Select(k => k.Y).ToList(), transforms, Shift);
            SpinePositions = joints.Select(j => Offset(j, Shift)).ToList();
            Pivot = knots[0];

            NeckAngle = angle + Math.Clamp(Degrees(rotations, HumanoidBone.Neck), -MaxNeckBend, MaxNeckBend);
            HeadAngle = NeckAngle + Math.Clamp(Degrees(rotations, HumanoidBone.Head), -MaxHeadTilt, MaxHeadTilt);
            Chin = Offset(Offset(joints[^1], Rotate(new Point2D(chin.X - knots[^1].X, chin.Y - knots[^1].Y), NeckAngle)), Shift);
        }

        public TrunkBend Bend { get; }

        public Point2D Shift { get; }

        /// <summary>The hips joint, upright.</summary>
        public Point2D Pivot { get; }

        /// <summary>Hips, spine, chest and neck-base joints as posed.</summary>
        public IReadOnlyList<Point2D> SpinePositions { get; }

        /// <summary>The head joint (the chin) as posed.</summary>
        public Point2D Chin { get; }

        /// <summary>How far the neck, and the head on it, are turned (degrees clockwise, from upright).</summary>
        public double NeckAngle { get; }
        public double HeadAngle { get; }

        /// <summary>A point of the upper body (torso outline, shoulders): bent with the spine, then moved with the hips.</summary>
        public Point2D Upper(Point2D p) => Bend.Map(p);

        /// <summary>A point of the legs: moved with the hips (the limb rotations do the rest).</summary>
        public Point2D Lower(Point2D p) => Offset(p, Shift);

        public ViewAngleRestLayout Apply(ViewAngleRestLayout rest)
        {
            var positions = rest.Bones.ToDictionary(b => b.Bone, b => b.Position);
            var posed = new Dictionary<HumanoidBone, Point2D>();
            foreach (var (bone, p) in positions)
                posed[bone] = IsLeg(bone) ? Lower(p) : Upper(p);
            var spineBones = new[] { HumanoidBone.Hips, HumanoidBone.Spine, HumanoidBone.Chest, HumanoidBone.Neck };
            for (var i = 0; i < spineBones.Length; i++)
                if (positions.ContainsKey(spineBones[i]))
                    posed[spineBones[i]] = SpinePositions[i];
            if (positions.ContainsKey(HumanoidBone.Head))
                posed[HumanoidBone.Head] = Chin;
            // An arm moves as one piece with the body where it hangs from: its root follows
            // the bend, the rest of it turns by the body's angle there.
            foreach (var (root, middle, end) in LimbChains.Take(2))
            {
                if (!positions.TryGetValue(root, out var r))
                    continue;
                var turn = Bend.AngleAt(r.Y);
                foreach (var bone in new[] { middle, end })
                    if (positions.TryGetValue(bone, out var p))
                        posed[bone] = Offset(posed[root], Rotate(new Point2D(p.X - r.X, p.Y - r.Y), turn));
            }
            return rest with { Bones = rest.Bones.Select(b => b with { Position = posed[b.Bone] }).ToList() };
        }

        private static bool IsLeg(HumanoidBone bone) => LimbChains.Skip(2).Any(c => c.Root == bone || c.Middle == bone || c.End == bone);
    }

    private static Trunk TrunkOf(Measures m, ViewAngleRestLayout rest, PoseData? pose) =>
        new(m.Height, rest, pose,
            [new Point2D(0, m.HipY), new Point2D(0, m.HipY - m.TorsoLength * 0.3), new Point2D(0, m.HipY - m.TorsoLength * 0.65), new Point2D(0, m.ShoulderY)],
            new Point2D(0, m.ChinY));

    private static double Degrees(IReadOnlyList<BoneRotation> rotations, HumanoidBone bone) =>
        rotations.LastOrDefault(r => r.Bone == bone)?.Degrees ?? 0;

    private static Point2D RotateAbout(Point2D p, Point2D pivot, double degrees) =>
        degrees == 0 ? p : Offset(pivot, Rotate(new Point2D(p.X - pivot.X, p.Y - pivot.Y), degrees));

    private static double AngleOf(Point2D from, Point2D to) => Math.Atan2(to.Y - from.Y, to.X - from.X) * 180 / Math.PI;

    /// <summary>
    /// How much a foot tips with its shin: a foot on the floor stays flat (a crouch keeps
    /// the soles down); a lifted one turns with the shin, as feet do mid-step.
    /// </summary>
    private static double FootTilt(Measures m, ViewAngleRestLayout rest, Point2D knee, Point2D ankle, HumanoidBone kneeBone, HumanoidBone ankleBone) =>
        FootTilt(m.Height, rest, knee, ankle, kneeBone, ankleBone);

    /// <summary>The same for any figure <paramref name="height"/> tall (a body built from shapes too).</summary>
    internal static double FootTilt(double height, ViewAngleRestLayout rest, Point2D knee, Point2D ankle, HumanoidBone kneeBone, HumanoidBone ankleBone)
    {
        var restAnkle = rest.Bones.First(b => b.Bone == ankleBone).Position;
        var lifted = restAnkle.Y - ankle.Y; // figure space: y grows downwards
        if (lifted < height * 0.02)
            return 0;
        var restKnee = rest.Bones.First(b => b.Bone == kneeBone).Position;
        var turn = Math.IEEERemainder(AngleOf(knee, ankle) - AngleOf(restKnee, restAnkle), 360);
        // Ease in over the first few centimetres of lift so the foot doesn't snap.
        return turn * Math.Min(1, lifted / (height * 0.06));
    }

    /// <summary>The four limbs a pose moves, each a root joint, a middle joint and an end joint.</summary>
    public static IReadOnlyList<(HumanoidBone Root, HumanoidBone Middle, HumanoidBone End)> LimbChains { get; } =
    [
        (HumanoidBone.LeftUpperArm, HumanoidBone.LeftLowerArm, HumanoidBone.LeftHand),
        (HumanoidBone.RightUpperArm, HumanoidBone.RightLowerArm, HumanoidBone.RightHand),
        (HumanoidBone.LeftUpperLeg, HumanoidBone.LeftLowerLeg, HumanoidBone.LeftFoot),
        (HumanoidBone.RightUpperLeg, HumanoidBone.RightLowerLeg, HumanoidBone.RightFoot),
    ];

    /// <summary>
    /// Poses the limbs: each chain's root bone (upper arm, upper leg) turns about its own
    /// joint, carrying the rest of the limb with it, and its middle bone (forearm, shin)
    /// turns about the elbow/knee on top of that - rotations relative to the parent, as
    /// <see cref="PoseData"/> stores them. Angles are degrees, clockwise on the page, in
    /// figure space (a mirrored placement mirrors the whole pose with it). Bones outside
    /// the four limb chains aren't posable yet and are ignored.
    /// </summary>
    public static ViewAngleRestLayout ApplyPose(ViewAngleRestLayout rest, IReadOnlyList<BoneRotation>? pose)
    {
        if (pose is null || pose.Count == 0)
            return rest;

        var positions = rest.Bones.ToDictionary(b => b.Bone, b => b.Position);
        double Degrees(HumanoidBone bone) => pose.LastOrDefault(r => r.Bone == bone)?.Degrees ?? 0;
        foreach (var (root, middle, end) in LimbChains)
        {
            var (a1, a2) = (Degrees(root), Degrees(middle));
            if ((a1 == 0 && a2 == 0) || !positions.TryGetValue(root, out var s) || !positions.TryGetValue(middle, out var e0) || !positions.TryGetValue(end, out var w0))
                continue;
            var e = Offset(s, Rotate(new Point2D(e0.X - s.X, e0.Y - s.Y), a1));
            var w = Offset(e, Rotate(new Point2D(w0.X - e0.X, w0.Y - e0.Y), a1 + a2));
            positions[middle] = e;
            positions[end] = w;
        }
        return rest with { Bones = rest.Bones.Select(b => b with { Position = positions[b.Bone] }).ToList() };
    }

    private static Point2D Rotate(Point2D v, double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (cos, sin) = (Math.Cos(r), Math.Sin(r));
        return new Point2D(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    /// <summary>Everything both views share: heights, lengths, radii.</summary>
    private sealed class Measures
    {
        public Measures(BodyShape b)
        {
            Height = b.Height;
            Head = Height / b.HeadsTall;
            Below = Height - Head;

            // Legs are a bigger share of the body the more heads tall a figure is: a chibi
            // is mostly head and torso, a heroic figure mostly legs.
            var legShare = 0.45 + (b.HeadsTall - BodyShape.MinHeadsTall) * (0.13 / 4.5);
            LegLength = Below * legShare;
            NeckLength = Below * 0.06;
            TorsoLength = Below - LegLength - NeckLength;

            // The unit for widths: tracks the body's length for adults, but doesn't let a
            // chibi's tiny body get stick-thin under its big head.
            W = 0.7 * Below / 6.5 + 0.3 * Head;
            (Build, Muscle, Frame) = (b.Build, b.Muscle, b.Frame - 0.5);

            ChinY = -(Height - Head);
            ShoulderY = ChinY + NeckLength;
            HipY = -LegLength;

            NeckHalf = W * (0.26 + 0.1 * Build + 0.12 * Muscle);
            ArmTop = W * (0.23 + 0.14 * Build + 0.16 * Muscle);
            ArmElbow = W * (0.16 + 0.09 * Build + 0.1 * Muscle);
            ArmWrist = W * (0.11 + 0.04 * Build + 0.03 * Muscle);
            UpperArm = Below * 0.23;
            Forearm = Below * 0.2;
            Hand = Below * 0.1;
            Thigh = W * (0.44 + 0.3 * Build + 0.14 * Muscle);
            Knee = W * (0.25 + 0.12 * Build + 0.07 * Muscle);
            Ankle = W * (0.13 + 0.04 * Build);
            AnkleHeight = Math.Max(LegLength * 0.06, Ankle); // the ankle never sinks into the floor, even on short legs
            FootHalfHeight = Math.Max(AnkleHeight * 0.75, Ankle * 0.8);
        }

        public double Height, Head, Below, LegLength, NeckLength, TorsoLength, W, Build, Muscle, Frame;
        public double ChinY, ShoulderY, HipY, NeckHalf;
        public double ArmTop, ArmElbow, ArmWrist, UpperArm, Forearm, Hand;
        public double Thigh, Knee, Ankle, AnkleHeight, FootHalfHeight;

        /// <summary>The hand, lying along the forearm (so it turns as the arm does).</summary>
        public BodyEllipse HandAt(Point2D elbow, Point2D wrist, Point2D fallbackDirection)
        {
            var direction = Normalize(new Point2D(wrist.X - elbow.X, wrist.Y - elbow.Y), fallbackDirection);
            var turn = Math.Atan2(direction.Y, direction.X) * 180 / Math.PI - 90;
            return new(Along(wrist, direction, Hand * 0.45), ArmWrist * 1.45, Hand * 0.6, turn);
        }
    }

    // ---------------------------------------------------------------- front, and partly turned

    /// <summary>
    /// The front view, or - <paramref name="turned"/> - the same figure turned a little to face +x
    /// (<see cref="FigureTurn"/>): the torso as wide as a slab with the side view's depths looks,
    /// arms and legs closer in, both feet pointing the way it faces, the head a touch forward,
    /// and the far (left) arm behind the body unless it's brought in over it. The character's
    /// right is the near side, as in the side view.
    /// </summary>
    private static BodyFigure BuildFront(Measures m, Skeleton? overrides, PoseData? pose, bool turned)
    {
        var (w, build, muscle, frame) = (m.W, m.Build, m.Muscle, m.Frame);
        var shoulderHalf = w * (1.0 - 0.3 * frame + 0.12 * build + 0.3 * muscle);
        var chestHalf = w * (0.74 - 0.1 * frame + 0.25 * build + 0.25 * muscle);
        var waistHalf = w * (0.6 + 0.15 * frame + 0.6 * build + 0.05 * muscle);
        var hipHalf = w * (0.78 + 0.35 * frame + 0.4 * build + 0.05 * muscle);

        // Arms hang slightly out; a heavier or more muscular body holds them further out.
        var armAngle = (9 + 12 * build + 8 * muscle) * (turned ? FigureTurn.ArmSpread : 1) * Math.PI / 180;
        var armDir = new Point2D(Math.Sin(armAngle), Math.Cos(armAngle));
        var shoulderJoint = new Point2D(shoulderHalf - m.ArmTop * 0.35, m.ShoulderY + m.ArmTop * 1.1);
        if (turned)
            shoulderJoint = shoulderJoint with { X = shoulderJoint.X * FigureTurn.Cos };
        var elbow = Along(shoulderJoint, armDir, m.UpperArm);
        var wrist = Along(elbow, armDir, m.Forearm);

        var legX = Math.Max(hipHalf - m.Thigh * 0.9, m.Thigh * 0.8) * (turned ? FigureTurn.LegSpread : 1);
        var hipJoint = new Point2D(legX, m.HipY);
        var kneeJoint = new Point2D(legX * 0.92, m.HipY + m.LegLength * 0.5);
        var ankleJoint = new Point2D(legX * 0.88, -m.AnkleHeight);

        var bones = Spine(m, 0);
        // VRM "left" is the character's own left: on the viewer's right in a front view.
        foreach (var (side, sign) in new[] { (Side.Left, 1.0), (Side.Right, -1.0) })
        {
            bones.Add(new(side.Shoulder, new Point2D(sign * m.NeckHalf, m.ShoulderY)));
            // Turned, the far arm is a little further behind the body.
            var tuck = new Point2D(turned && sign > 0 ? -m.ArmTop * 0.2 : 0, 0);
            bones.Add(new(side.UpperArm, Offset(Mirror(shoulderJoint, sign), tuck)));
            bones.Add(new(side.LowerArm, Offset(Mirror(elbow, sign), tuck)));
            bones.Add(new(side.Hand, Offset(Mirror(wrist, sign), tuck)));
            bones.Add(new(side.UpperLeg, Mirror(hipJoint, sign)));
            bones.Add(new(side.LowerLeg, Mirror(kneeJoint, sign)));
            bones.Add(new(side.Foot, Mirror(ankleJoint, sign)));
        }
        var rest = ApplyOverrides(new ViewAngleRestLayout(turned ? ViewAngle.ThreeQuarter : ViewAngle.Front, bones), overrides);
        if (turned && overrides?.RestLayouts.FirstOrDefault(l => l.Angle == ViewAngle.Front) is { Bones.Count: > 0 } moved && ReferenceEquals(rest.Bones, bones))
            rest = TurnedOverrides(rest, BuildFront(m, null, null, turned: false).RestLayout, moved);
        var trunk = TrunkOf(m, rest, pose);
        var baseLayout = trunk.Apply(rest);
        var layout = ApplyPose(baseLayout, pose?.BoneRotations);
        Point2D At(HumanoidBone bone) => layout.Bones.First(p => p.Bone == bone).Position;

        var restTorso = new List<Point2D>
        {
            new(m.NeckHalf, m.ShoulderY - m.NeckLength * 0.3),
            new(shoulderHalf * 0.72, m.ShoulderY + w * 0.02),
            new(shoulderHalf, m.ShoulderY + w * 0.22),
            new(chestHalf, m.ShoulderY + w * 0.9),
            new(waistHalf, m.ShoulderY + m.TorsoLength * 0.62),
            new(hipHalf, m.HipY - m.TorsoLength * 0.1),
            new(hipHalf * 0.9, m.HipY + m.Below * 0.04),
            new(0, m.HipY + m.Below * 0.05),
        };
        for (var i = restTorso.Count - 2; i >= 0; i--)
            restTorso.Add(Mirror(restTorso[i], -1));
        if (turned)
        {
            // How far each of those rows reaches forward and back: the side view's depths (BuildProfile).
            var chest = (Front: w * (0.5 + 0.15 * build + 0.3 * muscle - 0.12 * frame), Back: w * (0.42 + 0.15 * build + 0.1 * muscle));
            var hip = (Front: w * (0.4 + 0.35 * build), Back: w * (0.46 + 0.3 * build + 0.25 * frame + 0.05 * muscle));
            (double Front, double Back)[] depths =
            [
                (m.NeckHalf, m.NeckHalf), (m.ArmTop, m.ArmTop), (m.ArmTop, m.ArmTop), chest,
                (w * (0.36 + 0.8 * build), chest.Back * 0.8), hip, (hip.Front * 0.8, hip.Back * 0.8),
            ];
            for (var i = 0; i < depths.Length; i++)
            {
                var (left, right) = FigureTurn.Row(restTorso[i].X, depths[i].Front, depths[i].Back);
                restTorso[i] = restTorso[i] with { X = right };
                restTorso[^(i + 1)] = restTorso[^(i + 1)] with { X = left };
            }
        }
        var torso = restTorso.Select(trunk.Upper).ToList();

        var neck = new BodyCapsule(At(HumanoidBone.Head), At(HumanoidBone.Neck), m.NeckHalf, m.NeckHalf);
        var limbs = new List<BodyCapsule> { neck };
        var headPoint = At(HumanoidBone.Head);
        var headTurn = trunk.HeadAngle;
        var headShapes = HeadAt(m, headPoint, headTurn, turned ? ViewAngle.ThreeQuarter : ViewAngle.Front, pose?.HeadView);
        var head = headShapes[0];
        var blobs = new List<BodyEllipse>(headShapes);

        var arms = new Dictionary<Side, LimbFrame>();
        var legs = new Dictionary<Side, LimbFrame>();
        var hands = new Dictionary<Side, BodyEllipse>();
        var feet = new Dictionary<Side, BodyEllipse>();
        var footLength = m.Below * 0.17;
        foreach (var side in new[] { Side.Left, Side.Right })
        {
            var (s, e, h) = (At(side.UpperArm), At(side.LowerArm), At(side.Hand));
            arms[side] = new LimbFrame(new BodyCapsule(s, e, m.ArmTop, m.ArmElbow), new BodyCapsule(e, h, m.ArmElbow, m.ArmWrist));
            limbs.Add(arms[side].Upper);
            limbs.Add(arms[side].Lower);
            blobs.Add(hands[side] = m.HandAt(e, h, armDir));

            var (hp, kp, ap) = (At(side.UpperLeg), At(side.LowerLeg), At(side.Foot));
            legs[side] = new LimbFrame(new BodyCapsule(hp, kp, m.Thigh, m.Knee), new BodyCapsule(kp, ap, m.Knee, m.Ankle));
            limbs.Add(legs[side].Upper);
            limbs.Add(legs[side].Lower);
            var outward = Math.Sign(At(side.UpperLeg).X - At(HumanoidBone.Hips).X) * w * 0.06;
            var footTurn = FootTilt(m, rest, kp, ap, side.LowerLeg, side.Foot);
            // Turned, both feet point the way the body faces, part of the way to the side view's length.
            var (footAt, footHalf) = turned
                ? (w * 0.06 + footLength * 0.3 * FigureTurn.Sin, Math.Sqrt(Math.Pow(w * 0.26 * FigureTurn.Cos, 2) + Math.Pow(footLength / 2 * FigureTurn.Sin, 2)))
                : (outward, w * 0.26);
            blobs.Add(feet[side] = new BodyEllipse(Offset(ap, Rotate(new Point2D(footAt, m.AnkleHeight - m.FootHalfHeight), footTurn)), footHalf, m.FootHalfHeight, footTurn));
        }

        var both = new[] { Side.Left, Side.Right };
        // Each limb is a layer of its own (#120: in one layer, legs crossed or an arm across
        // the other merged into one shape) - the right over the left. Where the thighs touch
        // standing, from the crotch down until their inner edges part, the right one meets the
        // left without a line, as the torso meets both at the hips.
        var crotch = Mid(At(Side.Left.UpperLeg), At(Side.Right.UpperLeg));
        var touching = ThighsTouch(m, legX) * m.LegLength * 0.5;
        var legSeams = new List<BodyEllipse> { Seam(At(Side.Right.UpperLeg), m.Thigh * 1.5) };
        if (touching > 0)
            legSeams.Add(new BodyEllipse(new Point2D(crotch.X, crotch.Y + touching / 2), m.Thigh, touching / 2 + m.Thigh));
        var layers = new List<FigureLayer>
        {
            FigureLayer.Empty(FigureLayerKind.Back),
            new(FigureLayerKind.LeftLeg, null, [legs[Side.Left].Upper, legs[Side.Left].Lower], [feet[Side.Left]], []),
            new(FigureLayerKind.RightLeg, null, [legs[Side.Right].Upper, legs[Side.Right].Lower], [feet[Side.Right]], legSeams),
            // The torso covers the tops of the thighs; at the hips its ink stops where it lies over them.
            new(FigureLayerKind.Torso, torso, [neck], [], both.Select(s => Seam(At(s.UpperLeg), m.Thigh * 1.5)).ToList()),
            new(FigureLayerKind.Head, null, [], headShapes, [Seam(headPoint, m.NeckHalf * 1.2)]),
            new(FigureLayerKind.LeftArm, null, [arms[Side.Left].Upper, arms[Side.Left].Lower], [hands[Side.Left]], [Seam(At(Side.Left.UpperArm), m.ArmTop * 1.4)]),
            new(FigureLayerKind.RightArm, null, [arms[Side.Right].Upper, arms[Side.Right].Lower], [hands[Side.Right]], [Seam(At(Side.Right.UpperArm), m.ArmTop * 1.4)]),
            FigureLayer.Empty(FigureLayerKind.Front),
        };
        var farArmInFront = turned && FigureTurn.FarArmInFront(torso, head, At(Side.Left.LowerArm), hands[Side.Left]);
        if (turned && !farArmInFront)
            layers = BodyFigure.FarArmBehind(layers);
        var regions = new FigureRegions(head, neck, new TorsoFrame(restTorso, trunk.Bend),
            arms[Side.Left], arms[Side.Right], hands[Side.Left], hands[Side.Right],
            legs[Side.Left], legs[Side.Right], feet[Side.Left], feet[Side.Right]);

        return new BodyFigure(turned ? ViewAngle.ThreeQuarter : ViewAngle.Front, rest, baseLayout, layout, torso, limbs, blobs, [], [], ExtentOf(torso, [limbs], [blobs]), layers, regions,
            Parts: new FigureParts(AllParts, Joints(m, headPoint, At, m.NeckHalf * 1.2, m.Thigh))) { HeadView = pose?.HeadView, IsFarShoulderBehind = farArmInFront && FigureTurn.FarShoulderBehind(torso, At(Side.Left.LowerArm)) };
    }

    // ---------------------------------------------------------------- side (profile)

    /// <summary>
    /// Facing +x. The body's width becomes its depth: chest (muscle, and a "V" frame),
    /// belly (weight), seat (weight, and an "A" frame). Facing right, the character's own
    /// right side is the one nearest the viewer (as it would be for a real person), so the
    /// right arm and foot are drawn on top of the body as their own shape; the legs merge
    /// into it, the far (left) one set back a little so both feet show. A mirrored
    /// placement is a mirror image of this, not the character turned around.
    /// </summary>
    private static BodyFigure BuildProfile(Measures m, Skeleton? overrides, PoseData? pose)
    {
        var (w, build, muscle, frame) = (m.W, m.Build, m.Muscle, m.Frame);
        var chestFront = w * (0.5 + 0.15 * build + 0.3 * muscle - 0.12 * frame);
        var backDepth = w * (0.42 + 0.15 * build + 0.1 * muscle);
        var bellyFront = w * (0.36 + 0.8 * build);
        var hipFront = w * (0.4 + 0.35 * build);
        var seat = w * (0.46 + 0.3 * build + 0.25 * frame + 0.05 * muscle);

        // Arms hang straight down, a touch forward; the far arm a little behind the near.
        var armAngle = 4 * Math.PI / 180;
        var armDir = new Point2D(Math.Sin(armAngle), Math.Cos(armAngle));
        var nearShoulder = new Point2D(-w * 0.05, m.ShoulderY + m.ArmTop);
        var nearElbow = Along(nearShoulder, armDir, m.UpperArm);
        var nearWrist = Along(nearElbow, armDir, m.Forearm);
        var farOffset = new Point2D(-w * 0.14, 0);

        // Legs: the near one a touch forward, the far one a touch back, so both show - only
        // just, so standing the far shoe is a sliver behind the near one's heel, not a second
        // shoe poking out behind it (#54).
        var nearHip = new Point2D(w * 0.05, m.HipY);
        var nearKnee = new Point2D(w * 0.12, m.HipY + m.LegLength * 0.5);
        var nearAnkle = new Point2D(w * 0.06, -m.AnkleHeight);
        var farLeg = new Point2D(-w * 0.08, 0);

        var bones = Spine(m, w * 0.02);
        bones.Add(new(HumanoidBone.RightShoulder, new Point2D(0, m.ShoulderY)));
        bones.Add(new(HumanoidBone.RightUpperArm, nearShoulder));
        bones.Add(new(HumanoidBone.RightLowerArm, nearElbow));
        bones.Add(new(HumanoidBone.RightHand, nearWrist));
        bones.Add(new(HumanoidBone.RightUpperLeg, nearHip));
        bones.Add(new(HumanoidBone.RightLowerLeg, nearKnee));
        bones.Add(new(HumanoidBone.RightFoot, nearAnkle));
        bones.Add(new(HumanoidBone.LeftShoulder, Offset(new Point2D(0, m.ShoulderY), farOffset)));
        bones.Add(new(HumanoidBone.LeftUpperArm, Offset(nearShoulder, farOffset)));
        bones.Add(new(HumanoidBone.LeftLowerArm, Offset(nearElbow, farOffset)));
        bones.Add(new(HumanoidBone.LeftHand, Offset(nearWrist, farOffset)));
        bones.Add(new(HumanoidBone.LeftUpperLeg, Offset(nearHip, farLeg)));
        bones.Add(new(HumanoidBone.LeftLowerLeg, Offset(nearKnee, farLeg)));
        bones.Add(new(HumanoidBone.LeftFoot, Offset(nearAnkle, farLeg)));
        var rest = ApplyOverrides(new ViewAngleRestLayout(ViewAngle.Profile, bones), overrides);
        var trunk = TrunkOf(m, rest, pose);
        var baseLayout = trunk.Apply(rest);
        var layout = ApplyPose(baseLayout, pose?.BoneRotations);
        Point2D At(HumanoidBone bone) => layout.Bones.First(p => p.Bone == bone).Position;

        var t = m.TorsoLength;
        var restTorso = new List<Point2D>
        {
            new(m.NeckHalf * 0.9, m.ShoulderY - m.NeckLength * 0.3),
            new(chestFront * 0.8, m.ShoulderY + w * 0.15),
            new(chestFront, m.ShoulderY + w * 0.65),
            new(chestFront * 0.85 + bellyFront * 0.15, m.ShoulderY + t * 0.42),
            new(bellyFront, m.ShoulderY + t * 0.68),
            new(hipFront, m.HipY - t * 0.08),
            new(hipFront * 0.6, m.HipY + m.Below * 0.04),
            new(-seat * 0.7, m.HipY + m.Below * 0.04),
            new(-seat, m.HipY - t * 0.12),
            new(-backDepth * 0.8, m.ShoulderY + t * 0.62),
            new(-backDepth, m.ShoulderY + w * 0.55),
            new(-backDepth * 0.8, m.ShoulderY + w * 0.1),
            new(-m.NeckHalf * 0.9, m.ShoulderY - m.NeckLength * 0.3),
        };
        var torso = restTorso.Select(trunk.Upper).ToList();

        var headPoint = At(HumanoidBone.Head);
        var headTurn = trunk.HeadAngle;
        var headShapes = HeadAt(m, headPoint, headTurn, ViewAngle.Profile, pose?.HeadView);
        var head = headShapes[0];
        var neck = new BodyCapsule(headPoint, At(HumanoidBone.Neck), m.NeckHalf * 1.05, m.NeckHalf * 1.05);
        var limbs = new List<BodyCapsule> { neck };
        var blobs = new List<BodyEllipse>(headShapes);
        var nearLimbs = new List<BodyCapsule>();
        var nearBlobs = new List<BodyEllipse>();

        var arms = new Dictionary<Side, LimbFrame>();
        var legs = new Dictionary<Side, LimbFrame>();
        var hands = new Dictionary<Side, BodyEllipse>();
        var feet = new Dictionary<Side, BodyEllipse>();
        var footLength = m.Below * 0.17;
        foreach (var (side, near) in new[] { (Side.Left, false), (Side.Right, true) })
        {
            var (targetLimbs, targetBlobs) = near ? (nearLimbs, nearBlobs) : (limbs, blobs);
            var (s, e, h) = (At(side.UpperArm), At(side.LowerArm), At(side.Hand));
            arms[side] = new LimbFrame(new BodyCapsule(s, e, m.ArmTop, m.ArmElbow), new BodyCapsule(e, h, m.ArmElbow, m.ArmWrist));
            targetLimbs.Add(arms[side].Upper);
            targetLimbs.Add(arms[side].Lower);
            targetBlobs.Add(hands[side] = m.HandAt(e, h, armDir));

            // Legs merge into the body (a separate near thigh reads as a bowling pin over
            // the hips); only the near foot is drawn on top, so the feet read as two.
            var (hp, kp, ap) = (At(side.UpperLeg), At(side.LowerLeg), At(side.Foot));
            legs[side] = new LimbFrame(new BodyCapsule(hp, kp, m.Thigh * 0.9, m.Knee), new BodyCapsule(kp, ap, m.Knee, m.Ankle));
            limbs.Add(legs[side].Upper);
            limbs.Add(legs[side].Lower);
            var footTurn = FootTilt(m, rest, kp, ap, side.LowerLeg, side.Foot);
            targetBlobs.Add(feet[side] = new BodyEllipse(Offset(ap, Rotate(new Point2D(footLength * 0.3, m.AnkleHeight - m.FootHalfHeight), footTurn)), footLength / 2, m.FootHalfHeight, footTurn));
        }

        var (far, nearSide) = (Side.Left, Side.Right);
        var layers = new List<FigureLayer>
        {
            FigureLayer.Empty(FigureLayerKind.Back),
            new(FigureLayerKind.FarArm, null, [arms[far].Upper, arms[far].Lower], [hands[far]], []),
            new(FigureLayerKind.Body, torso, [neck, legs[far].Upper, legs[far].Lower, legs[nearSide].Upper, legs[nearSide].Lower], [feet[far]], []),
            new(FigureLayerKind.Head, null, [], headShapes, [Seam(headPoint, m.NeckHalf * 1.25)]),
            new(FigureLayerKind.NearFoot, null, [], [feet[nearSide]], []),
            new(FigureLayerKind.NearArm, null, [arms[nearSide].Upper, arms[nearSide].Lower], [hands[nearSide]], [Seam(At(nearSide.UpperArm), m.ArmTop * 1.4)]),
            FigureLayer.Empty(FigureLayerKind.Front),
        };
        var regions = new FigureRegions(head, neck, new TorsoFrame(restTorso, trunk.Bend),
            arms[Side.Left], arms[Side.Right], hands[Side.Left], hands[Side.Right],
            legs[Side.Left], legs[Side.Right], feet[Side.Left], feet[Side.Right]);

        return new BodyFigure(ViewAngle.Profile, rest, baseLayout, layout, torso, limbs, blobs, nearLimbs, nearBlobs,
            ExtentOf(torso, [limbs, nearLimbs], [blobs, nearBlobs]), layers, regions,
            Parts: new FigureParts(AllParts, Joints(m, headPoint, At, m.NeckHalf * 1.25, m.Thigh * 0.9), new SideLegs(
                new FigureLayer(FigureLayerKind.Body, torso, [neck], [], []),
                new FigureLayer(FigureLayerKind.LeftLeg, null, [legs[far].Upper, legs[far].Lower], [feet[far]], []),
                new FigureLayer(FigureLayerKind.RightLeg, null, [legs[nearSide].Upper, legs[nearSide].Lower], [feet[nearSide]], []),
                new FigureLayer(FigureLayerKind.RightLeg, null, [legs[nearSide].Upper, legs[nearSide].Lower], [], [])))) { HeadView = pose?.HeadView };
    }

    /// <summary>
    /// The head as the view it's seen in draws it, the ellipse first: deeper than it's wide, and
    /// with a nose, side on. <paramref name="own"/> is its own view (null: as the body's,
    /// <paramref name="body"/>); it sits on the body's neck whichever that is, and turns about it.
    /// </summary>
    private static List<BodyEllipse> HeadAt(Measures m, Point2D chin, double tilt, ViewAngle body, HeadView? own)
    {
        var view = own?.Angle ?? body;
        var ahead = own?.IsMirrored() == true ? -1 : 1;
        var side = view == ViewAngle.Profile;
        var forward = view switch { ViewAngle.Profile => 0.04, ViewAngle.ThreeQuarter => 0.03, _ => 0 };
        var center = Offset(chin, Rotate(new Point2D(ahead * m.Head * forward, -m.Head / 2), tilt));
        var rx = side ? m.Head * 0.47 * (1 + 0.08 * m.Build) : m.Head * 0.42 * (1 + 0.1 * m.Build);
        var shapes = new List<BodyEllipse> { new(center, rx, m.Head / 2, tilt) };
        // The nose: the one detail that says which way a flat side view is facing.
        if (side)
            shapes.Add(new BodyEllipse(Offset(center, Rotate(new Point2D(ahead * rx * 0.93, m.Head * 0.07), tilt)), m.Head * 0.09, m.Head * 0.07, tilt));
        return shapes;
    }

    private static readonly IReadOnlyList<BodyPart> AllParts = Enum.GetValues<BodyPart>();

    /// <summary>Where each part that can be taken out joins the body: the discs its layers' seams use.</summary>
    private static Dictionary<BodyPart, BodyEllipse> Joints(Measures m, Point2D head, Func<HumanoidBone, Point2D> at, double neck, double thigh) => new()
    {
        [BodyPart.Head] = Seam(head, neck),
        [BodyPart.LeftArm] = Seam(at(Side.Left.UpperArm), m.ArmTop * 1.4),
        [BodyPart.RightArm] = Seam(at(Side.Right.UpperArm), m.ArmTop * 1.4),
        [BodyPart.LeftLeg] = Seam(at(Side.Left.UpperLeg), thigh * 1.5),
        [BodyPart.RightLeg] = Seam(at(Side.Right.UpperLeg), thigh * 1.5),
    };

    /// <summary>The joints down the body's centre line, shared by both views.</summary>
    private static List<BoneRestPose> Spine(Measures m, double lean) =>
    [
        new(HumanoidBone.Hips, new Point2D(0, m.HipY)),
        new(HumanoidBone.Spine, new Point2D(lean * 0.3, m.HipY - m.TorsoLength * 0.3)),
        new(HumanoidBone.Chest, new Point2D(lean * 0.6, m.HipY - m.TorsoLength * 0.65)),
        new(HumanoidBone.Neck, new Point2D(lean, m.ShoulderY)),
        new(HumanoidBone.Head, new Point2D(lean, m.ChinY)),
    ];

    /// <summary>The body's bounding box in figure space (see <see cref="BodyFigure"/>).</summary>
    public static Rect2D Extent(BodyShape body, Skeleton? overrides = null) => Build(body, overrides).Extent;

    /// <summary>The body's bounding box in figure space, seen from <paramref name="angle"/>.</summary>
    public static Rect2D Extent(BodyShape body, ViewAngle angle, Skeleton? overrides = null, PoseData? pose = null) =>
        Build(body, angle, overrides, pose).Extent;

    private static ViewAngleRestLayout ApplyOverrides(ViewAngleRestLayout generated, Skeleton? overrides)
    {
        var moved = overrides?.RestLayouts.FirstOrDefault(l => l.Angle == generated.Angle);
        if (moved is null || moved.Bones.Count == 0)
            return generated;
        return generated with
        {
            Bones = generated.Bones
                .Select(p => moved.Bones.LastOrDefault(o => o.Bone == p.Bone) ?? p)
                .ToList()
        };
    }

    /// <summary>Joints moved by hand in the front view only, moved alike in the partly turned one: as far up or down, a little less far across.</summary>
    private static ViewAngleRestLayout TurnedOverrides(ViewAngleRestLayout turned, ViewAngleRestLayout front, ViewAngleRestLayout moved) => turned with
    {
        Bones = turned.Bones.Select(b => moved.Bones.LastOrDefault(o => o.Bone == b.Bone) is { } to && front.Bones.First(f => f.Bone == b.Bone) is { } from
            ? b with { Position = new Point2D(b.Position.X + (to.Position.X - from.Position.X) * FigureTurn.Cos, b.Position.Y + to.Position.Y - from.Position.Y) }
            : b).ToList()
    };

    private static Rect2D ExtentOf(IReadOnlyList<Point2D> torso, IReadOnlyList<IReadOnlyList<BodyCapsule>> limbGroups, IReadOnlyList<IReadOnlyList<BodyEllipse>> blobGroups)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue;
        void Include(double x, double y, double rx, double ry)
        {
            left = Math.Min(left, x - rx);
            right = Math.Max(right, x + rx);
            top = Math.Min(top, y - ry);
            bottom = Math.Max(bottom, y + ry);
        }

        // The torso is drawn as a smooth closed curve through its points' midpoints, each point
        // pulling the curve towards it (a quadratic per corner), so it never quite reaches them.
        for (var i = 0; torso.Count >= 3 && i < torso.Count; i++)
        {
            var (a, c, b) = (Mid(torso[i], torso[(i + 1) % torso.Count]), torso[(i + 1) % torso.Count], Mid(torso[(i + 1) % torso.Count], torso[(i + 2) % torso.Count]));
            Include(a.X, a.Y, 0, 0);
            var (tx, ty) = (Turn(a.X, c.X, b.X), Turn(a.Y, c.Y, b.Y));
            if (tx is { } x)
                Include(Quad(a.X, c.X, b.X, x), Quad(a.Y, c.Y, b.Y, x), 0, 0);
            if (ty is { } y)
                Include(Quad(a.X, c.X, b.X, y), Quad(a.Y, c.Y, b.Y, y), 0, 0);
        }
        foreach (var c in limbGroups.SelectMany(g => g))
        {
            Include(c.From.X, c.From.Y, c.FromRadius, c.FromRadius);
            Include(c.To.X, c.To.Y, c.ToRadius, c.ToRadius);
        }
        foreach (var e in blobGroups.SelectMany(g => g))
        {
            // A turned ellipse's half-widths along x and y.
            var r = e.RotationDegrees * Math.PI / 180;
            var (cos, sin) = (Math.Cos(r), Math.Sin(r));
            Include(e.Center.X, e.Center.Y,
                Math.Sqrt(e.RadiusX * e.RadiusX * cos * cos + e.RadiusY * e.RadiusY * sin * sin),
                Math.Sqrt(e.RadiusX * e.RadiusX * sin * sin + e.RadiusY * e.RadiusY * cos * cos));
        }
        return Rect2D.FromEdges(left, top, right, bottom);

        // Where a quadratic from a via control c to b turns back along one axis, if it does.
        static double? Turn(double a, double c, double b) =>
            a - 2 * c + b is var d && Math.Abs(d) > 1e-12 && (a - c) / d is var t && t > 0 && t < 1 ? t : null;
        static double Quad(double a, double c, double b, double t) => (1 - t) * (1 - t) * a + 2 * t * (1 - t) * c + t * t * b;
    }

    /// <summary>A round seam zone (see <see cref="FigureLayer.Seams"/>).</summary>
    private static BodyEllipse Seam(Point2D at, double radius) => new(at, radius, radius);

    /// <summary>
    /// How far down the thighs (0 to 1, of their length) touch each other standing in a front
    /// view: where the inner edges of the two thigh capsules - hips <paramref name="legX"/>
    /// either side of the middle, tapering to the knees - meet on the centre line.
    /// </summary>
    private static double ThighsTouch(Measures m, double legX)
    {
        var apart = legX - m.Thigh; // inner edge at the hip, from the centre line
        if (apart >= 0)
            return 0;
        var closing = 0.08 * legX + m.Knee - m.Thigh; // how the edge moves along the thigh (the knee sits at 0.92 legX)
        return closing >= 0 ? 1 : Math.Clamp(apart / closing, 0, 1);
    }

    private static Point2D Mid(Point2D a, Point2D b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);

    private static Point2D Along(Point2D from, Point2D direction, double distance) =>
        new(from.X + direction.X * distance, from.Y + direction.Y * distance);

    private static Point2D Mirror(Point2D p, double sign) => new(p.X * sign, p.Y);

    private static Point2D Offset(Point2D p, Point2D by) => new(p.X + by.X, p.Y + by.Y);

    private static Point2D Normalize(Point2D v, Point2D fallback)
    {
        var length = Math.Sqrt(v.X * v.X + v.Y * v.Y);
        return length < 1e-9 ? fallback : new Point2D(v.X / length, v.Y / length);
    }

    private sealed record Side(
        HumanoidBone Shoulder, HumanoidBone UpperArm, HumanoidBone LowerArm, HumanoidBone Hand,
        HumanoidBone UpperLeg, HumanoidBone LowerLeg, HumanoidBone Foot)
    {
        public static readonly Side Left = new(
            HumanoidBone.LeftShoulder, HumanoidBone.LeftUpperArm, HumanoidBone.LeftLowerArm, HumanoidBone.LeftHand,
            HumanoidBone.LeftUpperLeg, HumanoidBone.LeftLowerLeg, HumanoidBone.LeftFoot);

        public static readonly Side Right = new(
            HumanoidBone.RightShoulder, HumanoidBone.RightUpperArm, HumanoidBone.RightLowerArm, HumanoidBone.RightHand,
            HumanoidBone.RightUpperLeg, HumanoidBone.RightLowerLeg, HumanoidBone.RightFoot);
    }
}

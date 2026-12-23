using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Every valid way to change an arm or a leg on its own (<see cref="LimbElement"/>,
/// docs/faces-and-limbs.md): pure functions. Posing works as a character's limbs do
/// (<see cref="CharacterPosing"/>): the hand reaches for a point and the elbow bends to let it,
/// the elbow swings the whole arm about the shoulder, and the bones never change length - only
/// <see cref="SetLength"/> and resizing do that.
/// </summary>
public static class LimbEditing
{
    public const double MinLengthMm = 2;
    public const double MaxLengthMm = 400;
    public const double MinThicknessMm = 0.5;
    public const double MaxThicknessMm = 80;
    public const double MaxEndSizeMm = 150;

    /// <summary>An arm bent up as if waving, or a leg with its knee a little out, in the middle of <paramref name="panel"/>.</summary>
    public static LimbElement Place(Rect2D panel, LimbPart part, LimbForm form, double lengthMm, ShapeStyle style, ElementLayer layer)
    {
        Point2D At(Point2D from, double degrees, double length) => new(from.X + Math.Cos(degrees * Math.PI / 180) * length, from.Y + Math.Sin(degrees * Math.PI / 180) * length);
        var root = new Point2D(0, 0);
        var joint = At(root, part == LimbPart.Arm ? 25 : 78, lengthMm / 2);
        var tip = At(joint, part == LimbPart.Arm ? -50 : 98, lengthMm / 2);
        var limb = new LimbElement(ElementId.New(), layer, part, root, joint, tip, form, style);
        var box = PanelElements.Bounds(limb);
        return Move(limb, panel.MidX - box.MidX, panel.MidY - box.MidY);
    }

    public static LimbElement Move(LimbElement limb, double dx, double dy) => Mapped(limb, p => new Point2D(p.X + dx, p.Y + dy));

    /// <summary>Bigger or smaller, always in its own proportions: a limb can't be squashed, only posed.</summary>
    public static EditResult<LimbElement> Resize(LimbElement limb, Rect2D bounds)
    {
        var old = PanelElements.Bounds(limb);
        if (old.Width <= 0 || old.Height <= 0)
            return EditResult<LimbElement>.Failure(T("This has no size to resize from."));
        var to = PictureEditing.KeepShape(old, bounds);
        var scale = to.Width / old.Width;
        if (!(scale > 0) || Length(limb) * scale < MinLengthMm)
            return EditResult<LimbElement>.Failure(T("It must be at least {0}mm long.", MinLengthMm));
        return EditResult<LimbElement>.Success(Scale(limb, new PanelContentScale(scale, to.Left - old.Left * scale, to.Top - old.Top * scale)));
    }

    /// <summary>The whole limb scaled, hand and thickness with it; the outline's weight stays, as ink's does.</summary>
    public static LimbElement Scale(LimbElement limb, PanelContentScale scale) => Mapped(limb, scale.Map) with
    {
        Form = limb.Form with { ThicknessMm = limb.Form.ThicknessMm * scale.Scale, EndSizeMm = limb.Form.EndSizeMm * scale.Scale }
    };

    // ---------------------------------------------------------------- posing

    /// <summary>The limb with its turn worked into its joints: where they are on the page. <see cref="FromBaked"/> takes it back, as for a shape (<see cref="ElementRotation.Baked"/>).</summary>
    public static LimbElement Baked(LimbElement limb)
    {
        var frame = PanelElements.Frame(limb);
        return limb.Rotation == 0 ? limb : Mapped(limb, frame.ToPage) with { Rotation = 0 };
    }

    private static LimbElement FromBaked(LimbElement baked, double rotation)
    {
        if (rotation == 0)
            return baked;
        var straight = Mapped(baked, p => RotatedRect.Rotate(p, default, -rotation)) with { Rotation = rotation };
        var centre = PanelElements.Frame(straight).Centre;
        var on = RotatedRect.Rotate(centre, default, rotation);
        return Move(straight, on.X - centre.X, on.Y - centre.Y);
    }

    /// <summary>Puts the hand or foot at <paramref name="target"/> (on the page), or as near as the bones reach, the elbow or knee staying on the side it's on now.</summary>
    public static LimbElement Reach(LimbElement limb, Point2D target)
    {
        var baked = Baked(limb);
        var (root, joint) = (baked.Root, baked.Joint);
        var (upper, lower) = (Distance(root, joint), Distance(joint, baked.Tip));
        var away = Distance(root, target);
        if (upper < 1e-9 || lower < 1e-9 || away < 1e-9)
            return limb;
        var reach = Math.Clamp(away, Math.Abs(upper - lower) + 1e-3 * (upper + lower), upper + lower);
        var toTarget = Math.Atan2(target.Y - root.Y, target.X - root.X);
        var bend = Math.Acos(Math.Clamp((upper * upper + reach * reach - lower * lower) / (2 * upper * reach), -1, 1));
        var side = (baked.Tip.X - root.X) * (joint.Y - root.Y) - (baked.Tip.Y - root.Y) * (joint.X - root.X);
        // Dead straight, an arm bends as its hand is drawn: the elbow under it, away from the thumb.
        bend = side < -1e-9 || Math.Abs(side) <= 1e-9 && limb.Flipped ? -bend : bend;
        return FromBaked(baked with { Joint = Polar(root, toTarget + bend, upper), Tip = Polar(root, toTarget, reach) }, limb.Rotation);
    }

    /// <summary>Swings the limb about its shoulder or hip so the elbow or knee points at <paramref name="target"/> (on the page); the hand rides along, its bend kept.</summary>
    public static LimbElement Swing(LimbElement limb, Point2D target)
    {
        var baked = Baked(limb);
        var root = baked.Root;
        if (Distance(root, target) < 1e-9 || Distance(root, baked.Joint) < 1e-9)
            return limb;
        var turn = (Math.Atan2(target.Y - root.Y, target.X - root.X) - Math.Atan2(baked.Joint.Y - root.Y, baked.Joint.X - root.X)) * 180 / Math.PI;
        return FromBaked(baked with { Joint = RotatedRect.Rotate(baked.Joint, root, turn), Tip = RotatedRect.Rotate(baked.Tip, root, turn) }, limb.Rotation);
    }

    // ---------------------------------------------------------------- form

    /// <summary>Shoulder to wrist along the bones, millimetres.</summary>
    public static double Length(LimbElement limb) => Distance(limb.Root, limb.Joint) + Distance(limb.Joint, limb.Tip);

    /// <summary>Longer or shorter in the same pose, the shoulder or hip staying put; its thickness and hand keep their size.</summary>
    public static LimbElement SetLength(LimbElement limb, double lengthMm)
    {
        var length = Length(limb);
        if (length < 1e-9)
            return limb;
        var baked = Baked(limb);
        var k = Math.Clamp(lengthMm, MinLengthMm, MaxLengthMm) / length;
        var root = baked.Root;
        Point2D Along(Point2D p) => new(root.X + (p.X - root.X) * k, root.Y + (p.Y - root.Y) * k);
        return FromBaked(baked with { Joint = Along(baked.Joint), Tip = Along(baked.Tip) }, limb.Rotation);
    }

    /// <summary>Changes how it's drawn - thickness, hand, style - its joints staying where they are on the page.</summary>
    public static LimbElement SetForm(LimbElement limb, LimbForm form) => FromBaked(Baked(limb) with
    {
        Form = form with
        {
            ThicknessMm = Math.Clamp(form.ThicknessMm, MinThicknessMm, MaxThicknessMm),
            EndSizeMm = form.EndSizeMm is { } size ? Math.Clamp(size, MinThicknessMm, MaxEndSizeMm) : null
        }
    }, limb.Rotation);

    /// <summary>The other way round: a left arm's mirror image, where it is.</summary>
    public static LimbElement Flip(LimbElement limb)
    {
        var middle = PanelElements.Bounds(limb).MidX;
        return Mapped(limb, p => new Point2D(2 * middle - p.X, p.Y)) with { Flipped = !limb.Flipped, Rotation = RotatedRect.Normalize(-limb.Rotation) };
    }

    private static LimbElement Mapped(LimbElement limb, Func<Point2D, Point2D> map) =>
        limb with { Root = map(limb.Root), Joint = map(limb.Joint), Tip = map(limb.Tip) };

    private static Point2D Polar(Point2D from, double radians, double length) => new(from.X + Math.Cos(radians) * length, from.Y + Math.Sin(radians) * length);

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

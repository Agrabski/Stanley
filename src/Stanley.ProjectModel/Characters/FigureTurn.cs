using Stanley.ProjectModel.Geometry;

namespace Stanley.ProjectModel.Characters;

/// <summary>
/// The partly turned view (<see cref="ViewAngle.ThreeQuarter"/>, "Turned" in the app; #140):
/// the front view as if the character had turned a little to face +x, both eyes still showing.
/// It is worked out from the front view's own numbers and art - nothing is drawn for it - so
/// this is the one place that says how much everything moves. A body's rows get narrower as a
/// slab with a front and a back does (<see cref="Row"/>); what's drawn on a round front - a
/// face, a fringe, a shirt's buttons - slides towards the side faced, closing up on that side
/// and opening out on the other (<see cref="Across"/>), while the outline stays where it is.
/// The character's right side is the near one, as in the side view.
/// </summary>
public static class FigureTurn
{
    /// <summary>How far round the body is, degrees: far enough to read as turned, near enough that poses read as they do from the front.</summary>
    public const double Degrees = 40;

    /// <summary>How far out the arms hang, of how far they do from the front.</summary>
    public const double ArmSpread = 0.45;

    /// <summary>How far apart the legs stand, of how far they do from the front.</summary>
    public const double LegSpread = 0.7;

    /// <summary>How far the middle of the face moves, in half-widths of the head.</summary>
    public const double FacePush = 0.36;

    /// <summary>How wide what's drawn on the face itself is, of its width from the front: eyes, a mouth and a blush close up a little as the face turns away.</summary>
    public const double FaceWidth = 0.9;

    /// <summary>How far the middle of the chest moves, in half-widths of the torso.</summary>
    public const double ChestPush = 0.3;

    /// <summary>How far what hangs behind the head (long hair) moves the other way.</summary>
    public const double BehindHead = 0.12;

    /// <summary>How far a hat's brim, which sticks out past the head, moves as a whole towards the side faced.</summary>
    public const double HatPush = 0.2;

    /// <summary>How much of <see cref="FacePush"/> what stands on top of the head (animal ears, a bun each side) leaves out: it's over the middle of the head, not on the front of it.</summary>
    public const double TopStill = 0.65;

    /// <summary>How far what grows from the back (a tail) moves the other way.</summary>
    public const double BehindBody = 0.3;

    /// <summary>Half-widths from the middle beyond which nothing slides any more: just outside the outline, so hair and hats keep theirs.</summary>
    public const double Edge = 1.15;

    public static double Cos { get; } = Math.Cos(Degrees * Math.PI / 180);

    public static double Sin { get; } = Math.Sin(Degrees * Math.PI / 180);

    /// <summary>
    /// The left and right edge of a row of the body <paramref name="half"/> wide either side of the
    /// middle, that reaches <paramref name="front"/> forward and <paramref name="back"/> back: a
    /// belly shows on the side faced, a seat on the other.
    /// </summary>
    public static (double Left, double Right) Row(double half, double front, double back)
    {
        var middle = (front - back) / 2 * Sin;
        var (across, deep) = (half * Cos, (front + back) / 2 * Sin);
        var reach = Math.Sqrt(across * across + deep * deep);
        return (middle - reach, middle + reach);
    }

    /// <summary>Where a point <paramref name="u"/> half-widths from the middle (-1 the near edge, 1 the far one) goes when the middle moves by <paramref name="push"/>. Never folds over itself; the edges all but stay put.</summary>
    public static double Across(double u, double push) => u + push * Slide(u);

    /// <summary>How much narrower (below 1) or wider something at <paramref name="u"/> gets.</summary>
    public static double Squeeze(double u, double push)
    {
        if (Math.Abs(u) >= Edge)
            return 1;
        var e = u / Edge;
        return 1 - push * (2 * e + 6 * e * e * e) * (1 - e * e) / Edge;
    }

    private static double Slide(double u)
    {
        if (Math.Abs(u) >= Edge)
            return 0;
        var e = u / Edge;
        return (1 - e * e) * (1 - e * e) * (1 + e * e);
    }

    /// <summary>
    /// The face's push at height <paramref name="v"/> of the head (-1 the crown, 1 the chin): all of
    /// it over the face and below, less towards the crown, which is where the head turns about -
    /// a bun on top stays on top.
    /// </summary>
    public static double FacePushAt(double v) => FacePush * Ease((v + 1.5) / 1.1);

    /// <summary>The same for what's behind the head: nothing at the crown, all of it from the ears down.</summary>
    public static double BehindHeadAt(double v) => BehindHead * Ease(v + 1);

    /// <summary>
    /// How wide what lies on the shoulders is at height <paramref name="v"/> of the head (1 the chin),
    /// of its width on shoulders seen from the front, when they're seen from the side: as it is down
    /// to the chin, half as wide where it reaches the shoulders - about what shoulders are.
    /// </summary>
    public static double SideShouldersAt(double v) => 1 - 0.5 * Ease(v - 0.9);

    private static double Ease(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    /// <summary>
    /// Whether the far arm goes in front of the body: it hangs behind it, but a hand brought in
    /// over the chest, a hip or the face is in front. Read off the pose, so there's nothing to set -
    /// and either way can be overruled for one panel (docs/limb-layers.md).
    /// </summary>
    public static bool FarArmInFront(IReadOnlyList<Point2D> torso, BodyEllipse? head, Point2D elbow, BodyEllipse hand)
    {
        var at = hand.Center;
        if (at.X >= elbow.X)
            return false; // reaching away from the body
        if (head is { } h)
        {
            var (dx, dy) = (at.X - h.Center.X, at.Y - h.Center.Y);
            var r = -h.RotationDegrees * Math.PI / 180;
            var (x, y) = ((dx * Math.Cos(r) - dy * Math.Sin(r)) / h.RadiusX, (dx * Math.Sin(r) + dy * Math.Cos(r)) / h.RadiusY);
            if (x * x + y * y < 1)
                return true;
        }
        return IsInside(torso, at);
    }

    /// <summary>
    /// Whether only the forearm and hand of a far arm in front (<see cref="FarArmInFront"/>) lie over
    /// the body, the upper arm coming out from behind it: a hand on a hip, the elbow out to the side.
    /// With the elbow over the body too, the whole arm has been brought round in front.
    /// </summary>
    public static bool FarShoulderBehind(IReadOnlyList<Point2D> torso, Point2D elbow) => torso.Count > 0 && !IsInside(torso, elbow);

    private static bool IsInside(IReadOnlyList<Point2D> torso, Point2D at)
    {
        var inside = false;
        for (var i = 0; i < torso.Count; i++)
        {
            var (a, b) = (torso[i], torso[(i + 1) % torso.Count]);
            if (a.Y > at.Y != b.Y > at.Y && at.X < a.X + (b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y))
                inside = !inside;
        }
        return inside;
    }
}

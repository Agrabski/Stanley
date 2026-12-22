using System.Text.Json.Serialization;
using Stanley.ProjectModel.Geometry;

namespace Stanley.ProjectModel.Bubbles;

/// <summary>
/// A single tail: where it leaves the outline (<see cref="AttachmentT"/>, a 0-1
/// fraction along the ring) and where it points (<see cref="Target"/>, a free point in
/// the bubble's coordinate space). A <see cref="Bubble"/> can hold any number of
/// these; each is rendered as its own polygon and unioned independently
/// (<c>Stanley.Rendering</c>), which is why adding another tail needs no special case.
/// <see cref="AttachmentT"/> only means something on the outline it was measured on: rescaling
/// that outline keeps its spot, but swapping in a different one (a new style's) has to carry
/// it across by direction (<see cref="AnchorRing.TowardsT"/>) or the tail jumps.
/// </summary>
public sealed record BubbleTail(double AttachmentT, Point2D Target, TailKind Kind)
{
    /// <summary>
    /// How far the tail bows out sideways (#172): the distance from the middle of the straight
    /// line between base and tip to the curve's middle, as a fraction of that line's length - so
    /// the curve keeps its look while either end moves or the panel scales. Positive bows to the
    /// left of someone walking from base to tip (on the page, where y runs down); 0 is a
    /// straight tail, and absent from files.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Bend { get; init; }

    /// <summary>The control point of the tail's centre line, a quadratic curve from <paramref name="from"/> (its base) to <see cref="Target"/>.</summary>
    public Point2D Control(Point2D from) => new(
        (from.X + Target.X) / 2 + (Target.Y - from.Y) * Bend * 2,
        (from.Y + Target.Y) / 2 - (Target.X - from.X) * Bend * 2);

    /// <summary>A point on the tail's centre line: <paramref name="t"/> 0 at its base (<paramref name="from"/>), 1 at its tip, 0.5 where it's bent from.</summary>
    public Point2D PointOn(Point2D from, double t)
    {
        var c = Control(from);
        var u = 1 - t;
        return new Point2D(
            u * u * from.X + 2 * u * t * c.X + t * t * Target.X,
            u * u * from.Y + 2 * u * t * c.Y + t * t * Target.Y);
    }
}

using System.Text.Json.Serialization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Issues;

/// <summary>Whether a <see cref="LimbElement"/> is an arm or a leg: which ends it's offered, and what it's called.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<LimbPart>))]
public enum LimbPart
{
    Arm,
    Leg
}

/// <summary>
/// How a <see cref="LimbElement"/> is drawn along its bones: what <see cref="LimbModule"/> is to a
/// character built from shapes, in page millimetres.
/// </summary>
/// <param name="ThicknessMm">Its width at the shoulder or hip.</param>
/// <param name="Taper">For <see cref="LimbStyle.Taper"/>: how much thinner the end is, 0-0.9; null = 0.5.</param>
/// <param name="End">The hand or foot; null = the limb just ends, round.</param>
/// <param name="EndSizeMm">The side of the square box the hand or foot hangs in; null = twice the thickness.</param>
/// <param name="Upper">For <see cref="LimbStyle.Pieces"/>: the upper arm's or thigh's shape.</param>
/// <param name="Lower">For <see cref="LimbStyle.Pieces"/>: the forearm's or shin's.</param>
public sealed record LimbForm(
    LimbStyle Style,
    double ThicknessMm,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Taper = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ModuleShape? End = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? EndSizeMm = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ModuleShape? Upper = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ModuleShape? Lower = null);

/// <summary>
/// An arm or a leg on its own, belonging to no character (docs/faces-and-limbs.md): what a tyre
/// needs to walk. Drawn by the same rig as the limbs of a character built from shapes
/// (<see cref="ModularRig.FreeLimb"/>), from its three joints on the page - so it's posed by
/// moving those, its bones keeping their lengths.
/// </summary>
/// <param name="Root">The shoulder or hip, page millimetres.</param>
/// <param name="Joint">The elbow or knee.</param>
/// <param name="Tip">The wrist or ankle.</param>
/// <param name="Style">The skin's fill and the outline round the whole limb.</param>
public sealed record LimbElement(ElementId Id, ElementLayer Layer, LimbPart Part, Point2D Root, Point2D Joint, Point2D Tip, LimbForm Form, ShapeStyle Style)
    : PanelElement(Id, Layer)
{
    /// <summary>The hand or foot drawn mirrored: its thumb or toes to the other side.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Flipped { get; init; }

    /// <summary>A <see cref="LimbStyle.Stick"/>'s thickness as a part of the limb's own: a thin line, that still grows with it.</summary>
    private const double StickFraction = 0.2;

    /// <summary>What the limb draws, and the box around it (outline not counted, as for any shape).</summary>
    public (FigureLayer Layer, Rect2D Extent) Figure()
    {
        var stick = Form.Style == LimbStyle.Stick;
        var limb = new LimbModule(stick ? LimbStyle.Tube : Form.Style, 1, stick ? Form.ThicknessMm * StickFraction : Form.ThicknessMm, Form.Taper,
            End: Form.End, EndSize: Form.EndSizeMm ?? 2 * Form.ThicknessMm, Upper: Form.Upper, Lower: Form.Lower);
        return ModularRig.FreeLimb(limb, Root, Joint, Tip, Part == LimbPart.Arm, Flipped);
    }
}

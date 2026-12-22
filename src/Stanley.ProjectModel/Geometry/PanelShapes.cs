using System.Text.Json.Serialization;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Geometry;

/// <summary>
/// What a panel's outline means, beyond its raw anchors - so a resize regenerates the
/// right shape (<see cref="PanelShapes"/>) instead of stretching it. Kept on <see cref="Issues.Panel"/>
/// itself, the same way <c>BubbleStylePreset</c> sits beside a bubble's shape.
/// </summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PanelKind>))]
public enum PanelKind
{
    /// <summary>The default: an axis-aligned box, tiling the page grid.</summary>
    Rectangle,

    /// <summary>A scalloped thought cloud (Insert › Thought cloud): floats over the grid rather than tiling it.</summary>
    Cloud,

    /// <summary>A box with rounded corners (Panel › Shape). Like every shape below it tiles the grid by its box, as a rectangle does (docs/panel-shapes.md).</summary>
    Rounded,

    /// <summary>A circle or ellipse filling its box.</summary>
    Ellipse,

    /// <summary>A diamond: a corner at the middle of each side of its box.</summary>
    Diamond,

    /// <summary>A six-sided panel, pointed left and right.</summary>
    Hexagon,

    /// <summary>A spiky burst, for a bang or a shout.</summary>
    Burst,

    /// <summary>
    /// One half of a panel split along a slanted line (Panel › Split › Slanted): four corners, in
    /// the order top left, top right, bottom right, bottom left, any of which may sit in from its
    /// box's corner. A resize moves the corners lying on the edge that moved and leaves the others
    /// where they are (<see cref="PanelShapes.Slanted"/>), so the slant stays put.
    /// </summary>
    Slanted,

    /// <summary>An outline edited by hand, point by point (Panel › Edit Outline): a resize stretches it to its new box.</summary>
    Custom
}

/// <summary>Pure <c>bounds -&gt; anchors</c> generators for panel shapes, the same shape the preset tables (<see cref="Bubbles.BubbleStylePresets"/>, <see cref="MetricPaperSizes"/>) use.</summary>
public static class PanelShapes
{
    /// <summary>An axis-aligned rectangular panel - the default a panel-layout editor creates and resizes; an arbitrary <see cref="PanelShape"/> is still the escape hatch for hand-edited panel outlines.</summary>
    public static PanelShape Rectangle(Rect2D bounds) => new([
        Corner(bounds.Left, bounds.Top),
        Corner(bounds.Right, bounds.Top),
        Corner(bounds.Right, bounds.Bottom),
        Corner(bounds.Left, bounds.Bottom)
    ]);

    /// <summary>
    /// A thought-cloud outline filling <paramref name="bounds"/>: a ring of <see cref="Lobes"/>
    /// rounded bumps around a base ellipse, each bump's peak touching the ellipse
    /// (<c>r=1</c>) and each valley between two bumps riding <see cref="BumpAmplitude"/>
    /// inward from it - "puffy", not "spiky", and never bulging past <paramref name="bounds"/>
    /// the way a symmetric wave (peaks riding out as far as valleys ride in) would. Deterministic
    /// (same bounds always give the same anchors), so a resize just calls this again at the new
    /// bounds instead of stretching the old scallops into ovals.
    /// </summary>
    public static PanelShape Cloud(Rect2D bounds)
    {
        const int lobes = Lobes;
        const int perLobe = AnchorsPerLobe;
        const double amplitude = BumpAmplitude;

        var n = lobes * perLobe;
        var cx = bounds.MidX;
        var cy = bounds.MidY;
        var rx = bounds.Width / 2;
        var ry = bounds.Height / 2;
        var dTheta = Math.PI * 2 / n;
        // The standard cubic-bezier handle length for a sampled parametric curve: a third of
        // the step, scaled by the curve's own speed there, so consecutive segments join smoothly.
        var handleScale = dTheta / 3.0;

        // r ranges from 1 (a bump's peak, cos = 1) down to 1 - 2*amplitude (a valley, cos = -1) -
        // never above 1, so the ring never reaches past the ellipse bounds already inscribes.
        double RadiusAt(double theta) => 1 - amplitude + amplitude * Math.Cos(lobes * theta);

        Point2D PositionAt(double theta)
        {
            var r = RadiusAt(theta);
            return new Point2D(cx + rx * r * Math.Cos(theta), cy + ry * r * Math.Sin(theta));
        }

        Point2D TangentAt(double theta)
        {
            var r = RadiusAt(theta);
            var dr = -amplitude * lobes * Math.Sin(lobes * theta);
            return new Point2D(
                rx * (dr * Math.Cos(theta) - r * Math.Sin(theta)),
                ry * (dr * Math.Sin(theta) + r * Math.Cos(theta)));
        }

        var anchors = new List<ShapeAnchor>(n);
        for (var i = 0; i < n; i++)
        {
            var theta = dTheta * i;
            var p = PositionAt(theta);
            var t = TangentAt(theta);
            var inHandle = new Point2D(p.X - t.X * handleScale, p.Y - t.Y * handleScale);
            var outHandle = new Point2D(p.X + t.X * handleScale, p.Y + t.Y * handleScale);
            anchors.Add(new ShapeAnchor(p, inHandle, outHandle, AnchorHandleKind.Smooth));
        }
        return new PanelShape(anchors);
    }

    /// <summary>
    /// The outline a panel of <paramref name="kind"/> has at <paramref name="bounds"/> - or null for
    /// the kinds whose outline isn't made from the box alone (<see cref="PanelKind.Slanted"/>,
    /// <see cref="PanelKind.Custom"/>). Every outline made here has its anchor points' box
    /// (<see cref="AnchorRing.BoundingBox"/>) exactly on <paramref name="bounds"/>, which every layout
    /// operation reads a panel's size back from - one a little short of it would shrink at every move.
    /// </summary>
    public static PanelShape? For(PanelKind kind, Rect2D bounds) => kind switch
    {
        PanelKind.Rectangle => Rectangle(bounds),
        PanelKind.Cloud => Cloud(bounds),
        PanelKind.Rounded => Rounded(bounds),
        PanelKind.Ellipse => new PanelShape(AnchorRing.Ellipse(bounds)),
        PanelKind.Diamond => Diamond(bounds),
        PanelKind.Hexagon => Hexagon(bounds),
        PanelKind.Burst => Burst(bounds),
        _ => null
    };

    /// <summary>Whether <paramref name="kind"/>'s outline is made from its box alone, so a resize just makes it again (<see cref="For"/>).</summary>
    public static bool IsGenerated(PanelKind kind) => kind is not (PanelKind.Slanted or PanelKind.Custom);

    /// <summary>How far a rounded panel's corners are cut, as a part of its shorter side - and never more than <see cref="MaxCornerRadiusMm"/>, so a big panel's corners don't balloon.</summary>
    public const double CornerRadiusFraction = 0.12;

    public const double MaxCornerRadiusMm = 8;

    /// <summary>A box with quarter-circle corners: two anchors a corner, the curve between them.</summary>
    public static PanelShape Rounded(Rect2D b)
    {
        const double kappa = 0.5522848;
        var r = Math.Min(Math.Min(b.Width, b.Height) * CornerRadiusFraction, MaxCornerRadiusMm);
        var k = r * (1 - kappa);

        // Each corner: where the straight edge ends, the handle towards the corner, and the same leaving it.
        static ShapeAnchor Into(Point2D p, Point2D handle) => new(p, p, handle, AnchorHandleKind.Corner);
        static ShapeAnchor OutOf(Point2D p, Point2D handle) => new(p, handle, p, AnchorHandleKind.Corner);

        return new PanelShape(
        [
            OutOf(new Point2D(b.Left + r, b.Top), new Point2D(b.Left + k, b.Top)),
            Into(new Point2D(b.Right - r, b.Top), new Point2D(b.Right - k, b.Top)),
            OutOf(new Point2D(b.Right, b.Top + r), new Point2D(b.Right, b.Top + k)),
            Into(new Point2D(b.Right, b.Bottom - r), new Point2D(b.Right, b.Bottom - k)),
            OutOf(new Point2D(b.Right - r, b.Bottom), new Point2D(b.Right - k, b.Bottom)),
            Into(new Point2D(b.Left + r, b.Bottom), new Point2D(b.Left + k, b.Bottom)),
            OutOf(new Point2D(b.Left, b.Bottom - r), new Point2D(b.Left, b.Bottom - k)),
            Into(new Point2D(b.Left, b.Top + r), new Point2D(b.Left, b.Top + k))
        ]);
    }

    public static PanelShape Diamond(Rect2D b) => new(
    [
        Corner(b.MidX, b.Top),
        Corner(b.Right, b.MidY),
        Corner(b.MidX, b.Bottom),
        Corner(b.Left, b.MidY)
    ]);

    /// <summary>Six sides, pointed left and right, its flat top and bottom half the box's width.</summary>
    public static PanelShape Hexagon(Rect2D b) => new(
    [
        Corner(b.Left + b.Width / 4, b.Top),
        Corner(b.Right - b.Width / 4, b.Top),
        Corner(b.Right, b.MidY),
        Corner(b.Right - b.Width / 4, b.Bottom),
        Corner(b.Left + b.Width / 4, b.Bottom),
        Corner(b.Left, b.MidY)
    ]);

    /// <summary>How many spikes a burst has - a multiple of 4, so one points at the middle of each side of its box and the outline's box is the panel's (as <see cref="Lobes"/> for a cloud).</summary>
    public const int BurstSpikes = 16;

    /// <summary>How deep a burst's notches go, as a part of the way in from the spikes' ellipse to the centre.</summary>
    public const double BurstDepth = 0.2;

    /// <summary>A spiky burst: <see cref="BurstSpikes"/> points on the ellipse filling <paramref name="b"/>, a notch between each two.</summary>
    public static PanelShape Burst(Rect2D b)
    {
        var anchors = new List<ShapeAnchor>(BurstSpikes * 2);
        var step = Math.PI / BurstSpikes;
        for (var i = 0; i < BurstSpikes * 2; i++)
        {
            var radius = i % 2 == 0 ? 1 : 1 - BurstDepth;
            // Starting at the top and going clockwise. The four compass spikes are put exactly on the box rather than left to a cosine's last bit.
            var theta = -Math.PI / 2 + i * step;
            var quarter = i % (BurstSpikes / 2) == 0 ? i / (BurstSpikes / 2) : -1;
            var (cos, sin) = quarter switch { 0 => (0.0, -1.0), 1 => (1.0, 0.0), 2 => (0.0, 1.0), 3 => (-1.0, 0.0), _ => (Math.Cos(theta), Math.Sin(theta)) };
            anchors.Add(Corner(b.MidX + b.Width / 2 * radius * cos, b.MidY + b.Height / 2 * radius * sin));
        }
        return new PanelShape(anchors);
    }

    /// <summary>
    /// A slanted half (<see cref="PanelKind.Slanted"/>) taken from the box <paramref name="from"/> to
    /// <paramref name="to"/>. Moved as it is, it's just carried along. Where one edge of the box
    /// moved, the corners lying on it go with it and the rest stay where they are on the page
    /// (pushed along only where the edge reaches them) - so a slanted gutter doesn't swing when the
    /// panel's far side is dragged, and stays a gutter's width from the half across it when the edge
    /// above or below both of them moves. Anything else - a re-tile, both sides moving - stretches it.
    /// </summary>
    public static PanelShape Slanted(PanelShape shape, Rect2D from, Rect2D to)
    {
        return new PanelShape(shape.Anchors
            .Select(a => Corner(Follow(a.Point.X, from.Left, from.Right, to.Left, to.Right), Follow(a.Point.Y, from.Top, from.Bottom, to.Top, to.Bottom)))
            .ToList());
    }

    private static double Follow(double value, double fromLo, double fromHi, double toLo, double toHi)
    {
        const double same = 1e-6;
        if (Math.Abs((toHi - toLo) - (fromHi - fromLo)) < same)
            return value + (toLo - fromLo);
        if (Math.Abs(toLo - fromLo) < same)
            return Math.Abs(value - fromHi) < same ? toHi : Math.Min(value, toHi);
        if (Math.Abs(toHi - fromHi) < same)
            return Math.Abs(value - fromLo) < same ? toLo : Math.Max(value, toLo);
        return fromHi - fromLo < same ? toLo : toLo + (value - fromLo) / (fromHi - fromLo) * (toHi - toLo);
    }

    /// <summary>
    /// How many bumps a thought cloud's outline has around its perimeter. A multiple of 4 so an
    /// anchor always lands exactly on all four compass points (0/90/180/270 degrees) at a bump's
    /// full radius - which keeps <see cref="AnchorRing.BoundingBox"/> of the result exactly the
    /// size of the bounds given to <see cref="Cloud"/>, rather than a little short of it on some
    /// axis. That matters beyond looks: a panel-layout move reads a panel's current size from
    /// that same bounding box before calling <see cref="Cloud"/> again, so any systematic
    /// shortfall would compound into a slow shrink every time a cloud panel is dragged.
    /// </summary>
    public const int Lobes = 8;

    /// <summary>Anchors sampled per bump (a peak and a valley) - enough to keep every bump visibly round rather than faceted.</summary>
    public const int AnchorsPerLobe = 2;

    /// <summary>How far a valley dips in from the peaks' ellipse, as a fraction of that ellipse's own radius.</summary>
    public const double BumpAmplitude = 0.14;

    private static ShapeAnchor Corner(double x, double y)
    {
        var p = new Point2D(x, y);
        return new ShapeAnchor(p, p, p, AnchorHandleKind.Corner);
    }
}

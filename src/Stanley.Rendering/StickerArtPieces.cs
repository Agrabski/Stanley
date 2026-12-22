using System.Collections.Concurrent;
using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.Rendering;

/// <summary>
/// Maps drawn art from template space onto a character (docs/sticker-system.md §3, §5).
/// Every template is the default body standing, 1000 units tall (origin at the ground
/// between the feet, y down), so a template point divided by 1000 is a point of the
/// default figure. Each region maps the template's version of itself onto the
/// character's: the head ellipse onto the head ellipse, the torso row by row, a limb
/// segment along and across.
/// </summary>
public static class RegionMapping
{
    public const double TemplateUnits = 1000;

    private static readonly ConcurrentDictionary<ViewAngle, BodyFigure> Templates = new();

    /// <summary>The default body at rest, as a template draws it for <paramref name="view"/>.</summary>
    public static BodyFigure Template(ViewAngle view) => Templates.GetOrAdd(view, v => BodyRig.Build(BodyShape.Default, v));

    /// <summary>
    /// Every point of the template's region onto the character's (<paramref name="figure"/>),
    /// template units in, figure space out - the art hugs the character's outline.
    /// </summary>
    /// <param name="art">Which way round the art was drawn; only a partly turned figure asks (<see cref="ArtSource"/>).</param>
    public static Func<Point2D, Point2D> Warp(BodyFigure figure, BodyRegion region, LimbSide side, LimbSide? partSide, ArtSource art = default)
    {
        var head = OnHead(figure, region, side, partSide, art);
        return Gather(figure, region, art) is { } gather ? p => gather(head(p)) : head;
    }

    /// <summary>
    /// For a hat that comes down over the shoulders (a hood that's up) cut for shoulders seen from the
    /// front or partly turned, on a body side on whose head looks another way: drawn in below the
    /// chin, so its corners lie on the shoulders there are instead of standing out past the chest
    /// and the back. Null for everything else.
    /// </summary>
    private static Func<Point2D, Point2D>? Gather(BodyFigure figure, BodyRegion region, ArtSource art)
    {
        if (region != BodyRegion.Head || art.Slot != StickerSlots.Headwear || figure.Angle != ViewAngle.Profile || figure.AngleOf(region) == ViewAngle.Profile)
            return null;
        var head = figure.Regions.Head;
        return p =>
        {
            var local = Rotate(new Point2D(p.X - head.Center.X, p.Y - head.Center.Y), -head.RotationDegrees);
            var gathered = Rotate(new Point2D(local.X * FigureTurn.SideShouldersAt(local.Y / head.RadiusY), local.Y), head.RotationDegrees);
            return new Point2D(head.Center.X + gathered.X, head.Center.Y + gathered.Y);
        };
    }

    /// <summary><see cref="Warp"/>, whichever way the body under a head faces.</summary>
    private static Func<Point2D, Point2D> OnHead(BodyFigure figure, BodyRegion region, LimbSide side, LimbSide? partSide, ArtSource art)
    {
        var plain = Hug(figure, region, side, partSide, art);
        if (Turn(figure, region, art) is { } turn)
            return p => turn(plain(p));
        return LookBack(figure, region, art) is { } back ? p => back(plain(p)) : plain;
    }

    /// <summary>
    /// For art drawn facing one way (a profile, or art for the turned view) on a head facing the
    /// other (<see cref="BodyFigure.IsMirrored"/>): the head as if it faced ahead to as it is. Null for
    /// everything else - front art isn't mirrored, only turned the other way, so a parting or a
    /// patch over one eye stays on its own side.
    /// </summary>
    private static Func<Point2D, Point2D>? LookBack(BodyFigure figure, BodyRegion region, ArtSource art)
    {
        if (!art.Mirrors(figure, region))
            return null;
        var head = figure.Regions.Head;
        return p =>
        {
            var local = Rotate(new Point2D(p.X - head.Center.X, p.Y - head.Center.Y), -head.RotationDegrees);
            var back = Rotate(new Point2D(-local.X, local.Y), head.RotationDegrees);
            return new Point2D(head.Center.X + back.X, head.Center.Y + back.Y);
        };
    }

    /// <summary><see cref="Warp"/> before what's drawn on the front of a head turns with it.</summary>
    private static Func<Point2D, Point2D> Hug(BodyFigure figure, BodyRegion region, LimbSide side, LimbSide? partSide, ArtSource art)
    {
        var view = art.DrawnFor(figure, region);
        var template = Template(view);
        var (sourceSide, mirror) = figure.Angle == ViewAngle.ThreeQuarter && view == ViewAngle.Front && region == BodyRegion.Foot
            ? (LimbSide.Left, partSide != LimbSide.Left) // turned, both feet point the way the left one does in a front view
            : SourceSide(view, region, side, partSide);
        mirror ^= art.Flips(figure, region);
        var push = art.Turns(figure, region) ? (art.Behind ? -FigureTurn.BehindBody : FigureTurn.ChestPush) : 0;
        return p =>
        {
            var t = new Point2D(p.X / TemplateUnits * (mirror ? -1 : 1), p.Y / TemplateUnits);
            return region switch
            {
                BodyRegion.Head => Ellipse(template.Regions.Head, figure.Regions.Head, t),
                BodyRegion.Hand => Ellipse(template.Regions.Hand(sourceSide), figure.Regions.Hand(side), t),
                BodyRegion.Foot => Ellipse(template.Regions.Foot(sourceSide), figure.Regions.Foot(side), t),
                BodyRegion.Neck => Segment(template.Regions.Neck, figure.Regions.Neck, t),
                BodyRegion.Arm => Limb(template.Regions.Arm(sourceSide), figure.Regions.Arm(side), t),
                BodyRegion.Leg => Limb(template.Regions.Leg(sourceSide), figure.Regions.Leg(side), t),
                _ => Torso(template.Regions.Torso, figure.Regions.Torso, t, region == BodyRegion.Torso ? push : 0),
            };
        };
    }

    /// <summary>
    /// For front art on a partly turned head: where a point of the figure's head, as
    /// the front art lies on it, goes when the head turns (<see cref="FigureTurn"/>), to
    /// whichever side it faces. Null when nothing turns. (On a torso the turn is part of going through its rows; an arm or leg has none.)
    /// </summary>
    public static Func<Point2D, Point2D>? Turn(BodyFigure figure, BodyRegion region, ArtSource art)
    {
        if (region != BodyRegion.Head || !art.Turns(figure, region))
            return null;
        var head = figure.Regions.Head;
        var ahead = figure.IsMirrored(region) ? -1 : 1;
        return p =>
        {
            var local = Rotate(new Point2D(p.X - head.Center.X, p.Y - head.Center.Y), -head.RotationDegrees);
            var (u, v) = (ahead * local.X / head.RadiusX, local.Y / head.RadiusY);
            u = art.Behind ? u - FigureTurn.BehindHeadAt(v) : FigureTurn.Across(u * art.FaceWidth, art.FacePushAt(v)) + art.HatPushAt(v) * Math.Min(1, u * u);
            var turned = Rotate(new Point2D(ahead * u * head.RadiusX, local.Y), head.RotationDegrees);
            return new Point2D(head.Center.X + turned.X, head.Center.Y + turned.Y);
        };
    }

    /// <summary>
    /// The rigid placement of art pinned at <paramref name="centre"/> (template units): moved
    /// to where the region takes that point, turned as the region is turned there, and
    /// scaled by the region's size (head height, torso length, segment length) - so eyes
    /// keep their shape on any head. Front art on a partly turned figure is also squeezed
    /// sideways as much as the surface it's on, unless <paramref name="turn"/> says the caller
    /// takes it through <see cref="Turn"/> itself (a picture or a text can only be squeezed;
    /// drawn eyes can each go their own way).
    /// </summary>
    public static SKMatrix Pin(BodyFigure figure, BodyRegion region, LimbSide side, LimbSide? partSide, Point2D centre, ArtSource art = default, bool turn = true)
    {
        var view = art.DrawnFor(figure, region);
        var template = Template(view);
        var (sourceSide, mirror) = SourceSide(view, region, side, partSide);
        mirror ^= art.Flips(figure, region);
        var hugged = Hug(figure, region, side, partSide, art)(centre);
        var anchor = !turn ? hugged : Turn(figure, region, art) is { } round ? round(hugged) : LookBack(figure, region, art) is { } back ? back(hugged) : hugged;
        var ahead = art.Mirrors(figure, region) ? -1 : 1;
        var squeeze = turn && art.Turns(figure, region) ? SqueezeAt(figure, region, hugged, art) : 1;
        var (scale, degrees) = region switch
        {
            BodyRegion.Head => (figure.Regions.Head.RadiusY / template.Regions.Head.RadiusY, figure.Regions.Head.RotationDegrees - template.Regions.Head.RotationDegrees),
            BodyRegion.Hand => EllipseScale(template.Regions.Hand(sourceSide), figure.Regions.Hand(side)),
            BodyRegion.Foot => EllipseScale(template.Regions.Foot(sourceSide), figure.Regions.Foot(side)),
            BodyRegion.Neck => SegmentScale(template.Regions.Neck, figure.Regions.Neck),
            BodyRegion.Arm => LimbScale(template.Regions.Arm(sourceSide), figure.Regions.Arm(side), centre, mirror),
            BodyRegion.Leg => LimbScale(template.Regions.Leg(sourceSide), figure.Regions.Leg(side), centre, mirror),
            _ => TorsoScale(template.Regions.Torso, figure.Regions.Torso, centre),
        };
        var c = new SKPoint((float)(centre.X / TemplateUnits), (float)(centre.Y / TemplateUnits));
        return SKMatrix.CreateScale((float)(1 / TemplateUnits), (float)(1 / TemplateUnits))
            .PostConcat(SKMatrix.CreateScale(mirror ? -1 : 1, 1, c.X, c.Y))
            .PostConcat(SKMatrix.CreateTranslation(-c.X, -c.Y))
            .PostConcat(SKMatrix.CreateScale((float)(ahead * scale * squeeze), (float)scale))
            .PostConcat(SKMatrix.CreateRotationDegrees((float)degrees))
            .PostConcat(SKMatrix.CreateTranslation((float)anchor.X, (float)anchor.Y));
    }

    /// <summary>How much narrower front art at <paramref name="at"/> (figure space, before the head turns) looks on a partly turned figure.</summary>
    private static double SqueezeAt(BodyFigure figure, BodyRegion region, Point2D at, ArtSource art)
    {
        switch (region)
        {
            case BodyRegion.Head when !art.Behind:
                var head = figure.Regions.Head;
                var local = Rotate(new Point2D(at.X - head.Center.X, at.Y - head.Center.Y), -head.RotationDegrees);
                return art.FaceWidth * FigureTurn.Squeeze((figure.IsMirrored(region) ? -1 : 1) * local.X / head.RadiusX * art.FaceWidth, art.FacePushAt(local.Y / head.RadiusY));
            case BodyRegion.Torso when !art.Behind:
                return FigureTurn.Cos;
            default:
                return 1;
        }
    }

    /// <summary>
    /// <paramref name="figure"/> with its head standing in for the torso it hasn't got
    /// (docs/shape-characters.md: a creature that's a head on legs), so a tail has something to
    /// grow from; the figure itself if it has a torso, or no head either.
    /// </summary>
    internal static BodyFigure HeadAsTorso(BodyFigure figure)
    {
        if (figure.Has(BodyRegion.Torso) || !figure.Has(BodyRegion.Head))
            return figure;
        var head = figure.Regions.Head;
        var outline = Enumerable.Range(0, 24).Select(i =>
        {
            var (sin, cos) = Math.SinCos(i * Math.PI / 12);
            var p = Rotate(new Point2D(head.RadiusX * sin, -head.RadiusY * cos), head.RotationDegrees);
            return new Point2D(head.Center.X + p.X, head.Center.Y + p.Y);
        }).ToList();
        var bend = new TrunkBend([head.Center.Y], [SegmentTransform.Identity(head.Center)], default);
        return figure with
        {
            Regions = figure.Regions with { Torso = new TorsoFrame(outline, bend) },
            Absent = figure.Absent!.Where(p => p.Region != BodyRegion.Torso).ToHashSet(),
        };
    }

    /// <summary>
    /// A move on the character (<paramref name="figureDelta"/>, figure space) as a move in
    /// template units for art on <paramref name="region"/> - what dragging drawn art on the
    /// stage adds to its offset. Undoes the region's local turn and scale.
    /// </summary>
    public static Point2D ToTemplate(BodyFigure figure, BodyRegion region, LimbSide? partSide, Point2D figureDelta)
    {
        if (region == BodyRegion.Torso)
            figure = HeadAsTorso(figure);
        var (centre, _) = StickerImport.RegionBox(default(ArtSource).DrawnFor(figure, region), region);
        var pin = Pin(figure, region, partSide ?? LimbSide.Right, partSide, centre);
        if (!pin.TryInvert(out var inverse))
            return default;
        var v = inverse.MapVector((float)figureDelta.X, (float)figureDelta.Y);
        return new Point2D(v.X, v.Y);
    }

    /// <summary>The frame a fabric on art lies in: the region's, near <paramref name="at"/> (figure space).</summary>
    internal static SKMatrix FabricFrame(BodyFigure figure, BodyRegion region, LimbSide side, Point2D at) => region switch
    {
        BodyRegion.Head => StickerCovers.EllipseFrame(figure.Regions.Head),
        BodyRegion.Hand => StickerCovers.EllipseFrame(figure.Regions.Hand(side)),
        BodyRegion.Foot => StickerCovers.EllipseFrame(figure.Regions.Foot(side)),
        BodyRegion.Arm or BodyRegion.Leg => LimbFabricFrame(region == BodyRegion.Arm ? figure.Regions.Arm(side) : figure.Regions.Leg(side), at),
        BodyRegion.Neck => StickerCovers.SegmentFrame(figure.Regions.Neck),
        _ => StickerCovers.Frame(at, figure.Regions.Torso.Bend.AngleAt(figure.Regions.Torso.Bottom - 0.5 * (figure.Regions.Torso.Bottom - figure.Regions.Torso.Top))),
    };

    /// <summary>
    /// Art for both limbs is drawn once, on the template's right limb (the near one side
    /// on). The left limb gets it mirrored across the body in a front view, or carried over
    /// along and across the limb side on, or partly turned. A part for one side is drawn on that side.
    /// </summary>
    private static (LimbSide Source, bool Mirror) SourceSide(ViewAngle view, BodyRegion region, LimbSide side, LimbSide? partSide)
    {
        if (region is not (BodyRegion.Arm or BodyRegion.Leg or BodyRegion.Hand or BodyRegion.Foot))
            return (side, false);
        if (partSide is { } only)
            return (only, false);
        if (side == LimbSide.Right)
            return (LimbSide.Right, false);
        return view == ViewAngle.Front ? (LimbSide.Left, true) : (LimbSide.Right, false);
    }

    private static Point2D Ellipse(BodyEllipse from, BodyEllipse to, Point2D p)
    {
        var local = Rotate(new Point2D(p.X - from.Center.X, p.Y - from.Center.Y), -from.RotationDegrees);
        var (u, v) = (local.X / from.RadiusX, local.Y / from.RadiusY);
        var mapped = Rotate(new Point2D(u * to.RadiusX, v * to.RadiusY), to.RotationDegrees);
        return new Point2D(to.Center.X + mapped.X, to.Center.Y + mapped.Y);
    }

    private static (double, double) EllipseScale(BodyEllipse from, BodyEllipse to) =>
        (Math.Max(to.RadiusX, to.RadiusY) / Math.Max(from.RadiusX, from.RadiusY), to.RotationDegrees - from.RotationDegrees);

    private static Point2D Segment(BodyCapsule from, BodyCapsule to, Point2D p)
    {
        var (fx, fy, fLength) = Axis(from);
        var (tx, ty, tLength) = Axis(to);
        var (dx, dy) = (p.X - from.From.X, p.Y - from.From.Y);
        var along = (dx * fx + dy * fy) / fLength;
        var across = (-dx * fy + dy * fx);
        var fromRadius = from.FromRadius + (from.ToRadius - from.FromRadius) * Math.Clamp(along, 0, 1);
        var toRadius = to.FromRadius + (to.ToRadius - to.FromRadius) * Math.Clamp(along, 0, 1);
        var a = fromRadius > 1e-9 ? across / fromRadius * toRadius : across;
        return new Point2D(to.From.X + tx * along * tLength - ty * a, to.From.Y + ty * along * tLength + tx * a);
    }

    private static (double, double) SegmentScale(BodyCapsule from, BodyCapsule to)
    {
        var (_, _, fLength) = Axis(from);
        var (_, _, tLength) = Axis(to);
        return (tLength / Math.Max(fLength, 1e-9), AngleOf(to) - AngleOf(from));
    }

    private static Point2D Limb(LimbFrame from, LimbFrame to, Point2D p)
    {
        var upper = Distance(from.Upper, p) <= Distance(from.Lower, p);
        return upper ? Segment(from.Upper, to.Upper, p) : Segment(from.Lower, to.Lower, p);
    }

    private static (double, double) LimbScale(LimbFrame from, LimbFrame to, Point2D centre, bool mirror)
    {
        var t = new Point2D(centre.X / TemplateUnits * (mirror ? -1 : 1), centre.Y / TemplateUnits);
        return Distance(from.Upper, t) <= Distance(from.Lower, t) ? SegmentScale(from.Upper, to.Upper) : SegmentScale(from.Lower, to.Lower);
    }

    private static Point2D Torso(TorsoFrame from, TorsoFrame to, Point2D p, double push)
    {
        var (fTop, fBottom, tTop, tBottom) = (from.Top, from.Bottom, to.Top, to.Bottom);
        var v = (p.Y - fTop) / (fBottom - fTop);
        var (fl, fr) = from.RowAt(p.Y);
        var u = fr - fl > 1e-9 ? (p.X - fl) / (fr - fl) : 0.5;
        if (push != 0)
            u = (FigureTurn.Across(2 * u - 1, push) + 1) / 2;
        var y = tTop + v * (tBottom - tTop);
        var (tl, tr) = to.RowAt(y);
        return to.ToFigure(new Point2D(tl + u * (tr - tl), y));
    }

    private static (double, double) TorsoScale(TorsoFrame from, TorsoFrame to, Point2D centre)
    {
        var v = (centre.Y / TemplateUnits - from.Top) / (from.Bottom - from.Top);
        var y = to.Top + v * (to.Bottom - to.Top);
        return ((to.Bottom - to.Top) / (from.Bottom - from.Top), to.Bend.AngleAt(y));
    }

    /// <summary>The frame of the limb segment nearest <paramref name="p"/>, measured from the shoulder or hip as a cover's is, so a print on art lines up with a sleeve's.</summary>
    private static SKMatrix LimbFabricFrame(LimbFrame limb, Point2D p) =>
        Distance(limb.Upper, p) <= Distance(limb.Lower, p) ? StickerCovers.SegmentFrame(limb.Upper) : StickerCovers.SegmentFrame(limb.Lower, limb.UpperLength);

    private static (double X, double Y, double Length) Axis(BodyCapsule c)
    {
        var (dx, dy) = (c.To.X - c.From.X, c.To.Y - c.From.Y);
        var length = Math.Sqrt(dx * dx + dy * dy);
        return length < 1e-12 ? (0, 1, 1e-12) : (dx / length, dy / length, length);
    }

    private static double AngleOf(BodyCapsule c) => Math.Atan2(c.To.Y - c.From.Y, c.To.X - c.From.X) * 180 / Math.PI;

    private static double Distance(BodyCapsule c, Point2D p)
    {
        var (dx, dy) = (c.To.X - c.From.X, c.To.Y - c.From.Y);
        var t = Math.Clamp(((p.X - c.From.X) * dx + (p.Y - c.From.Y) * dy) / Math.Max(dx * dx + dy * dy, 1e-12), 0, 1);
        var (x, y) = (c.From.X + dx * t - p.X, c.From.Y + dy * t - p.Y);
        return Math.Sqrt(x * x + y * y);
    }

    private static Point2D Rotate(Point2D v, double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (cos, sin) = (Math.Cos(r), Math.Sin(r));
        return new Point2D(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}

/// <summary>
/// What a partly turned figure needs to know about art before it can wear it: the view it was
/// drawn for, and whether it hangs behind the body (<see cref="PartDepth.Back"/>), so moves the
/// other way as the figure turns. Front art - nearly all there is - is turned with the figure
/// (<see cref="FigureTurn"/>); art drawn for the turned view goes on as it's drawn, on that view's
/// template. The other views don't ask: they lay any art out on their own template.
/// </summary>
public readonly record struct ArtSource(ViewAngle View = ViewAngle.Front, bool Behind = false)
{
    /// <summary>Front art worn in this slot, for what the slot says about how it turns; null for none in particular.</summary>
    public string? Slot { get; init; }

    /// <summary>
    /// Whether it's the art of something growing at the back that front art draws out to one side
    /// so it shows at all: a tail, a ponytail. Turned, the side it shows on is the one the back is on.
    /// </summary>
    public bool FromBack { get; init; }

    /// <summary>Whether what hangs at the back goes on the other side than it's drawn on: behind a turned head or body - or behind the back of a body seen from there, when the head on it looks at the reader.</summary>
    internal bool Flips(BodyFigure figure, BodyRegion region) => FromBack
        && (Turns(figure, region) ? !figure.IsMirrored(region) : View == ViewAngle.Front && figure.AngleOf(region) == ViewAngle.Front && figure.Angle != ViewAngle.Front);

    /// <summary>Whether it has to be mirrored to face the way <paramref name="region"/> does: front art never has.</summary>
    internal bool Mirrors(BodyFigure figure, BodyRegion region) => figure.IsMirrored(region) && !Turns(figure, region);

    /// <summary>How wide it is on the turned head: hair, hats and glasses go right round it, so keep theirs.</summary>
    internal double FaceWidth => Slot is { } slot && StickerSlots.Get(slot).IsFace && slot is not StickerSlots.Glasses and not StickerSlots.FacialHair ? FigureTurn.FaceWidth : 1;

    /// <summary>How far the head's push moves front art <paramref name="v"/> of the way down the head.</summary>
    internal double FacePushAt(double v) => FigureTurn.FacePushAt(v) * (Slot is StickerSlots.Ears or StickerSlots.HairExtras ? 1 - FigureTurn.TopStill : 1);

    /// <summary>How far a hat moves as a whole there, for its brim: none of it at the crown.</summary>
    internal double HatPushAt(double v) => Slot == StickerSlots.Headwear ? FigureTurn.HatPush / FigureTurn.BehindHead * FigureTurn.BehindHeadAt(v) : 0;

    /// <summary>The view whose template the art is laid out on for <paramref name="region"/> of <paramref name="figure"/>, which may be a head seen from another side than the body.</summary>
    internal ViewAngle DrawnFor(BodyFigure figure, BodyRegion region) => figure.AngleOf(region) is var angle && angle == ViewAngle.ThreeQuarter && View != ViewAngle.ThreeQuarter ? ViewAngle.Front : angle;

    internal bool Turns(BodyFigure figure, BodyRegion region) => figure.AngleOf(region) == ViewAngle.ThreeQuarter && View == ViewAngle.Front;
}

/// <summary>One element of drawn art, in figure space, ready to paint.</summary>
/// <remarks>An image element (PNG art) is <see cref="Image"/> drawn through <see cref="ImageMatrix"/> (art units to figure space); its <see cref="Path"/> is its outline.</remarks>
internal sealed record ArtStroke(SKPath Path, SKPath? Clip, SKColor? Fill, SKShader? FillShader, SKColor? Stroke, SKShader? StrokeShader,
    float StrokeInk, SKStrokeCap Cap, SKStrokeJoin Join, float[]? Dash, FabricFill? Fabric, bool EvenOdd, SKImage? Image = null, SKMatrix ImageMatrix = default);

/// <summary>
/// A drawn part on the figure: its elements in paint order, each with its own fill and
/// stroke, inside <paramref name="keep"/> (a clip to the body or the sticker) and outside
/// <paramref name="cut"/> (the sticker's cut parts). Line widths are relative to the
/// body's ink (the template's outline is 3 units wide), so they match the body at any
/// size on the page. A readable part (a logo) flips back about its own centre when the
/// placement is mirrored.
/// </summary>
internal sealed class ArtItem(IReadOnlyList<ArtStroke> elements, SKPath area, StickerId owner, SKPoint? readableAnchor, SKPath? keep, SKPath? cut, bool lining = false) : FigureItem
{
    public override bool IsLining => lining;

    /// <summary>The template's own ink width, in template units: a stroke this wide is drawn at the body's ink width.</summary>
    public const float TemplateInk = 3;

    public override SKPath Area { get; } = area;

    public override StickerId? Owner { get; } = owner;

    public override void Draw(SKCanvas canvas, SKPaint ink, Action<SKCanvas>? between)
    {
        canvas.Save();
        if (keep != null)
            canvas.ClipPath(keep, antialias: true);
        if (cut is { IsEmpty: false })
            canvas.ClipPath(cut, SKClipOperation.Difference, antialias: true);
        if (readableAnchor is { } anchor && Mirrored(canvas.TotalMatrix))
        {
            canvas.Translate(anchor.X, anchor.Y);
            canvas.Scale(-1, 1);
            canvas.Translate(-anchor.X, -anchor.Y);
        }
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var e in elements)
        {
            canvas.Save();
            if (e.Clip is { } clip)
                canvas.ClipPath(clip, antialias: true);
            if (e.Image is { } image)
            {
                var matrix = e.ImageMatrix;
                canvas.Concat(in matrix);
                canvas.DrawImage(image, SKRect.Create(0, 0, image.Width, image.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
            }
            if (e.Fill is { } fill)
            {
                if (e.Fabric is { } fabric)
                {
                    canvas.Save();
                    canvas.ClipPath(e.Path, antialias: true);
                    fabric.Draw(canvas, fill);
                    canvas.Restore();
                }
                else
                {
                    paint.Reset();
                    paint.IsAntialias = true;
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = fill;
                    paint.Shader = e.FillShader;
                    canvas.DrawPath(e.Path, paint);
                }
            }
            if (e.Stroke is { } stroke)
            {
                paint.Reset();
                paint.IsAntialias = true;
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = stroke;
                paint.Shader = e.StrokeShader;
                paint.StrokeWidth = ink.StrokeWidth * e.StrokeInk;
                paint.StrokeCap = e.Cap;
                paint.StrokeJoin = e.Join;
                if (e.Dash is { } dash)
                    paint.PathEffect = SKPathEffect.CreateDash(dash.Select(d => d * ink.StrokeWidth / TemplateInk).ToArray(), 0);
                canvas.DrawPath(e.Path, paint);
            }
            canvas.Restore();
        }
        canvas.Restore();
    }

    internal static bool Mirrored(SKMatrix m) => m.ScaleX * m.ScaleY - m.SkewX * m.SkewY < 0;
}

/// <summary>
/// A typed text part on the figure (docs/sticker-system.md, prints): drawn with per-character
/// font fallback (<see cref="Lettering.DrawFallback"/>) so emoji and symbols the chosen font
/// lacks still show, in colour where the system has a colour emoji font. Vector text
/// throughout, so PDF export stays vector wherever the font itself is one. Its area, for
/// hit-testing and the selection outline, is its bounds rectangle mapped through its
/// placement rather than its glyphs' own shape - cheaper, and close enough to click and
/// highlight (docs/sticker-system.md).
/// </summary>
internal sealed class TextItem(IReadOnlyList<Lettering.TextRun> runs, SKColor color, SKMatrix matrix, SKPath area, StickerId owner, SKPoint? readableAnchor, SKPath? keep, SKPath? cut) : FigureItem
{
    public override SKPath Area { get; } = area;

    public override StickerId? Owner { get; } = owner;

    public override void Draw(SKCanvas canvas, SKPaint ink, Action<SKCanvas>? between)
    {
        canvas.Save();
        if (keep != null)
            canvas.ClipPath(keep, antialias: true);
        if (cut is { IsEmpty: false })
            canvas.ClipPath(cut, SKClipOperation.Difference, antialias: true);
        if (readableAnchor is { } anchor && ArtItem.Mirrored(canvas.TotalMatrix))
        {
            canvas.Translate(anchor.X, anchor.Y);
            canvas.Scale(-1, 1);
            canvas.Translate(-anchor.X, -anchor.Y);
        }
        canvas.Concat(in matrix);
        using var paint = new SKPaint { IsAntialias = true, Color = color };
        Lettering.DrawFallback(canvas, runs, 0, 0, paint);
        canvas.Restore();
    }
}

/// <summary>Turns a worn sticker's drawn parts into figure-space art (docs/sticker-system.md §6).</summary>
internal static class StickerArtPieces
{
    /// <summary>
    /// The variant a sticker shows: the pose's expression for its slot if it has that one,
    /// else the style it's worn in (<paramref name="chosen"/>) if it has that one, else
    /// "neutral" if it has one, else its first.
    /// </summary>
    public static string VariantFor(Sticker sticker, string slot, IReadOnlyDictionary<string, string>? expression, string? chosen = null) =>
        sticker.VariantFor(slot, expression, chosen);

    /// <summary>
    /// The sides a part is drawn on: both limbs (or the one it's restricted to) for a part
    /// on an arm, hand, leg or foot, once otherwise - minus any the figure leaves out
    /// (<see cref="BodyFigure.Absent"/>, docs/shape-characters.md §6), so a part on a region a
    /// body built from shapes doesn't have isn't drawn at all. A skirt hangs from the legs,
    /// so it goes too when both are left out.
    /// </summary>
    public static IReadOnlyList<LimbSide> Sides(BodyFigure figure, StickerPart part)
    {
        if (part.Region is not (BodyRegion.Arm or BodyRegion.Leg or BodyRegion.Hand or BodyRegion.Foot))
        {
            var present = figure.Has(part.Region)
                && (part.Region != BodyRegion.Skirt || figure.Has(BodyRegion.Leg, LimbSide.Left) || figure.Has(BodyRegion.Leg, LimbSide.Right));
            return present ? [LimbSide.Left] : [];
        }
        IReadOnlyList<LimbSide> sides = part.Side is { } only ? [only] : [LimbSide.Left, LimbSide.Right];
        return figure.Absent is null ? sides : sides.Where(side => figure.Has(part.Region, side)).ToList();
    }

    /// <summary>The views to try, nearest first (§6.3): a missing view falls back to the nearest drawn one.</summary>
    public static IEnumerable<ViewAngle> ViewFallback(ViewAngle view) => view switch
    {
        ViewAngle.ThreeQuarter => [ViewAngle.ThreeQuarter, ViewAngle.Front, ViewAngle.Profile],
        ViewAngle.Profile => [ViewAngle.Profile, ViewAngle.ThreeQuarter, ViewAngle.Front],
        _ => [ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile],
    };

    /// <summary>The parsed art a sticker shows for <paramref name="variant"/> and <paramref name="view"/> (falling back as §6.3 says, then to the default variant), and the view it was drawn for; or null.</summary>
    public static (ParsedArt Art, ViewAngle View)? ArtFor(StickerAsset asset, string variant, ViewAngle view)
    {
        foreach (var v in new[] { variant }.Concat(asset.Sticker.Variants).Distinct())
        {
            foreach (var angle in ViewFallback(view))
            {
                if ((asset.ArtFor(v, angle) ?? ShippedSince(asset, v, angle)) is { } file && StickerSvg.ParseAny(file) is { IsWearable: true } parsed)
                    return (parsed, angle);
            }
        }
        return null;
    }

    /// <summary>
    /// A view the library's own copy of this sticker has been given since the character put it on
    /// (a cap's brim, partly turned): a comic keeps the files it was made with, and shouldn't have to
    /// put the same cap on again. Only for an unmodified copy whose front is still the library's.
    /// </summary>
    private static ArtFile? ShippedSince(StickerAsset asset, string variant, ViewAngle view) =>
        Stanley.StickerLibrary.StickerLibrary.SourceOf(asset.Sticker)?.Asset is { } shipped && shipped.ArtFor(variant, view) is { } art
        && asset.ArtFor(variant, ViewAngle.Front)?.Text is { } mine && shipped.ArtFor(variant, ViewAngle.Front)?.Text is { } its
        && mine.ReplaceLineEndings("\n") == its.ReplaceLineEndings("\n") ? art : null;

    /// <summary>
    /// The variant to draw on a head looking back (<see cref="BodyFigure.IsMirrored"/>). Art drawn from
    /// the side or partly turned shows the character's right as the near side and is mirrored there,
    /// where the near side is the left one - so a cap with its brim to the right wears its "left" art.
    /// The variant itself for one without a side, or whose front art stands in (it isn't mirrored).
    /// </summary>
    public static string LookingBack(StickerAsset asset, string variant, ViewAngle view)
    {
        const string left = "left", right = "right";
        var other = variant.EndsWith(left, StringComparison.Ordinal) ? variant[..^left.Length] + right
            : variant.EndsWith(right, StringComparison.Ordinal) ? variant[..^right.Length] + left : null;
        return other is not null && asset.Sticker.Variants.Contains(other) && ArtFor(asset, other, view) is { View: not ViewAngle.Front } ? other : variant;
    }

    /// <summary>
    /// How far each side of a pair (<see cref="ArtElement.Side"/>) moves sideways, in template
    /// units, to stand <paramref name="spacing"/> times as far apart as drawn, about the middle
    /// between them. Null when there's nothing to move: drawn spacing, or art without both
    /// sides (a profile shows one eye). Measured before a split eye drops the other side's
    /// elements, so the one that's left still knows where the middle is.
    /// </summary>
    private static Func<LimbSide, float>? SideShift(ParsedArt parsed, IReadOnlyList<ArtElement> elements, double? spacing)
    {
        if (spacing is not { } times || times == 1)
            return null;
        var left = elements.Where(e => e.Side == LimbSide.Left).ToList();
        var right = elements.Where(e => e.Side == LimbSide.Right).ToList();
        if (left.Count == 0 || right.Count == 0)
            return null;
        var half = (parsed.Bounds(left).MidX - parsed.Bounds(right).MidX) / 2 * (float)(times - 1);
        return side => side == LimbSide.Left ? half : -half;
    }

    /// <summary>Whether a hair piece hangs behind the head and out to one side of it (a ponytail, a braid; not a bun or a pair of pigtails).</summary>
    private static bool HangsToOneSide(Sticker sticker, ParsedArt parsed)
    {
        var behind = sticker.Parts.Where(p => p.Depth == PartDepth.Back).SelectMany(p => parsed.Part(p.Name)).ToList();
        return behind.Count > 0 && Math.Abs(parsed.Bounds(behind).MidX) > RegionMapping.Template(ViewAngle.Front).Regions.Head.RadiusX * RegionMapping.TemplateUnits / 2;
    }

    /// <summary>Turns a readable drawing or text on a head looking back round about its own middle first, so the mirrored head doesn't show it backwards; the identity for everything else.</summary>
    private static SKMatrix Readable(BodyFigure figure, StickerPart part, PartArt art, ArtSource source, SKPoint centre) =>
        art.KeepReadable == true && source.Mirrors(figure, part.Region) ? SKMatrix.CreateScale(-1, 1, centre.X, centre.Y) : SKMatrix.Identity;

    /// <summary>The art elements for one drawn part, mapped onto <paramref name="figure"/> and recoloured by <paramref name="look"/>.</summary>
    public static IEnumerable<(LimbSide Side, IReadOnlyList<ArtStroke> Elements, SKPoint? Anchor)> Map(BodyFigure figure, WornSticker worn, StickerPart part, PartArt art,
        ParsedArt parsed, ViewAngle drawnFor, CharacterLook look, double height, Func<string, ArtFile?> tiles)
    {
        var source = new ArtSource(drawnFor, part.Depth == PartDepth.Back)
        {
            Slot = worn.Slot,
            // An old hairstyle in one piece (docs/sticker-system.md §22) keeps its front, parting and all, and only what hangs behind trails.
            FromBack = worn.Slot == StickerSlots.Tail
                || ((worn.Slot == StickerSlots.HairExtras || (worn.Slot == StickerSlots.Hair && part.Depth == PartDepth.Back)) && HangsToOneSide(worn.Asset.Sticker, parsed)),
        };
        var elements = parsed.Part(part.Name);
        var apart = SideShift(parsed, elements, art.Spacing);
        // Split eyes (docs/sticker-system.md §21): worn restricted to one side, an element
        // tagged for the other side (class="side-left"/"side-right") doesn't draw at all -
        // worn unrestricted, every element draws regardless of its own side tag, as before.
        if (worn.Side is { } wornSide)
            elements = elements.Where(e => e.Side is null || e.Side == wornSide).ToList();
        if (elements.Count == 0)
            yield break;
        if (worn.Slot == StickerSlots.Tail && part.Region == BodyRegion.Torso)
            figure = RegionMapping.HeadAsTorso(figure);
        var bounds = parsed.Bounds(elements);
        // Placed, resized and turned about its middle, or the point it says it's attached by.
        var centre = parsed.Pivot(part.Name) ?? new SKPoint(bounds.MidX, bounds.MidY);
        var adjust = Readable(figure, part, art, source, centre).PostConcat(SKMatrix.CreateTranslation(-centre.X, -centre.Y)
            .PostConcat(SKMatrix.CreateScale((float)(art.Scale ?? 1), (float)(art.Scale ?? 1)))
            .PostConcat(SKMatrix.CreateRotationDegrees((float)(art.Rotation ?? 0)))
            .PostConcat(SKMatrix.CreateTranslation(centre.X + (float)(art.Offset?.X ?? 0), centre.Y + (float)(art.Offset?.Y ?? 0))));
        var pinned = new Point2D(centre.X + (art.Offset?.X ?? 0), centre.Y + (art.Offset?.Y ?? 0));

        var sides = Sides(figure, part);
        // Raster art can't bend: it's always pinned.
        var pictures = elements.Any(e => e.Image is not null);
        var pin = art.Mapping == ArtMapping.Pin || pictures;
        foreach (var side in sides)
        {
            Func<SKPath, SKPath> place;
            SKPoint? anchor = null;
            // On a face partly turned, each drawn eye goes its own way round; a picture can only be squeezed.
            var turn = pin && !pictures ? RegionMapping.Turn(figure, part.Region, source) : null;
            var matrix = adjust.PostConcat(RegionMapping.Pin(figure, part.Region, side, part.Side, pinned, source, turn: turn is null));
            if (pin)
            {
                place = turn is null ? p => FigureGeometry.Transformed(p, matrix) : p =>
                {
                    using var flat = FigureGeometry.Transformed(p, matrix);
                    return PathMapping.Map(flat, turn, pieces: 4);
                };
                if (art.KeepReadable == true)
                    anchor = matrix.MapPoint(centre.X + (float)(art.Offset?.X ?? 0), centre.Y + (float)(art.Offset?.Y ?? 0));
            }
            else
            {
                var warp = RegionMapping.Warp(figure, part.Region, side, part.Side, source);
                place = p =>
                {
                    using var adjusted = FigureGeometry.Transformed(p, adjust);
                    return PathMapping.Map(adjusted, warp, pieces: 4);
                };
            }

            var mapped = new List<ArtStroke>();
            // A split eye's own elements still say "slot-eyes" (§21) - drawn from the
            // shared "eyes" colour slot, split into "eyesLeft"/"eyesRight" only once a
            // side is chosen for this worn copy, so splitting never repaints on its own.
            // A hair piece's "slot-hair" is drawn from the piece's own key ("hairFringe",
            // which follows "hair" until it's given its own), a streak's from its own.
            var keys = elements.Select(e => e.Slot == StickerSlots.Eyes && worn.Side is { } eyeSide
                ? StickerSlots.SidedSlot(e.Slot, eyeSide)
                : StickerSlots.ColorKey(worn.Slot, worn.Asset.Id, e.Slot)).ToList();
            SKPath PlaceFrom(ArtElement e, SKPath path)
            {
                if (apart is null || e.Side is not { } drawnOn)
                    return place(path);
                using var moved = FigureGeometry.Transformed(path, SKMatrix.CreateTranslation(apart(drawnOn), 0));
                return place(moved);
            }
            var placed = elements.Select(e => PlaceFrom(e, e.Path)).ToList();
            // A dye is fitted once across the elements of this part that share its colour key.
            var dyes = new Dictionary<string, (DyeLayout? Layout, SKMatrix Frame)>(StringComparer.Ordinal);
            for (var i = 0; i < elements.Count; i++)
            {
                var e = elements[i];
                var colorSlot = keys[i];
                var path = placed[i];
                var clip = e.Clip is { } c ? PlaceFrom(e, c) : null;
                var fill = e.Fill is { } f ? Recolor(f.Color, e.Slot, colorSlot, worn, look) : (SKColor?)null;
                var stroke = e.Stroke is { } s ? Recolor(s.Color, e.Slot, colorSlot, worn, look) : (SKColor?)null;
                var fillShader = e.Fill?.Gradient is { } fg ? Gradient(fg, e.Slot, colorSlot, worn, look, p => PlaceFrom(e, p)) : null;
                var strokeShader = e.Stroke?.Gradient is { } sg ? Gradient(sg, e.Slot, colorSlot, worn, look, p => PlaceFrom(e, p)) : null;
                FabricFill? fabric = null;
                if (fill is { } ground && colorSlot is { } slot && !e.Solid && look.FabricOf(slot) is { } f2)
                {
                    if (f2.Pattern is { IsDye: true } dye)
                    {
                        if (!dyes.TryGetValue(slot, out var fitted))
                        {
                            var sharing = Enumerable.Range(0, elements.Count)
                                .Where(j => keys[j] == slot && elements[j].Fill is not null && !elements[j].Solid).Select(j => placed[j]).ToList();
                            var at = DyeLayout.Bounds(sharing);
                            var dyeFrame = RegionMapping.FabricFrame(figure, part.Region, side, new Point2D(at.MidX, at.MidY));
                            dyes[slot] = fitted = (DyeLayout.Fit(dye, sharing, dyeFrame, ground, DyeLayout.Seed(worn.Asset.Id.Value, part.Name, side.ToString(), slot)), dyeFrame);
                        }
                        fabric = new FabricFill([new PartPiece(path, FigureLayerKind.Front, fitted.Frame)], ground, f2, height, tiles, fitted.Layout);
                    }
                    else
                    {
                        var b = path.TightBounds;
                        var frame = RegionMapping.FabricFrame(figure, part.Region, side, new Point2D(b.MidX, b.MidY));
                        fabric = new FabricFill([new PartPiece(path, FigureLayerKind.Front, frame)], ground, f2, height, tiles);
                    }
                }
                mapped.Add(new ArtStroke(path, clip, fill, fillShader, stroke, strokeShader, e.StrokeWidth / ArtItem.TemplateInk,
                    e.Cap, e.Join, e.Dash, fabric, e.EvenOdd, e.Image, matrix));
            }
            yield return (side, mapped, anchor);
        }
    }

    // How much darker than the cloth its inside is.
    private static readonly SKColor Shade = new(0, 0, 0, 0x40);

    /// <summary>
    /// The inside of a hood: for each filled element with a hole that <paramref name="head"/>'s middle
    /// shows through, that hole filled with the same cloth, in shadow. It goes behind the figure, so
    /// whatever the face, hair and neck leave of the opening shows the hood and not what's behind the
    /// character. Worked out from the art, so any hood has one and it follows its colour and fabric.
    /// </summary>
    public static IEnumerable<ArtStroke> Lining(IReadOnlyList<ArtStroke> elements, BodyEllipse head)
    {
        var (x, y) = ((float)head.Center.X, (float)head.Center.Y);
        foreach (var e in elements)
        {
            if (e.Fill is null || e.Path.Contains(x, y) || Hole(e.Path, x, y) is not { } hole)
                continue;
            yield return e with { Path = hole, Fabric = e.Fabric?.Over(hole), Stroke = null, StrokeShader = null, StrokeInk = 0 };
            yield return new ArtStroke(hole, e.Clip, Shade, null, null, null, 0, e.Cap, e.Join, null, null, false);
        }
    }

    /// <summary>The smallest closed contour of <paramref name="path"/> round a point; null if there's none.</summary>
    private static SKPath? Hole(SKPath path, float x, float y)
    {
        SKPath? hole = null;
        SKPathBuilder? contour = null;
        void Finish()
        {
            if (contour is null)
                return;
            contour.Close();
            var closed = contour.Detach();
            contour.Dispose();
            contour = null;
            if (closed.Contains(x, y) && (hole is null || Size(closed) < Size(hole)))
                hole = closed;
        }
        static float Size(SKPath p) => p.TightBounds.Width * p.TightBounds.Height;

        using var iterator = path.CreateRawIterator();
        var ends = new SKPoint[4];
        SKPathVerb verb;
        while ((verb = iterator.Next(ends)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Finish();
                    contour = new SKPathBuilder();
                    contour.MoveTo(ends[0]);
                    break;
                case SKPathVerb.Line:
                    contour?.LineTo(ends[1]);
                    break;
                case SKPathVerb.Quad:
                    contour?.QuadTo(ends[1], ends[2]);
                    break;
                case SKPathVerb.Conic:
                    contour?.ConicTo(ends[1], ends[2], iterator.ConicWeight());
                    break;
                case SKPathVerb.Cubic:
                    contour?.CubicTo(ends[1], ends[2], ends[3]);
                    break;
            }
        }
        Finish();
        return hole;
    }

    /// <summary>Template units a print's text sizes at by default - the size slider scales it from there.</summary>
    private const float PrintFontSize = 70;

    /// <summary>How wide a print's text may be before it shrinks, in <see cref="StickerImport.RegionBox"/> sizes (on the torso that box is 45% of the chest, so about 70% of it).</summary>
    private const double PrintFitWidth = 1.55;

    /// <summary>
    /// The text piece(s) a text part paints (docs/sticker-system.md, prints) - one per side
    /// for a part on a limb, like <see cref="Map"/>, but laid out from <paramref name="text"/>
    /// instead of an SVG layer, so a text print needs no art files. Measured once, with
    /// <see cref="Lettering.FallbackRuns"/> (so emoji and symbols the chosen font lacks still
    /// draw), then pinned to the region the same way drawn art is - <paramref name="art"/>'s
    /// offset, scale and rotation apply the same way too.
    /// </summary>
    public static IEnumerable<(LimbSide Side, SKMatrix Matrix, IReadOnlyList<Lettering.TextRun> Runs, SKColor Color, SKRect Bounds, SKPoint? Anchor)> MapText(
        BodyFigure figure, StickerPart part, PartArt art, PartText text, CharacterLook look)
    {
        var font = Lettering.Font(PrintFontSize, text.Bold, false, text.FontFamily);
        using var paint = new SKPaint();
        var runs = Lettering.FallbackRuns(text.Text, font);
        var bounds = Lettering.MeasureFallback(runs, paint);
        var color = FigureGeometry.ToSk(look.Color(text.Color, ColorValue.FromHex("#1a1a1a")));
        var (centreP, size) = StickerImport.RegionBox(default(ArtSource).DrawnFor(figure, part.Region), part.Region);
        var centre = new SKPoint((float)centreP.X, (float)centreP.Y);
        // Longer text shrinks to fit across the chest (about 70% of it) before Size scales it.
        var fit = bounds.Width > 0 ? (float)Math.Min(1, size * PrintFitWidth / bounds.Width) : 1f;
        var adjust = Readable(figure, part, art, default, centre).PostConcat(SKMatrix.CreateTranslation(-centre.X, -centre.Y)
            .PostConcat(SKMatrix.CreateScale((float)(art.Scale ?? 1), (float)(art.Scale ?? 1)))
            .PostConcat(SKMatrix.CreateRotationDegrees((float)(art.Rotation ?? 0)))
            .PostConcat(SKMatrix.CreateTranslation(centre.X + (float)(art.Offset?.X ?? 0), centre.Y + (float)(art.Offset?.Y ?? 0))));
        var pinned = new Point2D(centre.X + (art.Offset?.X ?? 0), centre.Y + (art.Offset?.Y ?? 0));

        var sides = Sides(figure, part);
        foreach (var side in sides)
        {
            var pinMatrix = adjust.PostConcat(RegionMapping.Pin(figure, part.Region, side, part.Side, pinned));
            var matrix = SKMatrix.CreateTranslation(-bounds.MidX, -bounds.MidY)
                .PostConcat(SKMatrix.CreateScale(fit, fit))
                .PostConcat(SKMatrix.CreateTranslation(centre.X, centre.Y))
                .PostConcat(pinMatrix);
            var anchor = art.KeepReadable == true ? pinMatrix.MapPoint((float)pinned.X, (float)pinned.Y) : (SKPoint?)null;
            yield return (side, matrix, runs, color, bounds, anchor);
        }
    }

    /// <summary>
    /// What the elements cover, in figure space: their fills and - at about the body's ink
    /// width for a character <paramref name="height"/> tall - their strokes. For
    /// hit-testing, highlighting and the figure's extent. The caller disposes it.
    /// </summary>
    public static SKPath Area(IReadOnlyList<ArtStroke> elements, double height)
    {
        var area = FigureGeometry.Empty();
        var effort = new FigureGeometry.Effort();
        List<SKPath>? rest = null; // what's left once there's too much to union exactly
        foreach (var e in elements)
        {
            SKPath? shape = null;
            if (e.Fill is not null || e.Image is not null)
                shape = FigureGeometry.Copy(e.Path);
            if (e.Stroke is not null && e.StrokeInk > 0)
            {
                using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (float)(NominalInk * height * e.StrokeInk), StrokeCap = e.Cap, StrokeJoin = e.Join };
                using var builder = new SKPathBuilder();
                paint.GetFillPath(e.Path, builder);
                var stroked = builder.Detach();
                shape = shape is null ? stroked : FigureGeometry.Union(shape, stroked);
            }
            if (shape is null)
                continue;
            if (e.Clip is { } clip)
            {
                var clipped = FigureGeometry.Combine(shape, clip, SKPathOp.Intersect, effort);
                shape.Dispose();
                shape = clipped;
            }
            if (rest is null && effort.Spent(area, shape))
                rest = [area];
            if (rest is null)
                area = FigureGeometry.Union(area, shape);
            else
                rest.Add(shape);
        }
        if (rest is null)
            return area;
        var all = FigureGeometry.RegionUnion(rest);
        rest.ForEach(p => p.Dispose());
        return all;
    }

    /// <summary>About the body's ink width in figure units for a character one unit tall - the template's 3 units in 1000.</summary>
    private const double NominalInk = ArtItem.TemplateInk / RegionMapping.TemplateUnits;

    /// <summary>
    /// <paramref name="color"/>, drawn tagged <paramref name="tagged"/> (its <c>slot-*</c> class),
    /// in the colour the look gives <paramref name="key"/> - the tag itself, or the key it's
    /// coloured under (a split eye's side, a hair piece's own). The artist's shading is kept:
    /// each shade moves by its offset from the sticker's default for the tag.
    /// </summary>
    private static SKColor Recolor(SKColor color, string? tagged, string? key, WornSticker worn, CharacterLook look)
    {
        if (key is null)
            return color;
        if (tagged is null || !worn.Asset.Sticker.Colors.TryGetValue(tagged, out var original))
            return look.Colors.TryGetValue(key, out var only) ? FigureGeometry.ToSk(only).WithAlpha(color.Alpha) : color;
        var now = look.Color(key, original);
        return now == original ? color : ColorMath.Recolor(color, FigureGeometry.ToSk(original), FigureGeometry.ToSk(now));
    }

    private static SKShader Gradient(ArtGradient gradient, string? tagged, string? slot, WornSticker worn, CharacterLook look, Func<SKPath, SKPath> place)
    {
        // Map the gradient's defining points by mapping a tiny path through them.
        using var builder = new SKPathBuilder();
        builder.MoveTo(gradient.Start);
        builder.LineTo(gradient.End);
        if (gradient.Radius is { } r)
            builder.LineTo(gradient.Start.X + r, gradient.Start.Y);
        using var raw = builder.Detach();
        using var mapped = place(raw);
        var points = mapped.Points;
        var colors = gradient.Stops.Select(s => Recolor(s.Color, tagged, slot, worn, look)).ToArray();
        var offsets = gradient.Stops.Select(s => s.Offset).ToArray();
        if (gradient.Radius is not null && points.Length >= 3)
            return SKShader.CreateRadialGradient(points[0], SKPoint.Distance(points[0], points[^1]), colors, offsets, SKShaderTileMode.Clamp);
        return SKShader.CreateLinearGradient(points[0], points.Length > 1 ? points[^1] : points[0], colors, offsets, SKShaderTileMode.Clamp);
    }
}

/// <summary>What the editor asks about a sticker's art without drawing it.</summary>
public static class StickerPairs
{
    /// <summary>Whether <paramref name="asset"/> draws a pair whose two sides can be moved apart (<see cref="PartArt.Spacing"/>): both sides tagged, in its front art.</summary>
    public static bool HasBothSides(StickerAsset asset) =>
        asset.HasArt && asset.Sticker.Variants.Any(variant =>
            asset.ArtFor(variant, ViewAngle.Front) is { } file && StickerSvg.ParseAny(file) is { } art
            && art.Layers.Values.Any(layer => layer.Any(e => e.Side == LimbSide.Left) && layer.Any(e => e.Side == LimbSide.Right)));
}

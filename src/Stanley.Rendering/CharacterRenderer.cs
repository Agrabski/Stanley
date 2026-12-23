using System.Runtime.CompilerServices;
using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.Rendering;

/// <summary>
/// Draws a character on the page. Behind an interface so the V1 flat mannequin can later
/// be joined or replaced by a sticker (cutout) renderer or a 3D backend without touching
/// the pose/document model or any caller.
/// </summary>
public interface ICharacterRenderer
{
    /// <summary>The character's whole outline in page millimetres, seen from <paramref name="angle"/>, stickers included - what a click hit-tests against. The caller disposes it.</summary>
    /// <param name="overrides">One panel's changes to what's worn (and its colours and fabrics).</param>
    /// <param name="revision">The named look to draw (from <see cref="CharacterDefinition.Revisions"/>); null = the character's default look.</param>
    /// <param name="piece">Only that piece of a character with limbs lifted out of it; null for all of it.</param>
    SKPath BuildSilhouette(CharacterDefinition character, CharacterPlacement placement, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, FigurePiece? piece = null);

    /// <param name="piece">Only that piece of a character with limbs lifted out of it; null for all of it.</param>
    /// <param name="between">Draws, in page millimetres, whatever lies between <paramref name="piece"/> and the pieces behind it - so the piece keeps its outline over that, even where it would leave it out to join on to them.</param>
    void Draw(SKCanvas canvas, CharacterDefinition character, CharacterPlacement placement, float strokeMm, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, FigurePiece? piece = null, Action<SKCanvas>? between = null);

    /// <summary>
    /// Which limb of the character is on top at <paramref name="pagePoint"/>, of those it has that
    /// can be lifted out (<see cref="FigureParts.Available"/>); null for the rest of the body, or
    /// off the character. <paramref name="division"/> is how it's split up already.
    /// </summary>
    BodyPart? PartAt(CharacterDefinition character, CharacterPlacement placement, Point2D pagePoint, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, IReadOnlyList<BodyPart?>? division = null);

    /// <summary>The character's bounding box in figure space, stickers included (a flared skirt, hair) - the body's own extent when nothing sticks out.</summary>
    Rect2D Extent(CharacterDefinition character, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null);

    /// <summary>The worn sticker drawn topmost at <paramref name="pagePoint"/>, or null (bare skin, or off the character).</summary>
    StickerId? StickerAt(CharacterDefinition character, CharacterPlacement placement, Point2D pagePoint, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null);

    /// <summary>Everything <paramref name="sticker"/> draws, as one outline in page millimetres (empty if it draws nothing). The caller disposes it.</summary>
    SKPath BuildStickerOutline(CharacterDefinition character, CharacterPlacement placement, StickerId sticker, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null);
}

/// <summary>
/// One piece of a character whose limbs are layers of their own (docs/limb-layers.md).
/// </summary>
/// <param name="Division">How the character is split up, back to front, null standing for the rest of the body (<see cref="PanelStack.Division"/>).</param>
/// <param name="Part">Which piece: a limb, or null for the rest of the body.</param>
public sealed record FigurePiece(IReadOnlyList<BodyPart?> Division, BodyPart? Part);

public static class CharacterRenderers
{
    public static ICharacterRenderer Default { get; } = new FigureRenderer();

    /// <summary>Draws one instance, or - when its character is missing from <paramref name="characters"/> (a hand-edited or half-copied project) - a dashed placeholder the size of a default body, instead of failing the whole page.</summary>
    /// <param name="issueLooks">The issue's look per character, for an instance without a look of its own.</param>
    /// <param name="piece">Only this piece of it (<see cref="ICharacterRenderer.Draw"/>); the placeholder counts as the body.</param>
    public static void DrawInstance(SKCanvas canvas, CharacterInstance instance, IReadOnlyDictionary<CharacterId, CharacterDefinition>? characters, float strokeMm,
        IReadOnlyDictionary<CharacterId, CharacterRevisionId>? issueLooks = null, FigurePiece? piece = null, Action<SKCanvas>? between = null)
    {
        if (characters != null && characters.TryGetValue(instance.CharacterId, out var character))
        {
            Default.Draw(canvas, character, instance.Placement, strokeMm, instance.Pose.ViewAngle, instance.Pose, instance.Overrides, CharacterLooks.LookOf(instance, issueLooks),
                piece, between);
            return;
        }
        if (piece?.Part is not null)
            return;

        var box = instance.Placement.ToPage(BodyRig.Extent(BodyShape.Default, instance.Pose.ViewAngle));
        using var dashed = new SKPaint
        {
            Color = new SKColor(0x80, 0x80, 0x80),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeMm,
            IsAntialias = true,
            PathEffect = SKPathEffect.CreateDash([2f, 1.5f], 0)
        };
        canvas.DrawRect(new SKRect((float)box.Left, (float)box.Top, (float)box.Right, (float)box.Bottom), dashed);
    }
}

/// <summary>
/// A figure ready to paint, in figure space (see <see cref="BodyFigure"/>): its items back
/// to front, and <see cref="Outline"/>, the union of everything, for hit-testing. Built
/// once per character, view and pose (cached by <see cref="FigureRenderer"/>) and never
/// changed afterwards, so it can be drawn from any thread.
/// </summary>
public sealed class FigureDrawing
{
    // Which limb each item is part of (null: the rest of the body), for a figure taken apart; null for one in one piece.
    private readonly IReadOnlyList<BodyPart?>? _parts;

    internal FigureDrawing(IReadOnlyList<FigureItem> items, SKPath outline, IReadOnlyList<BodyPart?>? parts = null)
    {
        Items = items;
        Outline = outline;
        _parts = parts;
    }

    internal IReadOnlyList<FigureItem> Items { get; }

    /// <summary>The whole figure's outline in figure space.</summary>
    public SKPath Outline { get; }

    /// <summary>Whether any sticker paints anything.</summary>
    public bool HasStickers => Items.Any(i => i.Owner is not null);

    /// <summary>The worn sticker painted topmost at <paramref name="figurePoint"/> (figure space), or null for bare skin or nothing.</summary>
    public StickerId? StickerAt(Point2D figurePoint)
    {
        for (var i = Items.Count - 1; i >= 0; i--)
        {
            // The built-in blush and tongue aren't worn: a click on one is a click on the face under it.
            if (Items[i].Owner != Blush.Id && Items[i].Owner != Tongue.Id && Items[i].Area.Contains((float)figurePoint.X, (float)figurePoint.Y))
                return Items[i].Owner;
        }
        return null;
    }

    /// <summary>Everything <paramref name="sticker"/> paints, as one figure-space outline (empty if it paints nothing) - for highlighting it. The caller disposes it.</summary>
    public SKPath OutlineOf(StickerId sticker)
    {
        var all = FigureGeometry.Empty();
        foreach (var item in Items.Where(i => i.Owner == sticker && !i.IsLining))
            all = FigureGeometry.Union(all, FigureGeometry.Copy(item.Area));
        return all;
    }

    /// <summary>The items of one piece of a figure taken apart (<see cref="BodyFigure.Divided"/>): a limb, or null for the rest. One in one piece is all "the rest".</summary>
    private IEnumerable<FigureItem> ItemsOf(BodyPart? part) =>
        _parts is null ? part is null ? Items : [] : Items.Where((_, i) => _parts[i] == part);

    /// <summary>The outline of one piece in figure space (empty if it has nothing in it). The caller disposes it.</summary>
    public SKPath OutlineOf(BodyPart? part)
    {
        if (_parts is null && part is null)
            return FigureGeometry.Copy(Outline);
        var all = FigureGeometry.Empty();
        foreach (var item in ItemsOf(part))
            all = FigureGeometry.Union(all, FigureGeometry.Copy(item.Area));
        return all;
    }

    /// <summary>The piece painted topmost at <paramref name="figurePoint"/>; null for the rest of the body, or nothing.</summary>
    public BodyPart? PartAt(Point2D figurePoint)
    {
        for (var i = Items.Count - 1; _parts is not null && i >= 0; i--)
        {
            if (Items[i].Area.Contains((float)figurePoint.X, (float)figurePoint.Y))
                return _parts[i];
        }
        return null;
    }

    /// <summary>Paints one piece as <see cref="Draw(SKCanvas, float)"/> paints them all; <paramref name="between"/>: see <see cref="FigureItem.Draw"/>.</summary>
    public void Draw(SKCanvas canvas, float strokeWidth, BodyPart? part, Action<SKCanvas>? between) => Draw(canvas, strokeWidth, ItemsOf(part), between);

    /// <summary>Paints every item onto <paramref name="canvas"/>, whose transform maps figure space to the page; <paramref name="strokeWidth"/> is in figure units.</summary>
    public void Draw(SKCanvas canvas, float strokeWidth) => Draw(canvas, strokeWidth, Items, null);

    private static void Draw(SKCanvas canvas, float strokeWidth, IEnumerable<FigureItem> items, Action<SKCanvas>? between)
    {
        using var ink = new SKPaint
        {
            Color = SKColors.Black,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            StrokeJoin = SKStrokeJoin.Round,
            StrokeCap = SKStrokeCap.Round,
            IsAntialias = true
        };
        foreach (var item in items)
            item.Draw(canvas, ink, between);
    }
}

/// <summary>One thing a <see cref="FigureDrawing"/> paints.</summary>
internal abstract class FigureItem
{
    /// <summary>What it covers, in figure space - for hit-testing and highlighting.</summary>
    public abstract SKPath Area { get; }

    /// <summary>The sticker it belongs to, or null for skin.</summary>
    public abstract StickerId? Owner { get; }

    /// <summary>
    /// Whether it's only there to be seen through an opening in front of it (the inside of a hood):
    /// it can be clicked, but it's no part of its sticker's outline, and nothing drawn over it joins on to it.
    /// </summary>
    public virtual bool IsLining => false;

    /// <summary>
    /// Whether it's drawn art or text clipped to the clothes under it (<see cref="PartClip.Clothes"/>: a print)
    /// and on them: then it covers nothing that isn't painted already, and can be moved without anything
    /// else in the drawing changing (<see cref="FigureRenderer"/>'s redrawing of one print).
    /// </summary>
    public bool IsOnClothes { get; init; }

    /// <param name="between">Draws what lies between this item's piece of the figure and the pieces behind it (in figure space); null when nothing does.</param>
    public abstract void Draw(SKCanvas canvas, SKPaint ink, Action<SKCanvas>? between);
}

/// <summary>
/// A filled shape (a layer's skin, a sticker cover) with an ink outline. Inside
/// <see cref="InkMask"/> - the layer's seams where they lie over what's painted before it -
/// the outline is left out, so joints read as one body. A sleeve's round top can run right
/// along a seam's edge: <paramref name="rims"/> then moves the edge clear of its line.
/// </summary>
internal sealed class ShapeItem(SKPath path, SKColor fill, SKPath? inkMask, StickerId? owner = null, FabricFill? fabric = null, SeamRims? rims = null) : FigureItem
{
    public SKPath Path { get; } = path;

    public override SKPath Area => Path;

    public override StickerId? Owner { get; } = owner;

    public SKPath? InkMask { get; } = inkMask;

    public override void Draw(SKCanvas canvas, SKPaint ink, Action<SKCanvas>? between)
    {
        if (fabric is null)
        {
            using var paint = new SKPaint { Color = fill, Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(Path, paint);
        }
        else
        {
            // Each piece in its own region's frame (a sleeve's stripes turn with the arm),
            // all inside the item's outline, so its cuts stay cut.
            canvas.Save();
            canvas.ClipPath(Path, antialias: true);
            fabric.Draw(canvas, fill);
            canvas.Restore();
        }
        if ((rims is null ? InkMask : rims.Mask(InkMask, ink.StrokeWidth)) is { IsEmpty: false } mask)
        {
            canvas.Save();
            canvas.ClipPath(mask, SKClipOperation.Difference, antialias: true);
            canvas.DrawPath(Path, ink);
            canvas.Restore();
            if (between is not null)
                InkOver(canvas, ink, mask, between);
        }
        else
        {
            canvas.DrawPath(Path, ink);
        }
    }

    /// <summary>
    /// The ink the mask left out, put back where something lies between this piece and what it
    /// joins on to: there it's the edge of an arm over a box, not a shoulder. What's between is
    /// drawn into a layer of its own, and only the ink that falls on it is kept - so it's exact
    /// whatever that is, a picture's own outline included.
    /// </summary>
    private void InkOver(SKCanvas canvas, SKPaint ink, SKPath mask, Action<SKCanvas> between)
    {
        canvas.Save();
        canvas.ClipPath(mask, antialias: true);
        canvas.SaveLayer();
        between(canvas);
        using (var onlyOver = new SKPaint { BlendMode = SKBlendMode.SrcIn })
            canvas.SaveLayer(onlyOver);
        canvas.DrawPath(Path, ink);
        canvas.Restore();
        canvas.Restore();
        canvas.Restore();
    }
}

/// <summary>
/// The round tops of a garment's sleeves and legs (<paramref name="rims"/>: the joint and how far
/// out the cloth is there) against the seams of the layer they're in. Cloth tighter than the seam
/// has no line at the shoulder, looser cloth has a whole one, like a set-in sleeve. In between, the
/// seam's edge would run along the inside of the line itself and leave a thin, broken sliver of
/// it; so for a line that wide the edge steps aside, whichever way the line's middle lies.
/// </summary>
/// <param name="below">What the seams are over: the garment's own pieces so far (kept, not disposed).</param>
internal sealed class SeamRims(FigureLayer layer, IReadOnlyList<BodyEllipse> rims, SKPath below)
{
    // How far the edge keeps from the middle of the line, in line widths: half of one is the line, the rest leaves room for soft edges.
    private const double Clear = 1.2;

    private sealed record Fitted(float StrokeWidth, SKPath? Mask);

    // The last one made; a page draws a character with one line width. Swapped whole, so any thread can use it.
    private Fitted? _fitted;

    /// <summary>The mask for lines <paramref name="strokeWidth"/> wide: <paramref name="plain"/>, unless a line runs along its edge.</summary>
    public SKPath? Mask(SKPath? plain, float strokeWidth)
    {
        if (_fitted is { } last && last.StrokeWidth == strokeWidth)
            return last.Mask ?? plain;
        var clear = Clear * strokeWidth;
        var seams = layer.Seams.Select(seam =>
        {
            // Of several pieces round one joint, only the outermost has its line showing there.
            var radius = rims.Where(rim => rim.Center == seam.Center).Select(rim => rim.RadiusX).DefaultIfEmpty(0).Max();
            if (Math.Abs(radius - seam.RadiusX) >= clear)
                return seam;
            var edge = radius <= seam.RadiusX ? radius + clear : Math.Max(radius - clear, 0);
            return seam with { RadiusX = edge, RadiusY = edge };
        }).ToList();
        var fitted = new Fitted(strokeWidth, seams.SequenceEqual(layer.Seams) ? null : FigureRenderer.SeamMask(layer with { Seams = seams }, below) ?? FigureGeometry.Empty());
        _fitted = fitted;
        return fitted.Mask ?? plain;
    }
}

/// <summary>
/// A fabric (pattern and/or texture) over an item's colour: the pieces it's laid out in,
/// each with its region's frame. Shaders are made once and shared by every draw. A dye
/// pattern (<see cref="PatternFill.IsDye"/>) isn't repeated per piece: it is one
/// <see cref="DyeLayout"/>, fitted across all the pieces together in the first one's frame
/// (or the part's, when the caller fitted it to more than these pieces).
/// </summary>
internal sealed class FabricFill
{
    private readonly List<(SKPath Path, SKShader? Pattern, SKShader? Texture)> _pieces;
    private readonly DyeLayout? _dye;

    /// <param name="dye">The dye already fitted across the whole part these pieces are some of; null to fit it across the pieces (using <paramref name="seed"/> for streaks).</param>
    public FabricFill(IReadOnlyList<PartPiece> pieces, SKColor ground, Fabric fabric, double height, Func<string, ArtFile?> tiles, DyeLayout? dye = null, int seed = 0)
    {
        _pieces = pieces.Select(p => (p.Path,
            fabric.Pattern is { } pattern ? FabricShaders.Pattern(pattern, ground, p.Frame, height, tiles) : null,
            fabric.Texture is { } texture ? FabricShaders.Texture(texture, p.Frame, height, tiles) : null)).ToList();
        if (fabric.Pattern is { IsDye: true } dyed)
            _dye = dye ?? (pieces.Count > 0 ? DyeLayout.Fit(dyed, pieces.Select(p => p.Path), pieces[0].Frame, ground, seed) : null);
    }

    private FabricFill(IEnumerable<(SKPath Path, SKShader? Pattern, SKShader? Texture)> pieces, DyeLayout? dye) => (_pieces, _dye) = (pieces.ToList(), dye);

    /// <summary>The same cloth, laid out as it is, over <paramref name="path"/> instead.</summary>
    public FabricFill Over(SKPath path) => new(_pieces.Take(1).Select(p => p with { Path = path }), _dye);

    public void Draw(SKCanvas canvas, SKColor ground)
    {
        using var paint = new SKPaint { Style = SKPaintStyle.Fill, IsAntialias = true };
        foreach (var (path, pattern, texture) in _pieces)
        {
            paint.Shader = null;
            paint.Color = ground;
            canvas.DrawPath(path, paint);
            if (pattern != null)
            {
                paint.Color = SKColors.Black;
                paint.Shader = pattern;
                canvas.DrawPath(path, paint);
            }
            _dye?.Draw(canvas, path);
            if (texture != null)
            {
                // A shade drawn plainly, not multiplied: see FabricShaders.Texture.
                paint.Color = SKColors.Black;
                paint.Shader = texture;
                canvas.DrawPath(path, paint);
            }
        }
    }
}

/// <summary>
/// The V1 renderer: the body <see cref="CharacterRig"/> builds (generated, or built from
/// shapes), painted layer by layer (<see cref="BodyFigure.Layers"/>) - legs, torso, head,
/// arms in a front view (partly turned, the far arm usually first); far arm, body, head, near foot, near arm side on - each filled
/// with the skin colour (or a shape's own) and inked, with the ink left out at the seams
/// where a layer joins the ones behind it. So an arm crossing the chest keeps its outline,
/// while shoulders and hips read as one body.
/// </summary>
public sealed class FigureRenderer : ICharacterRenderer
{
    // Building the paths (the unions especially) is the expensive part; definitions are
    // immutable, so drawings are cached per definition value (and view and pose). A limb
    // drag makes a new pose on every pointer move, so each definition's cache is dropped
    // when it grows past a small bound. Dropped drawings aren't disposed here - another
    // thread may still be painting one - their native paths are freed when collected.
    // A drag of a print makes a new definition on every move instead: those are drawn from
    // the last drawing, the print alone made again (Redrawn; docs/sticker-system.md §19.1).
    private const int MaxPosesPerCharacter = 64;
    private readonly ConditionalWeakTable<CharacterDefinition, Dictionary<string, FigureDrawing>> _drawings = new();
    private readonly Lock _lock = new();

    public SKPath BuildSilhouette(CharacterDefinition character, CharacterPlacement placement, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, FigurePiece? piece = null)
    {
        var drawing = Drawing(character, angle, pose, overrides, revision, piece?.Division);
        if (piece is null)
            return FigureGeometry.Transformed(drawing.Outline, ToPage(placement));
        using var outline = drawing.OutlineOf(piece.Part);
        return FigureGeometry.Transformed(outline, ToPage(placement));
    }

    public void Draw(SKCanvas canvas, CharacterDefinition character, CharacterPlacement placement, float strokeMm, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, FigurePiece? piece = null, Action<SKCanvas>? between = null)
    {
        var drawing = Drawing(character, angle, pose, overrides, revision, piece?.Division);
        var matrix = ToPage(placement);
        var stroke = strokeMm / (float)Math.Max(placement.UnitHeightMm, 1e-6);
        canvas.Save();
        canvas.Concat(in matrix);
        if (piece is null)
        {
            drawing.Draw(canvas, stroke);
        }
        else
        {
            // What's between draws itself in page millimetres.
            var toFigure = matrix.Invert();
            drawing.Draw(canvas, stroke, piece.Part, between is null ? null : c =>
            {
                c.Save();
                c.Concat(in toFigure);
                between(c);
                c.Restore();
            });
        }
        canvas.Restore();
    }

    public BodyPart? PartAt(CharacterDefinition character, CharacterPlacement placement, Point2D pagePoint, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, IReadOnlyList<BodyPart?>? division = null)
    {
        // Every limb taken out where it's drawn anyway: the ones already lifted at the back or the front, the rest in the figure's own order.
        var usual = CharacterRig.Build(character, angle, pose).UsualOrder;
        var lifted = division ?? [null];
        var body = lifted.ToList().IndexOf(null);
        List<BodyPart?> order = [.. lifted.Take(body), .. usual.Where(p => p is null || !lifted.Contains(p)), .. lifted.Skip(body + 1)];
        return Drawing(character, angle, pose, overrides, revision, order, IsWholeFarArmInFront(division)).PartAt(placement.ToFigure(pagePoint));
    }

    public Rect2D Extent(CharacterDefinition character, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null)
    {
        var body = CharacterRig.Extent(character, angle, pose);
        if (character.Wardrobe.Stickers.Count == 0)
            return body;
        var drawing = Drawing(character, angle, pose, overrides, revision);
        if (!drawing.HasStickers)
            return body;
        var b = drawing.Outline.TightBounds;
        return Rect2D.FromEdges(Math.Min(body.Left, b.Left), Math.Min(body.Top, b.Top), Math.Max(body.Right, b.Right), Math.Max(body.Bottom, b.Bottom));
    }

    public StickerId? StickerAt(CharacterDefinition character, CharacterPlacement placement, Point2D pagePoint, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null) =>
        Drawing(character, angle, pose, overrides, revision).StickerAt(placement.ToFigure(pagePoint));

    public SKPath BuildStickerOutline(CharacterDefinition character, CharacterPlacement placement, StickerId sticker, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null)
    {
        using var outline = Drawing(character, angle, pose, overrides, revision).OutlineOf(sticker);
        return FigureGeometry.Transformed(outline, ToPage(placement));
    }

    /// <summary>The character's drawing in figure space, from the cache or built now - with limbs taken out of it if <paramref name="division"/> says so (<see cref="BodyFigure.Divided"/>).</summary>
    public FigureDrawing Drawing(CharacterDefinition character, ViewAngle angle = ViewAngle.Front, PoseData? pose = null,
        CharacterInstanceOverrides? overrides = null, CharacterRevisionId? revision = null, IReadOnlyList<BodyPart?>? division = null) =>
        Drawing(character, angle, pose, overrides, revision, division, IsWholeFarArmInFront(division));

    /// <summary>
    /// Whether the far arm was put in front of things by hand: then all of it is, shoulder too. Tucked behind
    /// the torso (<see cref="BodyFigure.IsFarShoulderBehind"/>), it would end in mid-air on a box held to the chest.
    /// </summary>
    private static bool IsWholeFarArmInFront(IReadOnlyList<BodyPart?>? division) =>
        division?.SkipWhile(p => p is not null).Contains(BodyPart.LeftArm) == true;

    private FigureDrawing Drawing(CharacterDefinition character, ViewAngle angle, PoseData? pose, CharacterInstanceOverrides? overrides, CharacterRevisionId? revision,
        IReadOnlyList<BodyPart?>? division, bool wholeFarArm)
    {
        var look = revision is { } id && character.Revisions.TryGetValue(id, out var r) ? r : null;
        var key = angle + ":" + pose?.HeadView + ":" + pose?.HipsShift + ":" + string.Join(";", (pose?.BoneRotations ?? []).Select(b => $"{b.Bone}={b.Degrees:R}"))
            + ":" + string.Join(";", (pose?.Expression ?? []).Select(e => e.Key + "=" + e.Value))
            + ":" + CharacterLooks.CacheKey(look, overrides)
            + (division is null ? "" : ":" + string.Join(",", division.Select(part => part?.ToString() ?? "body")) + (wholeFarArm ? "!" : ""));
        lock (_lock)
        {
            var cache = _drawings.GetValue(character, _ => []);
            if (cache.TryGetValue(key, out var cached))
                return cached;
            if (cache.Count >= MaxPosesPerCharacter)
                cache.Clear();
            var resolved = CharacterLooks.Resolve(character, look, overrides);
            // The same character but for one print - a drag of it makes one on every pointer move: only the print is drawn again.
            if (division is null)
            {
                foreach (var (before, basis) in _recent)
                {
                    if (before != key || Redrawn(character, Worn(resolved, pose), basis, out var next) is not { } redrawn)
                        continue;
                    Redraws++;
                    Remember(key, next!);
                    return cache[key] = redrawn;
                }
            }
            var figure = CharacterRig.Build(character, angle, pose).Divided(division);
            if (wholeFarArm)
                figure = figure with { IsFarShoulderBehind = false };
            var drawing = Build(character, figure, resolved, pose, out var built);
            Builds++;
            if (division is null)
                Remember(key, built);
            return cache[key] = drawing;
        }
    }

    // The last few drawings made, newest first, with what they were made from (under the lock).
    private const int MaxRecent = 4;
    private readonly List<(string Key, Basis Basis)> _recent = [];

    private void Remember(string key, Basis basis)
    {
        _recent.Insert(0, (key, basis));
        if (_recent.Count > MaxRecent)
            _recent.RemoveAt(MaxRecent);
    }

    /// <summary>How many drawings were built from nothing, and how many made from another by drawing one print again (<see cref="Redrawn"/>).</summary>
    public int Builds { get; private set; }

    /// <inheritdoc cref="Builds"/>
    public int Redraws { get; private set; }

    /// <summary>A bare figure: the body alone, in the character's skin colour.</summary>
    public static FigureDrawing Build(CharacterDefinition character, BodyFigure figure) =>
        Build(character, figure, new CharacterLook([], new Dictionary<string, ColorValue>(), new Dictionary<string, Fabric>()), null);

    /// <summary>
    /// Paints the figure's layers back to front: each layer's body - the skin, then each
    /// other colour a body built from shapes gives its shapes (<see cref="FigureGeometry.LayerFills"/>;
    /// a slot the character never set is the skin colour) - then, in the look's order (slot
    /// z-order, then stacking), every worn sticker's pieces that belong in that layer: its
    /// covers merged per colour, then its drawn parts, with the sticker's cut parts taken
    /// out and its clipped parts clipped. Body colours and covers are inked on their own
    /// outline, except in the layer's seams where they lie over the layers before it; drawn
    /// art brings its own lines. Sticker parts on a region the figure leaves out
    /// (<see cref="BodyFigure.Absent"/>) aren't drawn.
    /// </summary>
    public static FigureDrawing Build(CharacterDefinition character, BodyFigure figure, CharacterLook look, PoseData? pose) =>
        Build(character, figure, look, pose, out _);

    /// <param name="basis">What the drawing was made from, kept for <see cref="Redrawn"/>.</param>
    private static FigureDrawing Build(CharacterDefinition character, BodyFigure figure, CharacterLook look, PoseData? pose, out Basis basis)
    {
        look = Worn(look, pose);
        var height = CharacterRig.Height(character);
        var skinColor = look.Color(CharacterDefinition.SkinSlot, character.Skin);
        var skin = FigureGeometry.ToSk(skinColor);
        var tiles = TileLookup(character);
        var stickers = Geometry(figure, look, pose, height, tiles);
        var bodySkin = FigureGeometry.Empty();
        foreach (var layer in figure.Layers.Where(l => l.HasBody))
            bodySkin = FigureGeometry.Union(bodySkin, FigureGeometry.LayerSkin(layer));

        // What's been painted in earlier layers - everything, and each sticker's own pieces.
        // Skin at a seam merges with whatever it lies over; a garment only with itself (a
        // sleeve with its shirt at the shoulder), so a shirt's hem over the trousers keeps its line.
        var items = new List<FigureItem>();
        // Which layer each item is in, and which sticker's it is (-1: the body's).
        var places = new List<(int Layer, int Sticker)>();
        void Place(int layer, int sticker)
        {
            while (places.Count < items.Count)
                places.Add((layer, sticker));
        }
        var parts = figure.Order is null ? null : new List<BodyPart?>();
        var below = FigureGeometry.Empty();
        // Partly turned, the far arm behind the body joins nothing: the back's line runs between
        // them, so no layer leaves its ink out over it. Kept apart from what's below till the end.
        var farArm = FigureGeometry.Empty();
        // Nor does anything join the inside of a hood, which shows only where nothing else is.
        var linings = new List<SKPath>();
        var belowOwn = stickers.Select(_ => FigureGeometry.Empty()).ToList();

        // Where a layer's ink is left out: over what's below it - everything for skin, its own pieces for a sticker.
        // In a figure taken apart two joints need more care (docs/limb-layers.md).
        bool LegInFront(FigureLayer layer) => figure.PartOf(layer.Kind) is { } part && part.IsLeg() && items.Count > 0 && figure.IsInFront(part);
        SKPath? Mask(FigureLayer layer, StickerId? owner, SKPath own)
        {
            // A leg in front of the body lies over whatever's worn there: it joins only what still shows, not trousers under a shirt.
            if (LegInFront(layer))
            {
                using var showing = Showing(items.Take(parts!.Count), owner);
                return SeamMask(layer, showing);
            }
            // The body in front of an arm or the head: each joint is with that part alone, and the other seams with everything but it.
            if (layer.Joints is { Count: > 0 } joints)
            {
                SKPath PaintedBy(Func<BodyPart?, bool> which)
                {
                    var area = FigureGeometry.Empty();
                    for (var i = 0; i < parts!.Count; i++) // the layers before this one: its own items aren't in there yet
                    {
                        if (which(parts[i]) && !items[i].IsLining && (owner is null || items[i].Owner == owner))
                            area = FigureGeometry.Union(area, FigureGeometry.Copy(items[i].Area));
                    }
                    return area;
                }
                using var rest = PaintedBy(p => p is not { } limb || (!joints.ContainsKey(limb) && !(limb == BodyPart.LeftArm && figure.IsFarArmBehind)));
                var mask = SeamMask(layer, rest) ?? FigureGeometry.Empty();
                foreach (var (limb, joint) in joints)
                {
                    using var its = PaintedBy(p => p == limb);
                    if (SeamMask(layer with { Seams = [joint] }, its) is { } more)
                        mask = FigureGeometry.Union(mask, more);
                }
                return mask;
            }
            return SeamMask(layer, own);
        }
        // Partly turned with the far hand on the body: the shoulder stays behind the torso as painted, clothes and all.
        var torso = figure.IsFarShoulderBehind ? FigureGeometry.Empty() : null;
        for (var at = 0; at < figure.Layers.Count; at++)
        {
            var layer = figure.Layers[at];
            using var hidden = layer.Kind == FigureLayerKind.LeftArm && torso is { IsEmpty: false } ? HiddenUpperArm(figure, stickers, torso, height) : null;
            var isFarArm = layer.Kind == FigureLayerKind.LeftArm && figure.IsFarArmBehind;
            var painted = FigureGeometry.Empty();
            if (layer.HasBody)
            {
                // One item per colour, each inked on its own outline: where two colours meet
                // in a layer there's a line, while the seams still hide the joints.
                var seams = hidden is null ? Mask(layer, null, below) : null;
                foreach (var (slot, whole) in FigureGeometry.LayerFills(layer))
                {
                    var path = whole;
                    if (hidden is not null)
                    {
                        path = FigureGeometry.Combine(whole, hidden, SKPathOp.Difference);
                        whole.Dispose();
                    }
                    var fill = slot == CharacterDefinition.SkinSlot ? skin : FigureGeometry.ToSk(look.Color(slot, skinColor));
                    items.Add(new ShapeItem(path, fill, seams));
                    painted = FigureGeometry.Union(painted, FigureGeometry.Copy(path));
                }
                Place(at, -1);
            }
            if (layer.Kind == FigureLayerKind.Back)
            {
                // Behind everything else at the back, long hair too.
                for (var i = 0; i < stickers.Count; i++)
                {
                    if (stickers[i].Lining is not { Count: > 0 } inside)
                        continue;
                    var area = StickerArtPieces.Area(inside, height);
                    linings.Add(area);
                    items.Add(new ArtItem(inside, area, look.Stickers[i].Asset.Id, null, null, null, lining: true));
                    Place(at, i);
                }
            }
            for (var i = 0; i < stickers.Count; i++)
            {
                // An arm coming out from behind the torso joins nothing there: the torso's edge runs across it.
                var mask = hidden is null ? Mask(layer, look.Stickers[i].Asset.Id, belowOwn[i]) : null;
                var tops = stickers[i].Tops.Where(t => t.Layer == layer.Kind).Select(t => t.Top).ToList();
                var rims = tops.Count > 0 && mask is not null && layer.Joints is not { Count: > 0 } && !LegInFront(layer)
                    ? new SeamRims(layer, tops, FigureGeometry.Copy(belowOwn[i]))
                    : null;
                using var clothes = ClothesCoverage(stickers, i, layer.Kind);
                using var hair = HairCoverage(look.Stickers, stickers, i, layer.Kind);
                var own = FigureGeometry.Empty();
                foreach (var item in StickerItems(look.Stickers[i], stickers[i], layer.Kind, look, bodySkin, clothes, hair, mask, rims, height, tiles, hidden))
                {
                    items.Add(item);
                    own = FigureGeometry.Union(own, FigureGeometry.Copy(item.Area));
                }
                Place(at, i);
                painted = FigureGeometry.Union(painted, FigureGeometry.Copy(own));
                if (isFarArm)
                    own.Dispose();
                else
                    belowOwn[i] = FigureGeometry.Union(belowOwn[i], own);
            }
            if (torso is not null && layer.Kind == FigureLayerKind.Torso)
                torso = FigureGeometry.Union(torso, FigureGeometry.Copy(painted));
            if (isFarArm)
                farArm = FigureGeometry.Union(farArm, painted);
            else
                below = FigureGeometry.Union(below, painted);
            while (parts?.Count < items.Count)
                parts.Add(figure.PartOf(layer.Kind));
        }
        bodySkin.Dispose();
        torso?.Dispose();
        foreach (var own in belowOwn)
            own.Dispose();
        var outline = FigureGeometry.Union(below, farArm);
        foreach (var lining in linings)
            outline = FigureGeometry.Union(outline, FigureGeometry.Copy(lining));
        var drawing = new FigureDrawing(items, outline, parts);
        basis = new Basis(character, figure, look, pose, height, stickers, drawing, places);
        return drawing;
    }

    /// <summary>What's worn once the face has had its say: the look, with the blush and the tongue an expression asks for.</summary>
    private static CharacterLook Worn(CharacterLook look, PoseData? pose) => Tongue.On(Blush.On(look, pose?.Expression), pose?.Expression);

    /// <summary>
    /// What a drawing was built from, kept for the last few so that a character that differs from one of
    /// them by a single print can be drawn from it (<see cref="Redrawn"/>) instead of from nothing.
    /// </summary>
    private sealed class Basis(CharacterDefinition character, BodyFigure figure, CharacterLook look, PoseData? pose, double height,
        List<StickerGeometry> stickers, FigureDrawing drawing, List<(int Layer, int Sticker)> places)
    {
        public CharacterDefinition Character => character;
        public BodyFigure Figure => figure;
        public CharacterLook Look => look;
        public PoseData? Pose => pose;
        public double Height => height;
        public List<StickerGeometry> Stickers => stickers;
        public FigureDrawing Drawing => drawing;
        public List<(int Layer, int Sticker)> Places => places;

        /// <summary>The clothes under one sticker in each layer (<see cref="ClothesCoverage"/>), worked out once and kept: they're the same for every drawing made from this one.</summary>
        public Dictionary<(int Sticker, FigureLayerKind Layer), SKPath> Clothes { get; init; } = [];

        /// <summary>
        /// Whether nothing in the drawing depends on what's painted where but its seams: a figure in one piece, its far
        /// shoulder not tucked behind its body, and no garment with a piece cut out of it - a print showing in such an
        /// opening may lie where nothing else is painted.
        /// </summary>
        public bool IsPlain { get; } = figure.Order is null && !figure.IsFarShoulderBehind && figure.Layers.All(l => l.Joints is not { Count: > 0 })
            && stickers.All(s => s.Covers.All(c => c.Part.Blend != PartBlend.Cut));
    }

    /// <summary>Whether a sticker is only drawn or typed designs that stay on the clothes under them - a print: no cover of its own, nothing cut out, not hair.</summary>
    private static bool IsPrint(WornSticker worn) =>
        !StickerSlots.IsHair(worn.Slot) && worn.Asset.Sticker.Parts.Count > 0
        && worn.Asset.Sticker.Parts.All(p => p is { Art: not null, Cover: null, Clip: PartClip.Clothes } && p.Blend != PartBlend.Cut);

    /// <summary>
    /// <paramref name="character"/>'s drawing made from <paramref name="basis"/>, the drawing of a character that is
    /// the same but for one print (moved, resized, turned, retyped, recoloured - a drag of it across a
    /// hoodie makes such a character on every pointer move, #190) - or null if it isn't that, and the drawing has to be built.
    /// <para>A print on the clothes under it covers nothing they don't (<see cref="FigureItem.IsOnClothes"/>), so nothing else
    /// in the drawing follows from where it is: every other item, the seams' masks and the outline are the basis's own,
    /// and only the print's items are made again. The result draws exactly as one built from nothing does.</para>
    /// </summary>
    private static FigureDrawing? Redrawn(CharacterDefinition character, CharacterLook look, Basis basis, out Basis? next)
    {
        next = null;
        var was = basis.Look;
        if (!basis.IsPlain || look.Stickers.Count != was.Stickers.Count || !Same(look.Colors, was.Colors) || !Same(look.Fabrics, was.Fabrics)
            || !SameBody(character, basis.Character))
            return null;
        var changed = -1;
        for (var i = 0; i < look.Stickers.Count; i++)
        {
            var (now, before) = (look.Stickers[i], was.Stickers[i]);
            if (now.Asset.Id != before.Asset.Id || now.Slot != before.Slot || now.StackIndex != before.StackIndex || now.Variant != before.Variant || now.Side != before.Side)
                return null;
            if (ReferenceEquals(now.Asset, before.Asset))
                continue;
            if (changed >= 0)
                return null;
            changed = i;
        }
        if (changed < 0 || !IsPrint(look.Stickers[changed]) || !IsPrint(was.Stickers[changed]) || basis.Stickers[changed].Lining.Count > 0)
            return null;
        if (!Enumerable.Range(0, basis.Places.Count).Where(i => basis.Places[i].Sticker == changed).All(i => basis.Drawing.Items[i].IsOnClothes))
            return null; // it was off the clothes: the outline went round it there

        var (figure, height) = (basis.Figure, basis.Height);
        var tiles = TileLookup(character);
        var worn = look.Stickers[changed];
        var geometry = StickerGeometry.Of(figure, worn, look, basis.Pose, height, tiles);
        var items = new List<FigureItem>(basis.Drawing.Items.Count);
        var places = new List<(int Layer, int Sticker)>(basis.Places.Count);
        using var none = FigureGeometry.Empty();
        var old = 0;
        for (var at = 0; at < figure.Layers.Count; at++)
        {
            void Kept(Func<int, bool> which)
            {
                // A hood's inside (a lining) is put in before every sticker's own items, whichever sticker it is.
                for (; old < basis.Places.Count && basis.Places[old].Layer == at && (basis.Drawing.Items[old].IsLining || which(basis.Places[old].Sticker)); old++)
                {
                    if (basis.Places[old].Sticker == changed)
                        continue;
                    items.Add(basis.Drawing.Items[old]);
                    places.Add(basis.Places[old]);
                }
            }
            Kept(sticker => sticker <= changed);
            var kind = figure.Layers[at].Kind;
            if (geometry.Art.Any(a => a.Layer == kind) || geometry.Text.Any(t => t.Layer == kind))
            {
                if (!basis.Clothes.TryGetValue((changed, kind), out var clothes))
                    basis.Clothes[(changed, kind)] = clothes = ClothesCoverage(basis.Stickers, changed, kind);
                foreach (var item in StickerItems(worn, geometry, kind, look, none, clothes, none, null, null, height, tiles))
                {
                    if (!item.IsOnClothes)
                        return null; // dragged off them: now it does cover what nothing else does
                    items.Add(item);
                    places.Add((at, changed));
                }
            }
            Kept(_ => true);
        }
        var drawing = new FigureDrawing(items, basis.Drawing.Outline);
        var stickers = basis.Stickers.ToList();
        stickers[changed] = geometry;
        next = new Basis(character, figure, look, basis.Pose, height, stickers, drawing, places) { Clothes = basis.Clothes };
        return drawing;
    }

    /// <summary>Whether two characters have one figure, skin and set of pattern tiles - all a drawing takes from a character besides what it wears (which the look says).</summary>
    private static bool SameBody(CharacterDefinition a, CharacterDefinition b) =>
        ReferenceEquals(a.Modules, b.Modules) && a.Body == b.Body && ReferenceEquals(a.Skeleton, b.Skeleton) && a.Skin == b.Skin
        && ReferenceEquals(a.Wardrobe.Tiles, b.Wardrobe.Tiles);

    private static bool Same<T>(IReadOnlyDictionary<string, T> a, IReadOnlyDictionary<string, T> b) =>
        a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var other) && EqualityComparer<T>.Default.Equals(kv.Value, other));

    /// <summary>
    /// What the torso hides of a far arm whose hand is over it (<see cref="BodyFigure.IsFarShoulderBehind"/>): the
    /// upper arm where it's over <paramref name="torso"/>, but none of the forearm and hand. Taken out of the arm
    /// rather than clipped, so what's left is inked all the way round. The caller disposes it.
    /// </summary>
    private static SKPath HiddenUpperArm(BodyFigure figure, List<StickerGeometry> stickers, SKPath torso, double height)
    {
        var (upper, lower) = (figure.Regions.LeftArm.Upper, figure.Regions.LeftArm.Lower);
        var hand = figure.Regions.LeftHand;
        var sleeve = stickers.Max(s => (double?)s.Eases.GetValueOrDefault(BodyRegion.Arm)) * height ?? 0;
        // Wider than the arm, so nothing of a full sleeve or a shape's own bulge is left lying on the chest.
        const double room = 1.3;
        using var shoulder = FigureGeometry.Capsule(upper with { FromRadius = upper.FromRadius * room + sleeve, ToRadius = upper.ToRadius * room + sleeve });
        using var over = FigureGeometry.Combine(shoulder, torso, SKPathOp.Intersect);
        using var forearm = FigureGeometry.Union(
            FigureGeometry.Capsule(lower with { FromRadius = lower.FromRadius + sleeve, ToRadius = lower.ToRadius + sleeve }),
            FigureGeometry.Oval(hand with { RadiusX = hand.RadiusX * room, RadiusY = hand.RadiusY * room }));
        return FigureGeometry.Combine(over, forearm, SKPathOp.Difference);
    }

    /// <summary>What <paramref name="owner"/> (null: the skin) has painted that nothing painted since covers. The caller disposes it.</summary>
    private static SKPath Showing(IEnumerable<FigureItem> items, StickerId? owner)
    {
        var showing = FigureGeometry.Empty();
        foreach (var item in items)
        {
            if (item.Owner == owner)
            {
                showing = FigureGeometry.Union(showing, FigureGeometry.Copy(item.Area));
                continue;
            }
            var left = FigureGeometry.Combine(showing, item.Area, SKPathOp.Difference);
            showing.Dispose();
            showing = left;
        }
        return showing;
    }

    /// <summary>
    /// Every worn sticker on the figure, in the look's order. Layers in one slot are fitted
    /// as they go on (<see cref="StickerCovers.FittedOver"/>): each cover a little looser
    /// than the loosest one on its region under it in that slot, so nothing underneath
    /// shows round its edge. One sticker per slot is drawn exactly as it's made.
    /// </summary>
    private static List<StickerGeometry> Geometry(BodyFigure figure, CharacterLook look, PoseData? pose, double height, Func<string, ArtFile?> tiles)
    {
        var result = new List<StickerGeometry>(look.Stickers.Count);
        var under = new Dictionary<string, Dictionary<BodyRegion, double>>(StringComparer.Ordinal);
        foreach (var worn in look.Stickers)
        {
            var below = under.TryGetValue(worn.Slot, out var slot) ? slot : null;
            var geometry = StickerGeometry.Of(figure, worn, look, pose, height, tiles, below);
            result.Add(geometry);
            if (geometry.Eases.Count == 0)
                continue;
            below ??= under[worn.Slot] = [];
            foreach (var (region, ease) in geometry.Eases)
                below[region] = Math.Max(below.GetValueOrDefault(region), ease);
        }
        return result;
    }

    /// <summary>
    /// What's worn under sticker <paramref name="exclude"/> in <paramref name="layer"/>: every
    /// other sticker's own cover pieces there (<see cref="PartClip.Clothes"/>) - what a print
    /// clips to, so it stays on the garment underneath instead of spilling past its edge. The
    /// caller disposes it.
    /// </summary>
    private static SKPath ClothesCoverage(List<StickerGeometry> stickers, int exclude, FigureLayerKind layer)
    {
        var result = FigureGeometry.Empty();
        for (var j = 0; j < stickers.Count; j++)
        {
            if (j == exclude)
                continue;
            foreach (var (part, piece) in stickers[j].Covers)
            {
                if (piece.Layer == layer && part.Blend != PartBlend.Cut && part.Clip is null)
                    result = FigureGeometry.Union(result, FigureGeometry.Copy(piece.Path));
            }
        }
        return result;
    }

    /// <summary>
    /// What's drawn as hair beside sticker <paramref name="exclude"/> in <paramref name="layer"/>: the
    /// drawn-art areas of every other sticker worn in a hair slot (<see cref="StickerSlots.IsHair"/>),
    /// not counting cut or clipped parts (<see cref="PartClip.Hair"/>) - what a streak clips to, so
    /// it stays on the hair instead of spilling past its edge. The caller disposes it.
    /// </summary>
    private static SKPath HairCoverage(IReadOnlyList<WornSticker> worn, List<StickerGeometry> stickers, int exclude, FigureLayerKind layer)
    {
        var result = FigureGeometry.Empty();
        for (var j = 0; j < stickers.Count; j++)
        {
            if (j == exclude || !StickerSlots.IsHair(worn[j].Slot))
                continue;
            foreach (var piece in stickers[j].Art)
            {
                if (piece.Layer == layer && piece.Part.Blend != PartBlend.Cut && piece.Part.Clip is null)
                    result = FigureGeometry.Union(result, FigureGeometry.Copy(piece.Area));
            }
        }
        return result;
    }

    /// <summary>
    /// A worn sticker on the figure: its cover pieces, its drawn parts and its typed text
    /// parts, each mapped into figure space - and <see cref="Eases"/>, how loose its own
    /// covers went on per region (not cut or clipped ones), for the layers over it in its slot;
    /// and <see cref="Tops"/>, the round end of each sleeve or leg that starts at its joint (<see cref="SeamRims"/>);
    /// and <see cref="Lining"/>, the inside of a hood that's up (<see cref="StickerArtPieces.Lining"/>).
    /// </summary>
    private sealed record StickerGeometry(List<(StickerPart Part, PartPiece Piece)> Covers, List<ArtPiece> Art, List<TextPiece> Text, IReadOnlyDictionary<BodyRegion, double> Eases,
        List<(FigureLayerKind Layer, BodyEllipse Top)> Tops, IReadOnlyList<ArtStroke> Lining)
    {
        /// <param name="under">The loosest cover per region among the layers under this one in its slot, or null for the bottom layer.</param>
        public static StickerGeometry Of(BodyFigure figure, WornSticker worn, CharacterLook look, PoseData? pose, double height, Func<string, ArtFile?> tiles,
            IReadOnlyDictionary<BodyRegion, double>? under = null)
        {
            var sticker = worn.Asset.Sticker;
            // A split eye (docs/sticker-system.md §21) picks its expression from "eyesLeft"/
            // "eyesRight" instead of the shared "eyes" key, once it's worn on one side.
            var expressionSlot = worn.Side is { } wornSide ? StickerSlots.SidedSlot(worn.Slot, wornSide) : worn.Slot;
            var variant = StickerArtPieces.VariantFor(sticker, expressionSlot, pose?.Expression, worn.Variant);
            var parts = sticker.Parts.Where(p => p.AppliesTo(variant)).ToList();
            var covers = new List<(StickerPart, PartPiece)>();
            var eases = new Dictionary<BodyRegion, double>();
            var tops = new List<(FigureLayerKind, BodyEllipse)>();
            foreach (var part in parts)
            {
                if (part.Cover is not { } cover)
                    continue;
                var fitted = StickerCovers.FittedOver(cover, part.Region, under);
                covers.AddRange(StickerCovers.Pieces(figure, part, fitted, height).Select(p => (part, p)));
                if (part.Blend != PartBlend.Cut && part.Region is (BodyRegion.Arm or BodyRegion.Leg) && Math.Min(cover.From, cover.To) <= 0)
                {
                    foreach (var side in StickerArtPieces.Sides(figure, part))
                    {
                        var upper = (part.Region == BodyRegion.Arm ? figure.Regions.Arm(side) : figure.Regions.Leg(side)).Upper;
                        var radius = upper.FromRadius + fitted.EaseOrDefault * height;
                        tops.Add((StickerCovers.LayerOf(figure, part, side), new BodyEllipse(upper.From, radius, radius)));
                    }
                }
                if (part.Blend != PartBlend.Cut && part.Clip is null)
                    eases[part.Region] = Math.Max(eases.GetValueOrDefault(part.Region), fitted.EaseOrDefault);
            }

            var text = new List<TextPiece>();
            foreach (var part in parts.Where(p => p is { Art: not null, Text: not null }))
            {
                foreach (var (side, matrix, runs, color, bounds, anchor) in StickerArtPieces.MapText(figure, part, part.Art!, part.Text!, look))
                    text.Add(new TextPiece(part, StickerCovers.LayerOf(figure, part, side), matrix, runs, color, BoundsArea(bounds, matrix), anchor));
            }

            var art = new List<ArtPiece>();
            var lining = new List<ArtStroke>();
            // What's on the head is drawn for the head's view, which may be its own; the rest for the body's.
            foreach (var seen in sticker.Parts.Where(p => p is { Art: not null, Cover: null, Text: null }).GroupBy(p => (Angle: figure.AngleOf(p.Region), Back: figure.IsMirrored(p.Region))))
            {
                var shown = seen.Key.Back ? StickerArtPieces.LookingBack(worn.Asset, variant, seen.Key.Angle) : variant;
                if (StickerArtPieces.ArtFor(worn.Asset, shown, seen.Key.Angle) is not var (parsed, drawnFor))
                    continue;
                foreach (var part in seen.Where(p => p.AppliesTo(shown)))
                {
                    foreach (var (side, elements, anchor) in StickerArtPieces.Map(figure, worn, part, part.Art!, parsed, drawnFor, look, height, tiles))
                    {
                        art.Add(new ArtPiece(part, StickerCovers.LayerOf(figure, part, side), elements, anchor, StickerArtPieces.Area(elements, height)));
                        if (worn.Slot == StickerSlots.Headwear && part is { Region: BodyRegion.Head, Clip: null } && part.Blend != PartBlend.Cut && part.Depth != PartDepth.Back)
                            lining.AddRange(StickerArtPieces.Lining(elements, figure.Regions.Head));
                    }
                }
            }
            return new StickerGeometry(covers, art, text, eases, tops, lining);
        }
    }

    /// <summary>One drawn part (one side of it, for a limb) in figure space: its elements and the area they cover.</summary>
    private sealed record ArtPiece(StickerPart Part, FigureLayerKind Layer, IReadOnlyList<ArtStroke> Elements, SKPoint? Anchor, SKPath Area);

    /// <summary>One typed text part (one side of it, for a limb) in figure space: its runs, colour, placement and the area it covers (its bounds rectangle, mapped - not its glyphs' own shape).</summary>
    private sealed record TextPiece(StickerPart Part, FigureLayerKind Layer, SKMatrix Matrix, IReadOnlyList<Lettering.TextRun> Runs, SKColor Color, SKPath Area, SKPoint? Anchor);

    /// <summary>A text piece's hit-test area: <paramref name="bounds"/> (its own drawing space), mapped through <paramref name="matrix"/> - a quad, not necessarily axis-aligned once turned.</summary>
    private static SKPath BoundsArea(SKRect bounds, SKMatrix matrix)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(matrix.MapPoint(bounds.Left, bounds.Top));
        builder.LineTo(matrix.MapPoint(bounds.Right, bounds.Top));
        builder.LineTo(matrix.MapPoint(bounds.Right, bounds.Bottom));
        builder.LineTo(matrix.MapPoint(bounds.Left, bounds.Bottom));
        builder.Close();
        return builder.Detach();
    }

    /// <summary>
    /// Where a clipped item can be clicked: its area inside <paramref name="keep"/> - or, if
    /// that comes out empty (the piece is off the hair it's clipped to, or the intersection
    /// failed on awkward art), its whole area, so it can still be found and dragged back.
    /// Its drawing is clipped either way.
    /// </summary>
    private static SKPath ClippedArea(SKPath area, SKPath keep) => ClippedArea(area, keep, out _);

    /// <param name="inside">Whether it is its area inside <paramref name="keep"/>, not the whole of it.</param>
    private static SKPath ClippedArea(SKPath area, SKPath keep, out bool inside)
    {
        var clipped = FigureGeometry.Combine(area, keep, SKPathOp.Intersect);
        inside = !clipped.IsEmpty;
        if (inside)
            return clipped;
        clipped.Dispose();
        return FigureGeometry.Copy(area);
    }

    /// <summary>What <paramref name="clip"/> keeps a long-lived art or text item inside - an owned copy, since <paramref name="bodySkin"/>, <paramref name="own"/>, <paramref name="clothes"/> and <paramref name="hair"/> are disposed once this layer is done.</summary>
    private static SKPath? PersistedClip(PartClip? clip, SKPath bodySkin, SKPath own, SKPath clothes, SKPath hair) => clip switch
    {
        PartClip.Body => FigureGeometry.Copy(bodySkin),
        PartClip.Sticker => FigureGeometry.Copy(own),
        PartClip.Clothes => clothes.IsEmpty ? null : FigureGeometry.Copy(clothes),
        PartClip.Hair => hair.IsEmpty ? null : FigureGeometry.Copy(hair),
        _ => null
    };

    /// <summary>What one worn sticker paints in one layer: its covers merged per colour slot, then its drawn and typed parts - minus its cuts and what's <paramref name="hidden"/> behind the torso, clipped as asked.</summary>
    private static IEnumerable<FigureItem> StickerItems(WornSticker worn, StickerGeometry geometry, FigureLayerKind layer,
        CharacterLook look, SKPath bodySkin, SKPath clothes, SKPath hair, SKPath? mask, SeamRims? rims, double height, Func<string, ArtFile?> tiles, SKPath? hidden = null)
    {
        var here = geometry.Covers.Where(p => p.Piece.Layer == layer).ToList();
        var art = geometry.Art.Where(a => a.Layer == layer).ToList();
        var text = geometry.Text.Where(t => t.Layer == layer).ToList();
        if (here.Count == 0 && art.Count == 0 && text.Count == 0)
            yield break;
        var sticker = worn.Asset.Sticker;
        var cuts = hidden is null ? FigureGeometry.Empty() : FigureGeometry.Copy(hidden);
        foreach (var (_, piece) in here.Where(p => p.Part.Blend == PartBlend.Cut))
            cuts = FigureGeometry.Union(cuts, FigureGeometry.Copy(piece.Path));
        foreach (var piece in art.Where(a => a.Part.Blend == PartBlend.Cut))
            cuts = FigureGeometry.Union(cuts, FigureGeometry.Copy(piece.Area));
        foreach (var piece in text.Where(t => t.Part.Blend == PartBlend.Cut))
            cuts = FigureGeometry.Union(cuts, FigureGeometry.Copy(piece.Area));
        var own = FigureGeometry.Empty();
        foreach (var (_, piece) in geometry.Covers.Where(p => p.Part.Blend != PartBlend.Cut && p.Part.Clip is null))
            own = FigureGeometry.Union(own, FigureGeometry.Copy(piece.Path));

        foreach (var group in here.Where(p => p.Part.Blend != PartBlend.Cut).GroupBy(p => p.Part.Cover!.Color))
        {
            var fallback = sticker.Colors.TryGetValue(group.Key, out var c) ? c : ColorValue.FromHex("#9a9a9a");
            var path = FigureGeometry.Empty();
            foreach (var (part, piece) in group)
            {
                var shape = part.Clip switch
                {
                    PartClip.Body => FigureGeometry.Combine(piece.Path, bodySkin, SKPathOp.Intersect),
                    PartClip.Sticker => FigureGeometry.Combine(piece.Path, own, SKPathOp.Intersect),
                    PartClip.Clothes => clothes.IsEmpty ? FigureGeometry.Copy(piece.Path) : FigureGeometry.Combine(piece.Path, clothes, SKPathOp.Intersect),
                    PartClip.Hair => hair.IsEmpty ? FigureGeometry.Copy(piece.Path) : FigureGeometry.Combine(piece.Path, hair, SKPathOp.Intersect),
                    _ => FigureGeometry.Copy(piece.Path)
                };
                path = FigureGeometry.Union(path, shape);
            }
            if (!cuts.IsEmpty)
            {
                var cut = FigureGeometry.Combine(path, cuts, SKPathOp.Difference);
                path.Dispose();
                path = cut;
            }
            if (path.IsEmpty)
            {
                path.Dispose();
                continue;
            }
            var ground = FigureGeometry.ToSk(look.Color(group.Key, fallback));
            var fabric = look.FabricOf(group.Key) is { } f
                ? new FabricFill(group.Select(g => g.Piece).ToList(), ground, f, height, tiles, seed: DyeLayout.Seed(worn.Asset.Id.Value, group.Key))
                : null;
            yield return new ShapeItem(path, ground, mask, worn.Asset.Id, fabric, rims);
        }

        foreach (var piece in art.Where(a => a.Part.Blend != PartBlend.Cut))
        {
            var keep = PersistedClip(piece.Part.Clip, bodySkin, own, clothes, hair);
            var inside = false;
            var area = keep is null ? FigureGeometry.Copy(piece.Area) : ClippedArea(piece.Area, keep, out inside);
            var onClothes = inside && piece.Part.Clip == PartClip.Clothes;
            if (!cuts.IsEmpty)
            {
                var cut = FigureGeometry.Combine(area, cuts, SKPathOp.Difference);
                area.Dispose();
                area = cut;
            }
            if (area.IsEmpty)
            {
                area.Dispose();
                keep?.Dispose();
                continue;
            }
            yield return new ArtItem(piece.Elements, area, worn.Asset.Id, piece.Anchor, keep, cuts.IsEmpty ? null : FigureGeometry.Copy(cuts)) { IsOnClothes = onClothes };
        }

        foreach (var piece in text.Where(t => t.Part.Blend != PartBlend.Cut))
        {
            var keep = PersistedClip(piece.Part.Clip, bodySkin, own, clothes, hair);
            var inside = false;
            var area = keep is null ? FigureGeometry.Copy(piece.Area) : ClippedArea(piece.Area, keep, out inside);
            var onClothes = inside && piece.Part.Clip == PartClip.Clothes;
            if (!cuts.IsEmpty)
            {
                var cut = FigureGeometry.Combine(area, cuts, SKPathOp.Difference);
                area.Dispose();
                area = cut;
            }
            if (area.IsEmpty)
            {
                area.Dispose();
                keep?.Dispose();
                continue;
            }
            yield return new TextItem(piece.Runs, piece.Color, piece.Matrix, area, worn.Asset.Id, piece.Anchor, keep, cuts.IsEmpty ? null : FigureGeometry.Copy(cuts)) { IsOnClothes = onClothes };
        }
        cuts.Dispose();
        own.Dispose();
    }

    /// <summary>The character's pattern and texture tiles, by name.</summary>
    private static Func<string, ArtFile?> TileLookup(CharacterDefinition character) =>
        name => character.Wardrobe.Tiles.TryGetValue(name, out var file) ? file : null;

    /// <summary>Where a layer's ink is left out: its seams, where they lie over what's already painted.</summary>
    internal static SKPath? SeamMask(FigureLayer layer, SKPath below)
    {
        if (layer.Seams.Count == 0 || below.IsEmpty)
            return null;
        using var discs = FigureGeometry.Discs(layer.Seams);
        var mask = FigureGeometry.Combine(discs, below, SKPathOp.Intersect);
        if (Within(mask.TightBounds, discs.TightBounds) && layer.Seams.All(s => Agrees(mask, below, s)))
            return mask;
        mask.Dispose();
        return FigureGeometry.RegionIntersect(discs, below);
    }

    /// <summary>
    /// Whether an intersection stays inside what was intersected. Skia can also hand back everything
    /// below, seam or no seam: then the whole of a sleeve lying on its shirt would lose its line.
    /// </summary>
    private static bool Within(SKRect mask, SKRect discs)
    {
        if (mask.IsEmpty)
            return true;
        var slack = 0.02f * Math.Max(discs.Width, discs.Height);
        return mask.Left >= discs.Left - slack && mask.Top >= discs.Top - slack && mask.Right <= discs.Right + slack && mask.Bottom <= discs.Bottom + slack;
    }

    /// <summary>
    /// Whether <paramref name="mask"/> and <paramref name="below"/> cover the same inside
    /// <paramref name="seam"/>, going by points across it. Skia's path ops can silently go
    /// wrong both ways: drop some of what's below when it has fine points (the tufts of an
    /// ear behind the head), which would draw the line the seam is there to hide, or hand
    /// back the whole seam as if everything were under it (a shoulder whose edge the seam
    /// only just crosses), which would leave a gap in the outline beside the body.
    /// </summary>
    private static bool Agrees(SKPath mask, SKPath below, BodyEllipse seam)
    {
        const int steps = 6;
        const double step = 0.15;
        for (var i = -steps; i <= steps; i++)
        {
            for (var j = -steps; j <= steps; j++)
            {
                if (step * step * (i * i + j * j) > 0.95 * 0.95)
                    continue; // outside the seam, or on its edge
                var (x, y) = ((float)(seam.Center.X + step * i * seam.RadiusX), (float)(seam.Center.Y + step * j * seam.RadiusY));
                if (mask.Contains(x, y) != below.Contains(x, y) && !OnEdge(x, y))
                    return false;
            }
        }
        return true;

        // Right on the edge of what's below, rounding alone can put a point on either side.
        bool OnEdge(float x, float y)
        {
            var (dx, dy) = (0.02f * (float)seam.RadiusX, 0.02f * (float)seam.RadiusY);
            var inside = below.Contains(x, y);
            return below.Contains(x - dx, y) != inside || below.Contains(x + dx, y) != inside
                || below.Contains(x, y - dy) != inside || below.Contains(x, y + dy) != inside;
        }
    }

    internal static SKMatrix ToPage(CharacterPlacement placement) =>
        SKMatrix.CreateScale((float)(placement.Mirrored ? -placement.UnitHeightMm : placement.UnitHeightMm), (float)placement.UnitHeightMm)
            .PostConcat(SKMatrix.CreateRotationDegrees((float)placement.Rotation))
            .PostConcat(SKMatrix.CreateTranslation((float)placement.Ground.X, (float)placement.Ground.Y));
}

using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;

namespace Stanley.Rendering;

/// <summary>
/// Draws a face on its own (<see cref="FaceElement"/>, docs/faces-and-limbs.md): what
/// <see cref="FigureRenderer"/> paints on a plain character wearing its features, without the
/// character - so a face element and a character in the same expression always look alike.
/// </summary>
public static class FaceRenderer
{
    // Every stand-in wears its face on the default body, where template units are figure units
    // times 1000 and art lands exactly where it was drawn.
    private static readonly CharacterDefinition Plain = CharacterDefinition.Create("Face");
    private static readonly BodyFigure Body = RegionMapping.Template(ViewAngle.Front);

    // Reading and mapping the art is the expensive part, and a page redraws on every pointer move.
    // Dropped drawings aren't disposed: another thread may still be painting one.
    private const int MaxCached = 256;
    private static readonly Dictionary<string, FigureDrawing> Drawings = new(StringComparer.Ordinal);
    private static readonly Lock Gate = new();

    public static void Draw(SKCanvas canvas, FaceElement face)
    {
        var box = face.Bounds;
        if (box.Width <= 0 || box.Height <= 0)
            return;
        var frame = FaceFrames.Of(face);
        var units = RegionMapping.TemplateUnits;
        canvas.Save();
        canvas.Translate((float)box.MidX, (float)box.MidY);
        canvas.Scale((float)((face.Flipped ? -1 : 1) * box.Width / frame.Width * units), (float)(box.Height / frame.Height * units));
        canvas.Translate((float)(-frame.MidX / units), (float)(-frame.MidY / units));
        // The lines as heavy, against the face, as they're drawn: a big face has bold ones.
        using var ink = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = (float)(ArtItem.TemplateInk / units), IsAntialias = true };
        foreach (var item in Drawing(face).Items)
        {
            if (item.Owner is not null) // everything but the skin
                item.Draw(canvas, ink, between: null);
        }
        canvas.Restore();
    }

    /// <summary>The box around everything the face draws, in template units - what <see cref="FaceFrames"/> has to have room for.</summary>
    internal static Rect2D InkBounds(FaceElement face)
    {
        var units = RegionMapping.TemplateUnits;
        return Rect2D.Union(Drawing(face).Items.Where(i => i.Owner is not null).Select(i => i.Area.TightBounds)
            .Select(b => Rect2D.FromEdges(b.Left * units, b.Top * units, b.Right * units, b.Bottom * units)));
    }

    private static FigureDrawing Drawing(FaceElement face)
    {
        var key = string.Join(';', (face.Features).Select(f => f.Key + "=" + f.Value))
            + "|" + string.Join(';', (face.Expression ?? []).Select(e => e.Key + "=" + e.Value))
            + "|" + string.Join(';', (face.Colors ?? []).Select(c => c.Key + "=" + c.Value.Hex))
            + FormattableString.Invariant($"|{face.EyeSpacing:R}|{face.OneEye}");
        lock (Gate)
        {
            if (Drawings.TryGetValue(key, out var cached))
                return cached;
            if (Drawings.Count >= MaxCached)
                Drawings.Clear();
            return Drawings[key] = FigureRenderer.Build(Plain, Body, Look(face), new PoseData(ViewAngle.Front, [], Expression(face)));
        }
    }

    /// <summary>The face's expression; one eye's is under its side's own name as well (docs/sticker-system.md §21).</summary>
    private static SortedDictionary<string, string> Expression(FaceElement face)
    {
        var expression = new SortedDictionary<string, string>(face.Expression ?? [], StringComparer.Ordinal);
        if (face.OneEye is { } side && expression.TryGetValue(StickerSlots.Eyes, out var eyes))
            expression[StickerSlots.SidedSlot(StickerSlots.Eyes, side)] = eyes;
        return expression;
    }

    private static CharacterLook Look(FaceElement face)
    {
        var worn = new List<WornSticker>();
        var colors = new Dictionary<string, ColorValue>(StringComparer.Ordinal);
        foreach (var slot in FaceElement.Slots.Where(face.Has).OrderBy(StickerSlots.ZOrder))
        {
            var asset = (StickerLibrary.StickerLibrary.Find(slot + "/" + face.Features[slot]) ?? StickerLibrary.StickerLibrary.ForSlot(slot).First()).Preview;
            foreach (var (name, color) in asset.Sticker.Colors)
                colors.TryAdd(name, color);
            var side = slot == StickerSlots.Eyes ? face.OneEye : null;
            if (slot == StickerSlots.Eyes)
            {
                // No distance at all between the pair puts the one that's drawn in the middle.
                var spacing = side is not null ? 0 : face.EyeSpacing;
                asset = asset with { Sticker = asset.Sticker with { Parts = asset.Sticker.Parts.Select(p => p.Art is { } art ? p with { Art = art with { Spacing = spacing } } : p).ToList() } };
            }
            worn.Add(new WornSticker(asset, slot, 0, Side: side));
        }
        foreach (var (name, color) in face.Colors ?? [])
            colors[name] = color;
        // One eye's colour is under its side's own name, as its expression is.
        if (face.OneEye is { } one && colors.TryGetValue(StickerSlots.Eyes, out var eyes))
            colors[StickerSlots.SidedSlot(StickerSlots.Eyes, one)] = eyes;
        return new CharacterLook(worn, colors, new Dictionary<string, Fabric>());
    }
}

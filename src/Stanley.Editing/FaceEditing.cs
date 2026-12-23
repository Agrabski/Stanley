using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Every valid way to change a face on its own (<see cref="FaceElement"/>, docs/faces-and-limbs.md):
/// pure functions. Its expressions are the characters' (<see cref="ExpressionPresets"/>). Changing
/// which features it has, or how far apart its eyes are, changes how much of a face its box
/// holds, so the box follows and every feature stays the size and place it was.
/// </summary>
public static class FaceEditing
{
    public const double MinSizeMm = 1;

    /// <summary>The same range as a character's eyes (the Sticker tab), reaching further: a cupboard is wider than a head.</summary>
    public const double MinEyeSpacing = 0.5;
    public const double MaxEyeSpacing = 5;

    /// <summary>
    /// A face with <paramref name="features"/> (slot -&gt; design) in the middle of <paramref name="panel"/>
    /// (or of the shape it's for), <paramref name="share"/> of its size if it were whole. A lone feature goes where it would be on that face, at the
    /// same size - so eyes and then a mouth, put in one after the other, already fit together.
    /// </summary>
    public static FaceElement Place(Rect2D panel, IReadOnlyDictionary<string, string> features, ElementLayer layer,
        IReadOnlyDictionary<string, string>? expression = null, LimbSide? oneEye = null, double share = 0.36)
    {
        var whole = FaceFrames.Of(new FaceElement(default, layer, default, []));
        var scale = Math.Min(panel.Height / whole.Height, panel.Width / whole.Width) * share;
        var face = new FaceElement(ElementId.New(), layer, default, new SortedDictionary<string, string>(features.ToDictionary(), StringComparer.Ordinal))
        {
            OneEye = features.ContainsKey(StickerSlots.Eyes) ? oneEye : null,
            Expression = expression is { Count: > 0 } ? new SortedDictionary<string, string>(expression.ToDictionary(), StringComparer.Ordinal) : null
        };
        var frame = FaceFrames.Of(face);
        return face with
        {
            Bounds = new Rect2D(panel.MidX + (frame.Left - whole.MidX) * scale, panel.MidY + (frame.Top - whole.MidY) * scale, frame.Width * scale, frame.Height * scale)
        };
    }

    /// <summary>A corner's drag keeps the face's shape; an edge's stretches it - wide eyes for a wide cupboard.</summary>
    public static EditResult<FaceElement> Resize(FaceElement face, Rect2D bounds)
    {
        var old = face.Bounds;
        const double same = 1e-9;
        if (old.Width > 0 && old.Height > 0 && Math.Abs(bounds.Width - old.Width) > same && Math.Abs(bounds.Height - old.Height) > same)
            bounds = PictureEditing.KeepShape(old, bounds);
        return bounds.Width < MinSizeMm || bounds.Height < MinSizeMm
            ? EditResult<FaceElement>.Failure(T("A face must be at least {0}x{0}mm.", MinSizeMm))
            : EditResult<FaceElement>.Success(face with { Bounds = bounds });
    }

    // ---------------------------------------------------------------- expression

    /// <summary>
    /// The slots of <paramref name="face"/> an expression changes, in the mixer's order: the
    /// features it has - and with a mouth a tongue to stick out, with eyes too cheeks to blush.
    /// </summary>
    public static IReadOnlyList<string> ExpressionSlots(FaceElement face) => ExpressionPresets.FaceSlots.Where(slot => slot switch
    {
        StickerSlots.Tongue => face.Has(StickerSlots.Mouth),
        StickerSlots.Cheeks => face.Has(StickerSlots.Mouth) && face.Has(StickerSlots.Eyes),
        _ => face.Has(slot)
    }).ToList();

    public static string VariantOf(FaceElement face, string slot) => face.Expression?.GetValueOrDefault(slot) ?? ExpressionPresets.Neutral;

    /// <summary>The face in <paramref name="preset"/> - as much of it as the features it has can show.</summary>
    public static FaceElement Apply(FaceElement face, ExpressionPresetDefinition preset) =>
        ExpressionSlots(face).Aggregate(face, (f, slot) => SetVariant(f, slot, preset.Variants[slot]));

    public static FaceElement SetVariant(FaceElement face, string slot, string variant)
    {
        var expression = ExpressionPresets.SetVariant(Pose(face), slot, variant).Expression!;
        return VariantOf(face, slot) == variant ? face : face with { Expression = expression.Count == 0 ? null : expression };
    }

    /// <summary>The preset the face's features show, or null for a mix of its own.</summary>
    public static ExpressionPresetDefinition? PresetOf(FaceElement face)
    {
        var slots = ExpressionSlots(face);
        return ExpressionPresets.All.FirstOrDefault(p => slots.All(slot => p.Variants[slot] == VariantOf(face, slot)));
    }

    private static PoseData Pose(FaceElement face) => new(ViewAngle.Front, [], face.Expression ?? []);

    // ---------------------------------------------------------------- features

    /// <summary>Gives the face <paramref name="design"/> for <paramref name="slot"/>, or takes the feature off (null) - all but its last.</summary>
    public static EditResult<FaceElement> SetFeature(FaceElement face, string slot, string? design)
    {
        if (!FaceElement.Slots.Contains(slot))
            return EditResult<FaceElement>.Failure(T("That isn't part of a face."));
        var features = new SortedDictionary<string, string>(face.Features, StringComparer.Ordinal);
        if (design is not null)
            features[slot] = design;
        else
            features.Remove(slot);
        if (features.Count == 0)
            return EditResult<FaceElement>.Failure(T("That's all there is of this face - delete it instead."));
        var changed = face with { Features = features };
        // What's gone keeps no expression, or it would come back with it.
        var shown = ExpressionSlots(changed);
        var expression = new SortedDictionary<string, string>((face.Expression ?? []).Where(e => shown.Contains(e.Key)).ToDictionary(), StringComparer.Ordinal);
        return EditResult<FaceElement>.Success(Reframed(face, changed with
        {
            Expression = expression.Count == 0 ? null : expression,
            OneEye = changed.Has(StickerSlots.Eyes) ? face.OneEye : null,
            EyeSpacing = changed.Has(StickerSlots.Eyes) ? face.EyeSpacing : null
        }));
    }

    public static FaceElement SetEyeSpacing(FaceElement face, double spacing)
    {
        spacing = Math.Round(Math.Clamp(spacing, MinEyeSpacing, MaxEyeSpacing), 2);
        return Reframed(face, face with { EyeSpacing = spacing == 1 ? null : spacing });
    }

    /// <summary>Just one eye, in the middle, or (null) the pair again.</summary>
    public static FaceElement SetOneEye(FaceElement face, LimbSide? eye) => Reframed(face, face with { OneEye = eye });

    public static FaceElement SetColor(FaceElement face, string slot, ColorValue? color)
    {
        var colors = new SortedDictionary<string, ColorValue>(face.Colors ?? [], StringComparer.Ordinal);
        if (color is { } c)
            colors[slot] = c;
        else
            colors.Remove(slot);
        return face with { Colors = colors.Count == 0 ? null : colors };
    }

    public static FaceElement Flip(FaceElement face) => face with { Flipped = !face.Flipped, Rotation = RotatedRect.Normalize(-face.Rotation) };

    /// <summary><paramref name="after"/> in the box its own features need, everything it shares with <paramref name="before"/> staying just where it was.</summary>
    private static FaceElement Reframed(FaceElement before, FaceElement after)
    {
        var (from, to, box) = (FaceFrames.Of(before), FaceFrames.Of(after), before.Bounds);
        var (sx, sy) = (box.Width / from.Width, box.Height / from.Height);
        var across = (to.MidX - from.MidX) * (before.Flipped ? -1 : 1);
        var (width, height) = (to.Width * sx, to.Height * sy);
        var resized = after with { Bounds = new Rect2D(box.MidX + across * sx - width / 2, box.MidY + (to.MidY - from.MidY) * sy - height / 2, width, height) };
        return ElementRotation.KeepAnchored(before, resized);
    }
}

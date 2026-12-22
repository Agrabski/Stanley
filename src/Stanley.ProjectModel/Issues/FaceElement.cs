using System.Text.Json.Serialization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.ProjectModel.Issues;

/// <summary>
/// A face on its own, with no head or skin behind it (docs/faces-and-limbs.md) - or any of its
/// features: a pair of eyes for a cupboard, a mouth. Drawn from the same library art as
/// characters' faces, in the same expressions, stretched into <see cref="Bounds"/> (page
/// millimetres); <see cref="FaceFrames"/> says which part of a face that box holds.
/// </summary>
/// <param name="Features">
/// The face slots it has (<see cref="StickerSlots.Eyes"/>, brows, nose, mouth), each with the name of
/// its design in the sticker library: <c>"eyes": "round"</c>. A design the library hasn't got
/// (a newer version's) is drawn in the slot's usual one, and the name is kept.
/// </param>
public sealed record FaceElement(ElementId Id, ElementLayer Layer, Rect2D Bounds, SortedDictionary<string, string> Features)
    : PanelElement(Id, Layer)
{
    public SortedDictionary<string, string> Features { get; init; } = Features ?? [];

    /// <summary>Face slot -&gt; the variant it shows, as in <see cref="Poses.PoseData.Expression"/>; a slot left out is neutral. Absent when they all are.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<string, string>? Expression { get; init; }

    /// <summary>Colour slot ("eyes", "hair" for the brows, "lips", "skin" for eyelids and the nose) -&gt; its colour; one left out is the art's own.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SortedDictionary<string, ColorValue>? Colors { get; init; }

    /// <summary>How far apart the eyes are, as a multiple of how they're drawn; null = as drawn.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? EyeSpacing { get; init; }

    /// <summary>Just this one of the pair of eyes - the face's own left or right - for a cyclops or a creature with three; null = both.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LimbSide? OneEye { get; init; }

    /// <summary>Drawn mirrored: the wink in the other eye, the smirk to the other side.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Flipped { get; init; }

    public bool Has(string slot) => Features.ContainsKey(slot);

    /// <summary>The features there are to pick, in the order they're listed.</summary>
    public static IReadOnlyList<string> Slots { get; } = [StickerSlots.Eyes, StickerSlots.Brows, StickerSlots.Nose, StickerSlots.Mouth];
}

/// <summary>
/// Which part of a face a <see cref="FaceElement"/>'s box holds, in the stickers' template units
/// (docs/sticker-system.md §6: the head's middle is x 0, the eyes are at y -930). Fixed per
/// feature - big enough for every design in every expression - rather than measured, so changing
/// the expression never moves or resizes anything. A tongue or a blush may reach past it.
/// </summary>
public static class FaceFrames
{
    /// <summary>How far from the middle of the face each eye is, as drawn.</summary>
    public const double EyeOffset = 21;

    private const double EyeHalfWidth = 16.5;

    /// <summary>The box <paramref name="face"/>'s features take up; a whole face's when it has none.</summary>
    public static Rect2D Of(FaceElement face)
    {
        var boxes = FaceElement.Slots.Where(face.Has).Select(slot => OfSlot(slot, face.EyeSpacing ?? 1, face.OneEye)).ToList();
        return Rect2D.Union(boxes.Count > 0 ? boxes : FaceElement.Slots.Select(slot => OfSlot(slot)));
    }

    public static Rect2D OfSlot(string slot, double eyeSpacing = 1, LimbSide? oneEye = null)
    {
        const double eyesTop = -948.5, eyesBottom = -914.5;
        return slot switch
        {
            // One eye goes in the middle, wherever in the pair it was drawn.
            StickerSlots.Eyes when oneEye is not null => Rect2D.FromEdges(-EyeHalfWidth, eyesTop, EyeHalfWidth, eyesBottom),
            StickerSlots.Eyes => Rect2D.FromEdges(-EyeOffset * eyeSpacing - EyeHalfWidth, eyesTop, EyeOffset * eyeSpacing + EyeHalfWidth, eyesBottom),
            StickerSlots.Brows => Rect2D.FromEdges(-35.5, -966, 35.5, -944.5),
            StickerSlots.Nose => Rect2D.FromEdges(-9, -937, 9, -903),
            // All but the widest grin, whose very corners stick out: a box to fit those would be mostly empty round any other mouth.
            _ => Rect2D.FromEdges(-24, -901, 24, -872)
        };
    }
}

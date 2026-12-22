namespace Stanley.ProjectModel.Characters;

/// <summary>
/// What animal ears and tails do with each face (docs/sticker-system.md §26): drooping when
/// it's sad, pricked when it's surprised, laid back when it's angry. It's worked out from the
/// face whenever the figure is drawn rather than stored with it, so an expression picked
/// before the ears were put on moves them too and a character without any keeps its files as
/// they were. A panel that says otherwise has its own <c>PoseData.Expression["ears"]</c> (or
/// <c>["tail"]</c>), which wins.
/// </summary>
public static class AnimalMoods
{
    public const string Neutral = "neutral";
    public const string Up = "up";
    public const string Down = "down";

    /// <summary>Ears laid flat: anger, or fear.</summary>
    public const string Back = "back";

    /// <summary>A tail standing up with its fur on end: anger, or a fright.</summary>
    public const string Puffed = "puffed";

    /// <summary>
    /// The variant ears or a tail in <paramref name="slot"/> show with the face in
    /// <paramref name="expression"/> (slot to variant), or null for any other slot. It goes by
    /// the eyes and brows, so a face mixed part by part moves them as a preset does.
    /// </summary>
    public static string? For(string slot, IReadOnlyDictionary<string, string>? expression)
    {
        if (slot is not (StickerSlots.Ears or StickerSlots.Tail))
            return null;
        string Of(string face) => expression?.GetValueOrDefault(face) ?? Neutral;
        var (eyes, brows) = (Of(StickerSlots.Eyes), Of(StickerSlots.Brows));
        var ears = slot == StickerSlots.Ears;
        if (eyes == "angry" || brows == "angry")
            return ears ? Back : Puffed;
        if (eyes == "wide") // a fright with worried brows, else a surprise
            return brows == "sad" ? (ears ? Back : Down) : (ears ? Up : Puffed);
        if (eyes == "sad" || brows == "sad")
            return Down;
        if (eyes is "happy" or "wink")
            return Up;
        return Neutral;
    }
}

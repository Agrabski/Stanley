using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>Ready-made facial expressions - one click on a placed character.</summary>
public enum ExpressionPreset
{
    Neutral,
    Happy,
    Laughing,
    Sad,
    Angry,
    Surprised,
    Scared,
    Blushing,
    Skeptical,
    Seductive,
    Sinister,
    Wink,
    TongueOut,
    Cheeky,
    Yummy,
    Talking,
    Shouting,
    Asleep
}

/// <summary>
/// An expression: the variant each face slot shows (docs/sticker-system.md §7). A face
/// sticker without that variant shows its neutral one, so a preset works on any face.
/// </summary>
public sealed record ExpressionPresetDefinition(ExpressionPreset Preset, string Name, string Eyes, string Brows, string Mouth, string Cheeks = ExpressionPresets.Neutral, string Tongue = ExpressionPresets.Neutral)
{
    /// <summary>Slot → variant, for the face slots a preset sets. Cheeks and tongue are always among them, so the next expression takes a blush away, or a tongue back in.</summary>
    public IReadOnlyDictionary<string, string> Variants { get; } = new Dictionary<string, string>
    {
        [StickerSlots.Eyes] = Eyes,
        [StickerSlots.Brows] = Brows,
        [StickerSlots.Mouth] = Mouth,
        [StickerSlots.Cheeks] = Cheeks,
        [StickerSlots.Tongue] = Tongue,
    };
}

/// <summary>
/// The expression presets and the standard variant vocabulary they draw on - the same
/// enum-plus-static-lookup shape as <see cref="PosePresets"/>. An expression is stored in
/// <see cref="PoseData.Expression"/> (slot → variant), so it's per panel like the pose.
/// </summary>
public static class ExpressionPresets
{
    public const string Neutral = "neutral";

    /// <summary>
    /// What animal ears and a tail (<see cref="StickerSlots.AnimalParts"/>) are set to when the
    /// pose says nothing about them: they go with the face (<see cref="AnimalMoods"/>). Never
    /// stored - for them, unlike the face, neutral is a choice of its own.
    /// </summary>
    public const string WithTheFace = "auto";

    private static string Unset(string slot) => StickerSlots.AnimalParts.Contains(slot) ? WithTheFace : Neutral;

    /// <summary>The standard variants per face slot: what the library draws, and what presets ask for.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Vocabulary { get; } = new Dictionary<string, IReadOnlyList<string>>
    {
        [StickerSlots.Eyes] = [Neutral, "happy", "sad", "angry", "wide", "closed", "wink", "halfClosed"],
        [StickerSlots.Brows] = [Neutral, "raised", "angry", "sad", "skeptical"],
        [StickerSlots.Mouth] = [Neutral, "smile", "grin", "open", "shout", "frown", "o", "smirk", "doubtful", "sinister"],
        [StickerSlots.Cheeks] = [Neutral, "blush", "deepBlush"],
        [StickerSlots.Tongue] = [Neutral, "out", "long", "left", "right", "up"],
    };

    /// <summary>The face slots an expression sets, in the order a mix of your own lists them.</summary>
    public static IReadOnlyList<string> FaceSlots { get; } = [StickerSlots.Eyes, StickerSlots.Brows, StickerSlots.Mouth, StickerSlots.Tongue, StickerSlots.Cheeks];

    public static IReadOnlyList<ExpressionPresetDefinition> All { get; } =
    [
        new(ExpressionPreset.Neutral, N("Neutral"), Neutral, Neutral, Neutral),
        new(ExpressionPreset.Happy, N("Happy"), "happy", Neutral, "smile"),
        new(ExpressionPreset.Laughing, N("Laughing"), "happy", "raised", "grin"),
        new(ExpressionPreset.Sad, N("Sad"), "sad", "sad", "frown"),
        new(ExpressionPreset.Angry, N("Angry"), "angry", "angry", "frown"),
        new(ExpressionPreset.Surprised, N("Surprised"), "wide", "raised", "o"),
        new(ExpressionPreset.Scared, N("Scared"), "wide", "sad", "open"),
        // Embarrassed, or in love (#154): worried brows over a shy smile, and pink cheeks.
        new(ExpressionPreset.Blushing, N("Blushing"), Neutral, "sad", "smile", "blush"),
        // One brow up over a flat mouth pulled down at a corner: "hmm". Heavy lids and a smirk
        // with that brow read as a come-on rather than doubt (#153) - that's Seductive.
        new(ExpressionPreset.Skeptical, N("Skeptical"), Neutral, "skeptical", "doubtful"),
        new(ExpressionPreset.Seductive, N("Seductive"), "halfClosed", "skeptical", "smirk"),
        // A villain's grin (#152): narrowed eyes under brows pulled down to the middle, over a wide
        // toothy grin whose corners curl up to points. Its own mouth, because no other grin
        // looks wicked - Laughing's and Wink's are friendly, and a smirk is only one-sided.
        new(ExpressionPreset.Sinister, N("Sinister"), "halfClosed", "angry", "sinister"),
        new(ExpressionPreset.Wink, N("Wink"), "wink", "raised", "grin"),
        // The three emoji with a tongue out (#144): plain, winking, and licking its lips.
        new(ExpressionPreset.TongueOut, N("Tongue out"), Neutral, "raised", "open", Tongue: "out"),
        new(ExpressionPreset.Cheeky, N("Cheeky"), "wink", "raised", "grin", Tongue: "long"),
        new(ExpressionPreset.Yummy, N("Yummy"), "happy", Neutral, "smile", Tongue: "right"),
        new(ExpressionPreset.Talking, N("Talking"), Neutral, Neutral, "open"),
        new(ExpressionPreset.Shouting, N("Shouting"), "angry", "angry", "shout"),
        new(ExpressionPreset.Asleep, N("Asleep"), "closed", Neutral, Neutral),
    ];

    public static ExpressionPresetDefinition Get(ExpressionPreset preset) => All.Single(p => p.Preset == preset);

    /// <summary>
    /// <paramref name="pose"/> with the face slots set to <paramref name="preset"/>'s variants;
    /// other slots' variants (a hat tipped) are kept. Neutral leaves the face slots out
    /// altogether, so a neutral pose stores nothing. <paramref name="splitEyes"/> (the
    /// character's eyes are split left/right, docs/sticker-system.md §21) also sets
    /// "eyesLeft"/"eyesRight" to the preset's eyes, so a whole-face preset still sets both.
    /// </summary>
    public static PoseData Apply(PoseData pose, ExpressionPresetDefinition preset, bool splitEyes = false)
    {
        var expression = new SortedDictionary<string, string>(pose.Expression ?? [], StringComparer.Ordinal);
        foreach (var (slot, variant) in preset.Variants)
            SetOrRemove(expression, slot, variant);
        if (splitEyes)
        {
            SetOrRemove(expression, StickerSlots.EyesLeft, preset.Eyes);
            SetOrRemove(expression, StickerSlots.EyesRight, preset.Eyes);
        }
        return pose with { Expression = expression };
    }

    public static CharacterInstance Apply(CharacterInstance instance, ExpressionPresetDefinition preset, bool splitEyes = false) =>
        instance with { Pose = Apply(instance.Pose, preset, splitEyes) };

    private static void SetOrRemove(SortedDictionary<string, string> expression, string slot, string variant)
    {
        if (variant == Neutral)
            expression.Remove(slot);
        else
            expression[slot] = variant;
    }

    /// <summary>The variant <paramref name="slot"/> is set to in <paramref name="pose"/> (a slot left out is neutral, or <see cref="WithTheFace"/> for ears and a tail).</summary>
    public static string VariantOf(PoseData pose, string slot) => pose.Expression?.GetValueOrDefault(slot) ?? Unset(slot);

    /// <summary>
    /// A mix of your own: <paramref name="pose"/> with just <paramref name="slot"/> showing
    /// <paramref name="variant"/> - happy eyes over an open mouth, say. The rest of the face
    /// is kept; neutral (for ears and a tail, <see cref="WithTheFace"/>) leaves the slot out, as a
    /// preset does.
    /// </summary>
    public static PoseData SetVariant(PoseData pose, string slot, string variant)
    {
        var expression = new SortedDictionary<string, string>(pose.Expression ?? [], StringComparer.Ordinal);
        if (variant == Unset(slot))
            expression.Remove(slot);
        else
            expression[slot] = variant;
        return pose with { Expression = expression };
    }

    /// <summary>
    /// A variant's name for people, in the UI's language: "halfClosed" is "Half closed", "myMouth2" "My mouth 2", "o" an "Oh" mouth.
    /// Said of its slot (the catalogue key is <c>eyes::Happy</c>): happy eyes and a happy mouth end differently in Polish.
    /// One that isn't in the vocabulary - a face of the user's own - reads as it's written.
    /// </summary>
    public static string VariantName(string slot, string variant) => Tc(slot, (slot, variant) switch
    {
        (StickerSlots.Eyes, "wide") => "Wide open",
        (StickerSlots.Mouth, "o") => "Oh",
        (StickerSlots.Tongue, Neutral) => "In",
        (_, WithTheFace) => "Auto",
        (StickerSlots.Ears, AnimalMoods.Up) => "Pricked up",
        (StickerSlots.Ears, AnimalMoods.Down) => "Drooping",
        (StickerSlots.Ears, AnimalMoods.Back) => "Laid back",
        _ => Words(variant),
    });

    /// <summary>A camel-case key as words: capitalised, a space before each capital or number.</summary>
    private static string Words(string key)
    {
        var words = new System.Text.StringBuilder();
        for (var i = 0; i < key.Length; i++)
        {
            var c = key[i];
            if (i > 0 && (char.IsUpper(c) || char.IsDigit(c) && !char.IsDigit(key[i - 1])))
                words.Append(' ');
            words.Append(i == 0 ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
        }
        return words.ToString();
    }

    /// <summary>The preset <paramref name="pose"/>'s face matches (a slot left out counts as neutral), or null for a mix of its own.</summary>
    public static ExpressionPresetDefinition? Of(PoseData pose) =>
        All.FirstOrDefault(p => p.Variants.All(v => (pose.Expression?.GetValueOrDefault(v.Key) ?? Neutral) == v.Value));

    /// <summary>
    /// The vocabulary variants a face sticker doesn't draw (it shows neutral instead) - for
    /// the inline "no wink" warning. Empty for a slot outside the vocabulary.
    /// </summary>
    public static IReadOnlyList<string> MissingVariants(Sticker sticker) =>
        Vocabulary.TryGetValue(sticker.Slot, out var wanted) ? wanted.Where(v => !sticker.Variants.Contains(v)).ToList() : [];
}

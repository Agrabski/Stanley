using System.Runtime.CompilerServices;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Serialization;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;

namespace Stanley.Editing;

/// <summary>
/// A sticker on its own, in My Assets (docs/asset-packs.md §10.5): what's kept of one a
/// character wears, and which stickers are the same design. Pure functions, like <see cref="LookEditing"/>.
/// </summary>
public static class KeptStickers
{
    private static readonly StickerId AnyId = StickerId.FromValue("any");
    private static readonly ConditionalWeakTable<StickerAsset, string> Designs = new();

    /// <summary>
    /// <paramref name="asset"/> as <paramref name="character"/> wears it, to keep: in the colours
    /// and generated patterns it has there, which then are what it comes in. A pattern drawn as a
    /// tile stays behind - it's the character's, and kept on its own.
    /// </summary>
    public static StickerAsset ToKeep(CharacterDefinition character, StickerAsset asset, StickerId id, string name)
    {
        var look = CharacterLooks.Resolve(character);
        var sticker = asset.Sticker;
        string Key(string slot) => StickerSlots.ColorKey(sticker.Slot, asset.Id, slot) ?? slot;
        var colors = new SortedDictionary<string, ColorValue>(sticker.Colors.ToDictionary(c => c.Key, c => look.Color(Key(c.Key), c.Value)), StringComparer.Ordinal);
        var fabrics = new SortedDictionary<string, Fabric>(StringComparer.Ordinal);
        foreach (var slot in sticker.Colors.Keys)
        {
            if (look.FabricOf(Key(slot)) is { } fabric)
                fabrics[slot] = fabric;
        }
        return asset with { Sticker = SharedForm.OnItsOwn(sticker with { Id = id, Name = name, Colors = colors, Fabrics = fabrics }) };
    }

    /// <summary>
    /// Whether two stickers are the same design: the same art and cut, wherever it's placed and
    /// whatever it's called and coloured - those are changed on each character without making it another sticker.
    /// </summary>
    public static bool SameDesign(StickerAsset a, StickerAsset b) => a.Sticker.Slot == b.Sticker.Slot && Design(a) == Design(b);

    // Worked out once per sticker: galleries ask on every step of a slider's drag.
    private static string Design(StickerAsset asset) => Designs.GetValue(asset, static a =>
    {
        var bare = a.Sticker with
        {
            Id = AnyId, Name = "", Source = null, Colors = [], Fabrics = null,
            Parts = a.Sticker.Parts.Select(p => p.Art is { } art ? p with { Art = new PartArt(art.Mapping, KeepReadable: art.KeepReadable) } : p).ToList()
        };
        return AssetFingerprint.StickerFingerprint(a with { Sticker = bare });
    });
}

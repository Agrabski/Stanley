using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Storage;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>How a comic's copy of something stands to the one in My Assets (docs/asset-packs.md §7.3) - what its menu, marker and inspector offer.</summary>
public enum KeptState
{
    /// <summary>Not in My Assets: <i>Keep in My Assets</i>.</summary>
    NotKept,

    /// <summary>In My Assets and the same as there: nothing to do.</summary>
    Kept,

    /// <summary>Changed in this comic since; My Assets hasn't moved: <i>Save to My Assets</i>, or leave it changed just here.</summary>
    ChangedHere,

    /// <summary>Changed in My Assets since, not here: <i>Update</i> or <i>Keep as is</i>.</summary>
    ChangedInMyAssets,

    /// <summary>Changed in both: <i>Update</i> would replace this comic's changes.</summary>
    ChangedInBoth,

    /// <summary>My Assets has one with this id that this comic never matched, and it's different. Nothing says which came first, so it's only offered in the menu.</summary>
    Different
}

/// <summary>Where a character is used, for <see cref="AssetSync.Update"/> to keep what's there drawn.</summary>
/// <param name="Looks">The named looks an issue or a panel points at.</param>
/// <param name="Instances">Every place the character stands.</param>
/// <param name="IsComplete">False when part of the comic couldn't be read, so everything has to count as used.</param>
public sealed record CharacterUses(IReadOnlySet<CharacterRevisionId> Looks, IReadOnlyList<CharacterInstance> Instances, bool IsComplete = true)
{
    public static CharacterUses None { get; } = new(new HashSet<CharacterRevisionId>(), []);
}

/// <summary>A comic's copies and My Assets staying in step (docs/asset-packs.md §6.4, docs/my-characters.md §6.3-§6.4). Pure functions.</summary>
public static class AssetSync
{
    /// <summary>The state from what's known about the two copies.</summary>
    /// <param name="same">This comic's copy is what My Assets has.</param>
    /// <param name="linked">This comic recorded which version it last matched.</param>
    /// <param name="changedHere">This comic's copy isn't that version any more.</param>
    /// <param name="changedThere">Nor is My Assets'.</param>
    public static KeptState State(bool same, bool linked, bool changedHere, bool changedThere) =>
        same ? KeptState.Kept
        : !linked ? KeptState.Different
        : !changedThere ? KeptState.ChangedHere
        : changedHere ? KeptState.ChangedInBoth
        : KeptState.ChangedInMyAssets;

    /// <summary>
    /// <paramref name="there"/> - My Assets' version - in place of <paramref name="here"/>, plus
    /// whatever this comic still shows that it lacks: a look an issue or a panel uses, a sticker
    /// one of those looks or a single panel wears, a pattern tile they draw with. Nothing a
    /// panel shows disappears.
    /// </summary>
    public static CharacterDefinition Update(CharacterDefinition here, CharacterDefinition there, CharacterUses uses)
    {
        var instances = uses.Instances.Where(i => i.CharacterId == here.Id).ToList();
        var looks = uses.Looks.Concat(instances.Select(i => i.RevisionOverride).OfType<CharacterRevisionId>()).ToHashSet();
        var keptLooks = here.Revisions.Values.Where(r => !there.Revisions.ContainsKey(r.Id) && (!uses.IsComplete || looks.Contains(r.Id))).ToList();

        var updated = there;
        if (keptLooks.Count > 0)
        {
            var revisions = there.Revisions.ToDictionary(r => r.Key, r => r.Value);
            foreach (var look in keptLooks)
                revisions[look.Id] = look;
            updated = updated with { Revisions = revisions };
        }

        var worn = LookEditing.WornElsewhere(updated, instances).ToHashSet();
        var stickers = here.Wardrobe.Stickers.Values
            .Where(a => updated.Wardrobe.Find(a.Id) is null && (!uses.IsComplete || worn.Contains(a.Id)))
            .ToList();
        if (stickers.Count > 0)
        {
            var all = updated.Wardrobe.Stickers.ToDictionary(s => s.Key, s => s.Value);
            foreach (var sticker in stickers)
                all[sticker.Id] = sticker;
            updated = updated with { Wardrobe = new Wardrobe(all, updated.Wardrobe.Tiles) };
        }

        var inUse = LookEditing.TilesInUse(updated, instances);
        var tiles = here.Wardrobe.Tiles.Where(t => !updated.Wardrobe.Tiles.ContainsKey(t.Key) && (!uses.IsComplete || inUse.Contains(t.Key))).ToList();
        if (tiles.Count > 0)
        {
            var all = updated.Wardrobe.Tiles.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);
            foreach (var (name, tile) in tiles)
                all[name] = tile;
            updated = updated with { Wardrobe = new Wardrobe(updated.Wardrobe.Stickers, all) };
        }
        return updated;
    }

    /// <summary>What differs between two versions of a character, in a few words ("name, colors, clothes") - some of it can't be seen from the front.</summary>
    public static IReadOnlyList<string> Differences(CharacterDefinition a, CharacterDefinition b)
    {
        // Each part is compared as a character with nothing else in it, through the fingerprint both copies already have.
        CharacterDefinition Bare(CharacterDefinition c) => CharacterDefinition.Create("") with
        {
            Id = a.Id,
            ColorSlots = [],
            Body = c.Body
        };
        var parts = new (string Name, Func<CharacterDefinition, CharacterDefinition> Only)[]
        {
            (T("name"), c => Bare(a) with { Name = c.Name }),
            (T("body"), c => Bare(c) with { Skeleton = c.Skeleton, Modules = c.Modules }),
            (T("colors"), c => Bare(a) with { ColorSlots = c.ColorSlots, Fabrics = c.Fabrics }),
            (T("hair, face and clothes"), c => Bare(a) with { Stickers = c.Stickers, StickerVariants = c.StickerVariants, StickerSides = c.StickerSides, Wardrobe = c.Wardrobe }),
            (T("looks"), c => Bare(a) with { Revisions = c.Revisions }),
            (T("saved faces"), c => Bare(a) with { Expressions = c.Expressions })
        };
        return parts.Where(p => AssetFingerprint.CharacterFingerprint(p.Only(a)) != AssetFingerprint.CharacterFingerprint(p.Only(b))).Select(p => p.Name).ToList();
    }
}

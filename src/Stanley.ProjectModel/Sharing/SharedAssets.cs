using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Sharing;

/// <summary>What a <c>.stpack</c> file holds (docs/asset-packs.md §7.4): things from My Assets, and the pack they're in if a pack was shared.</summary>
public sealed record SharedAssets(
    IReadOnlyList<CharacterDefinition> Characters,
    IReadOnlyList<ObjectGroup> Groups,
    IReadOnlyList<ShapeAsset> Shapes,
    AssetPack? Pack = null)
{
    public IReadOnlyList<StickerAsset> Stickers { get; init; } = [];
    public IReadOnlyList<PatternAsset> Patterns { get; init; } = [];
    public IReadOnlyList<BackgroundAsset> Backgrounds { get; init; } = [];
    public IReadOnlyList<Pose> Poses { get; init; } = [];

    public int Count => Members.Count();

    /// <summary>Everything in it, as a pack would list it.</summary>
    public IEnumerable<AssetPackMember> Members =>
    [
        .. Characters.Select(c => new AssetPackMember(AssetKind.Character, c.Id.Value)),
        .. Groups.Select(g => new AssetPackMember(AssetKind.ObjectGroup, g.Id.Value)),
        .. Shapes.Select(s => new AssetPackMember(AssetKind.Shape, s.Id.Value)),
        .. Stickers.Select(s => new AssetPackMember(AssetKind.Sticker, s.Id.Value)),
        .. Patterns.Select(p => new AssetPackMember(AssetKind.Pattern, p.Id.Value)),
        .. Backgrounds.Select(b => new AssetPackMember(AssetKind.Background, b.Id.Value)),
        .. Poses.Select(p => new AssetPackMember(AssetKind.Pose, p.Id.Value))
    ];
}

/// <summary>
/// An asset as it's given away: only what Stanley draws, without what other programs wrote into
/// its art about whoever made it (a camera's GPS position, an SVG editor's export folder).
/// Doing it twice changes nothing more, so comparing two copies this way tells whether they're
/// the same thing even when only one of them has been through a file.
/// </summary>
public static class SharedForm
{
    public static CharacterDefinition Of(CharacterDefinition character) => character with
    {
        MyAssetsVersion = null,
        Wardrobe = new Wardrobe(
            character.Wardrobe.Stickers.ToDictionary(s => s.Key, s => WithCleanArt(s.Value)),
            character.Wardrobe.Tiles.Where(t => ShareFileNames.IsTile(t.Key)).ToDictionary(t => t.Key, t => SharedArt.Clean(t.Value), StringComparer.Ordinal)),
        Revisions = character.Revisions.ToDictionary(r => r.Key, r => r.Value with { CharacterId = character.Id })
    };

    private static StickerAsset WithCleanArt(StickerAsset asset) => asset with
    {
        Files = asset.Files.Where(f => ShareFileNames.IsStickerArt(f.Key)).ToDictionary(f => f.Key, f => SharedArt.Clean(f.Value), StringComparer.Ordinal)
    };

    /// <summary>A sticker on its own is no library copy, and has no character whose drawn pattern it could be in.</summary>
    public static StickerAsset Of(StickerAsset asset) => WithCleanArt(asset) with { Sticker = OnItsOwn(asset.Sticker) };

    public static Sticker OnItsOwn(Sticker sticker) => sticker with
    {
        Source = null,
        Fabrics = sticker.Fabrics?
            .Select(f => (f.Key, Value: new Fabric(f.Value.Pattern is { Tile: null } pattern ? pattern : null, f.Value.Texture is { Tile: null } texture ? texture : null)))
            .Where(f => !f.Value.IsPlain).ToDictionary() is { Count: > 0 } kept ? new SortedDictionary<string, Fabric>(kept, StringComparer.Ordinal) : null
    };

    /// <summary>A cleaned picture gets the name its new content has (<see cref="IssueArt.NameFor"/>), so a name never stands for two different pictures.</summary>
    public static ObjectGroup Of(ObjectGroup group)
    {
        var (names, art) = CleanPictures(group.Children.SelectMany(PanelElements.ArtFileNames), group.ArtFiles);

        PanelElement Renamed(PanelElement element) => element switch
        {
            PictureElement picture => picture with { ArtFileName = names.GetValueOrDefault(picture.ArtFileName, picture.ArtFileName) },
            GroupElement inner => inner with { Children = inner.Children.Select(Renamed).ToList() },
            _ => element
        };
        return group with { MyAssetsVersion = null, Children = group.Children.Select(Renamed).ToList(), ArtFiles = art };
    }

    private static (Dictionary<string, string> Names, Dictionary<string, ArtFile> Art) CleanPictures(IEnumerable<string> used, IReadOnlyDictionary<string, ArtFile> files)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var art = new Dictionary<string, ArtFile>(StringComparer.Ordinal);
        foreach (var name in used.Distinct())
        {
            if (!files.TryGetValue(name, out var file) || !IssueArt.IsValidName(name))
                continue;
            var clean = SharedArt.Clean(file);
            art[names[name] = IssueArt.NameFor(clean, Path.GetExtension(name))] = clean;
        }
        return (names, art);
    }

    public static BackgroundAsset Of(BackgroundAsset asset)
    {
        if (asset.Background is not InlineBackground picture)
            return asset with { ArtFiles = new Dictionary<string, ArtFile>() };
        var (names, art) = CleanPictures([picture.ArtFileName], asset.ArtFiles);
        return asset with { Background = new InlineBackground(names.GetValueOrDefault(picture.ArtFileName, picture.ArtFileName)), ArtFiles = art };
    }

    public static ShapeAsset Of(ShapeAsset shape) => shape with { Shape = shape.Shape with { Source = null, MyAssetsVersion = null } };

    public static PatternAsset Of(PatternAsset pattern) => pattern with { Tile = SharedArt.Clean(pattern.Tile) };

    public static string Fingerprint(CharacterDefinition character) => AssetFingerprint.CharacterFingerprint(Of(character));

    public static string Fingerprint(ObjectGroup group) => AssetFingerprint.ObjectGroupFingerprint(Of(group));

    public static string Fingerprint(StickerAsset asset) => AssetFingerprint.StickerFingerprint(Of(asset));

    public static string Fingerprint(Pose pose) => AssetFingerprint.PoseFingerprint(pose);

    public static string Fingerprint(BackgroundAsset background) => AssetFingerprint.BackgroundFingerprint(Of(background));

    public static string Fingerprint(PatternAsset pattern) => AssetFingerprint.PatternFingerprint(Of(pattern));

    /// <summary>The name counts here, unlike in <see cref="AssetFingerprint.ShapeFingerprint"/>: a shape sent again under a new name isn't the one that's there.</summary>
    public static string Fingerprint(ShapeAsset shape) => AssetFingerprint.ShapeFingerprint(shape) + shape.Name;
}

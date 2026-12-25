using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Sharing;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Something from My Assets or a shared file, of whatever kind: exactly one of these. Drawn small by AssetPreviewBox.</summary>
public sealed record AssetPreview(CharacterDefinition? Character = null, ObjectGroup? Group = null, ShapeAsset? Shape = null, StickerAsset? Sticker = null,
    PatternAsset? Pattern = null, BackgroundAsset? Background = null, Pose? Pose = null)
{
    public bool IsCharacter => Character != null;
    public bool IsGroup => Group != null;
    public bool IsShape => Shape != null;
    public bool IsSticker => Sticker != null;
    public bool IsPattern => Pattern != null;
    public bool IsBackground => Background != null;
    public bool IsPose => Pose != null;

    /// <summary>What a pack holding it lists.</summary>
    public AssetPackMember Member =>
        Character is { } character ? new(AssetKind.Character, character.Id.Value)
        : Shape is { } shape ? new(AssetKind.Shape, shape.Id.Value)
        : Sticker is { } sticker ? new(AssetKind.Sticker, sticker.Id.Value)
        : Pattern is { } pattern ? new(AssetKind.Pattern, pattern.Id.Value)
        : Background is { } background ? new(AssetKind.Background, background.Id.Value)
        : Pose is { } pose ? new(AssetKind.Pose, pose.Id.Value)
        : new(AssetKind.ObjectGroup, Group!.Id.Value);

    public string Name => Character?.Name ?? Shape?.Name ?? Sticker?.Sticker.Name ?? Pattern?.Name ?? Background?.Name ?? Pose?.Name ?? Group!.Name;

    public string KindText => Pattern is { ShadesTheColor: true } ? T("Texture") : TextOf(Member.Kind);

    public static string TextOf(AssetKind kind) => kind switch
    {
        AssetKind.ObjectGroup => T("Object group"),
        AssetKind.Character => T("Character"),
        AssetKind.Shape => T("Shape"),
        AssetKind.Sticker => T("Sticker"),
        AssetKind.Pattern => T("Pattern"),
        AssetKind.Background => T("Background"),
        AssetKind.Pose => T("Pose"),
        _ => kind.ToString()
    };

    /// <summary>The same for two copies of one thing even when only one of them has been through a file.</summary>
    internal string Fingerprint() =>
        Character is { } character ? SharedForm.Fingerprint(character)
        : Shape is { } shape ? SharedForm.Fingerprint(shape)
        : Sticker is { } sticker ? SharedForm.Fingerprint(sticker)
        : Pattern is { } pattern ? SharedForm.Fingerprint(pattern)
        : Background is { } background ? SharedForm.Fingerprint(background)
        : Pose is { } pose ? SharedForm.Fingerprint(pose)
        : SharedForm.Fingerprint(Group!);

    /// <summary>The same thing as another one, called <paramref name="name"/>.</summary>
    internal AssetPreview Another(string name)
    {
        if (Character is { } character)
        {
            var id = CharacterId.New();
            return new(Character: character with { Id = id, Name = name, Revisions = character.Revisions.ToDictionary(r => r.Key, r => r.Value with { CharacterId = id }) });
        }
        if (Shape is { } shape)
            return new(Shape: shape with { Id = ShapeAssetId.New(), Name = name });
        if (Sticker is { } sticker)
            return new(Sticker: sticker with { Sticker = sticker.Sticker with { Id = StickerId.New(), Name = name } });
        if (Pattern is { } pattern)
            return new(Pattern: pattern with { Id = PatternAssetId.New(), Name = name });
        if (Background is { } background)
            return new(Background: background with { Id = BackgroundId.New(), Name = name });
        if (Pose is { } pose)
            return new(Pose: pose with { Id = PoseId.New(), Name = name });
        // What's in a kept group is named after it (ObjectGroupLibrary.FromElement).
        var groupId = ObjectGroupId.New();
        return new(Group: Group! with { Id = groupId, Name = name, Children = ObjectGroupLibrary.WithStableIds(ObjectGroupLibrary.ToElement(Group), groupId.Value).Children });
    }

    /// <summary>Everything in <paramref name="assets"/>: object groups first, then characters, then the simpler kinds, each in the order they're in.</summary>
    public static IEnumerable<AssetPreview> Of(SharedAssets assets) =>
    [
        .. assets.Groups.Select(g => new AssetPreview(Group: g)),
        .. assets.Characters.Select(c => new AssetPreview(Character: c)),
        .. assets.Shapes.Select(s => new AssetPreview(Shape: s)),
        .. assets.Stickers.Select(s => new AssetPreview(Sticker: s)),
        .. assets.Patterns.Select(p => new AssetPreview(Pattern: p)),
        .. assets.Backgrounds.Select(b => new AssetPreview(Background: b)),
        .. assets.Poses.Select(p => new AssetPreview(Pose: p))
    ];

    internal static SharedAssets Gather(IReadOnlyCollection<AssetPreview> things, AssetPack? pack = null)
    {
        List<T> All<T>(Func<AssetPreview, T?> of) where T : class => things.Select(of).OfType<T>().ToList();
        return new SharedAssets(All(t => t.Character), All(t => t.Group), All(t => t.Shape), pack) { Stickers = All(t => t.Sticker), Patterns = All(t => t.Pattern), Backgrounds = All(t => t.Background), Poses = All(t => t.Pose) };
    }

    // ---------------------------------------------------------------- drawing it

    public ModuleShape? Outline => Shape?.Shape;
    
    /// <summary>Made when it's drawn, not before: the CLI and worker threads look at things too, and have no window.</summary>
    public Avalonia.Media.IBrush ShapeFill => field ??= ModuleNames.Brush(CharacterDefinition.DefaultSkin);

    /// <summary>Whom a sticker is shown on: a plain new character, bare but for it.</summary>
    private static readonly CharacterDefinition Mannequin = CharacterDefinition.Create("");

    /// <summary>The same with a face, which a pose may use.</summary>
    private static readonly CharacterDefinition Actor = Stanley.StickerLibrary.StickerLibrary.DefaultFace
        .Aggregate(Mannequin, (character, key) => LookEditing.Wear(character, Stanley.StickerLibrary.StickerLibrary.Find(key)!.Instantiate()));

    /// <summary>A character to draw it with: itself, or for a sticker, the mannequin wearing it, or one to take a pose.</summary>
    public CharacterDefinition? Figure => field ??= Character ?? (Sticker is { } sticker ? LookEditing.Wear(Mannequin, sticker) : IsPose ? Actor : null);

    public bool HasFigure => IsCharacter || IsSticker || IsPose;

    /// <summary>A kept pose as that character takes it.</summary>
    public PoseData? FigurePose => field ??= Pose is { } pose
        ? KeptPoses.Apply(Actor, new CharacterInstance(Actor.Id, new CharacterPlacement(default, 1, Mirrored: false), null, new PoseData(ViewAngle.Front, [], []), null), pose).Pose
        : null;

    /// <summary>Worn on the head: shown close up.</summary>
    public bool Closeup => Sticker is { } sticker && StickerSlots.Get(sticker.Sticker.Slot).Region == BodyRegion.Head;

    /// <summary>What a pattern is shown on: a plain cloth, light enough for a texture's shade to show.</summary>
    public ColorValue Cloth { get; } = ColorValue.FromHex("#9fb4cc");

    public Fabric? Fabric => Pattern is { } pattern ? KeptPatterns.AsFabric(pattern) : null;
    public IReadOnlyDictionary<string, ArtFile>? Tiles => field ??= Pattern is { } pattern ? new Dictionary<string, ArtFile> { [pattern.TileFileName] = pattern.Tile } : null;
}

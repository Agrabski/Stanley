using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;
using Stanley.ProjectModel.Sharing;
using static Stanley.Localization.Loc;

namespace Stanley.ProjectModel.Storage;

/// <summary>
/// One user's My Assets folder (docs/asset-packs.md §7.2): characters, object groups, the
/// simpler kinds (<see cref="AssetStore{TId,T}"/>) and packs, read and written the same way a
/// comic's own folder is - just a different root, so
/// a comic and My Assets share the exact same <see cref="CharacterStore"/>,
/// <see cref="ObjectGroupStore"/> and <see cref="StickerFolder"/> (docs/asset-packs.md §9, "share one implementation").
/// Takes a root directory rather than resolving one itself - the real default path
/// (<c>Documents/Stanley/My Assets/</c>, a <c>STANLEY_DATA_DIR</c> test override) and the
/// settings entry are <c>Stanley.App</c>'s job (<c>AppPaths.MyAssetsDirectory</c>).
/// </summary>
public sealed class MyAssets
{
    public string RootDirectory { get; }

    private readonly CharacterStore _characters;
    private readonly ObjectGroupStore _objectGroups;

    public MyAssets(string rootDirectory)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
        _characters = new CharacterStore(Path.Combine(RootDirectory, ProjectPaths.CharactersDirName));
        _objectGroups = new ObjectGroupStore(Path.Combine(RootDirectory, ProjectPaths.ObjectsDirName));
        Shapes = Files<ShapeAssetId, ShapeAsset>(AssetKind.Shape, ProjectPaths.ShapesDirName, s => s.Id, s => s.Name);
        Stickers = Folders(AssetKind.Sticker, ProjectPaths.StickersDirName, ProjectPaths.StickerFileName, StickerFolder.Read, StickerFolder.Write, s => s.Id, s => s.Sticker.Name);
        Patterns = Folders(AssetKind.Pattern, ProjectPaths.PatternsDirName, ProjectPaths.PatternFileName, PatternFolder.Read, PatternFolder.Write, p => p.Id, p => p.Name);
        Backgrounds = Folders(AssetKind.Background, ProjectPaths.BackgroundsDirName, ProjectPaths.BackgroundFileName, BackgroundFolder.Read, BackgroundFolder.Write, b => b.Id, b => b.Name);
        Poses = Files<PoseId, Pose>(AssetKind.Pose, ProjectPaths.PosesDirName, p => p.Id, p => p.Name);
    }

    private string PacksDir => Path.Combine(RootDirectory, ProjectPaths.PacksDirName);

    /// <summary>Every kept character, sorted by name; a folder that can't be read is left out rather than hiding the rest.</summary>
    public IReadOnlyList<CharacterDefinition> ListCharacters() => _characters.List(skipUnreadable: true);

    public CharacterDefinition LoadCharacter(CharacterId id) => _characters.Load(id);

    public void SaveCharacter(CharacterDefinition character) => _characters.Save(character);

    /// <summary>Removes a character from My Assets (comics that use it keep their own copy) and drops it from every pack that referenced it.</summary>
    public void RemoveCharacter(CharacterId id)
    {
        _characters.Delete(id);
        RemoveMember(AssetKind.Character, id.Value);
    }

    /// <summary>Every kept object group, sorted by name; a folder that can't be read is left out rather than hiding the rest.</summary>
    public IReadOnlyList<ObjectGroup> ListObjectGroups() => _objectGroups.List(skipUnreadable: true);

    public ObjectGroup LoadObjectGroup(ObjectGroupId id) => _objectGroups.Load(id);

    public void SaveObjectGroup(ObjectGroup group) => _objectGroups.Save(group);

    /// <summary>Removes an object group from My Assets and drops it from every pack that referenced it.</summary>
    public void RemoveObjectGroup(ObjectGroupId id)
    {
        _objectGroups.Delete(id);
        RemoveMember(AssetKind.ObjectGroup, id.Value);
    }

    /// <summary>Kept shapes (docs/shape-characters.md §9.3): <c>shapes/</c>, one file each, like a pack.</summary>
    public AssetStore<ShapeAssetId, ShapeAsset> Shapes { get; }

    /// <summary>Kept stickers: <c>stickers/</c>, each a folder like the ones in a character's wardrobe.</summary>
    public AssetStore<StickerId, StickerAsset> Stickers { get; }

    /// <summary>Kept patterns and textures for clothes: <c>patterns/</c>, each a folder with its tile.</summary>
    public AssetStore<PatternAssetId, PatternAsset> Patterns { get; }

    /// <summary>Kept panel backgrounds: <c>backgrounds/</c>, each a folder with its picture if it has one.</summary>
    public AssetStore<BackgroundId, BackgroundAsset> Backgrounds { get; }

    /// <summary>Kept poses: <c>poses/</c>, one file each.</summary>
    public AssetStore<PoseId, Pose> Poses { get; }

    /// <summary>A kind whose assets are a folder each, holding <paramref name="json"/> and art.</summary>
    private AssetStore<TId, T> Folders<TId, T>(AssetKind kind, string dir, string json, Func<string, T> read, Action<string, T> write, Func<T, TId> id, Func<T, string> name)
        where TId : struct, IStrongId<TId> where T : class =>
        new(Path.Combine(RootDirectory, dir), json, read, write, id, name, gone => RemoveMember(kind, gone));

    /// <summary>A kind whose assets are a JSON file each.</summary>
    private AssetStore<TId, T> Files<TId, T>(AssetKind kind, string dir, Func<T, TId> id, Func<T, string> name) where TId : struct, IStrongId<TId> where T : class =>
        new(Path.Combine(RootDirectory, dir), null, ProjectJson.Read<T>, ProjectJson.Write, id, name, gone => RemoveMember(kind, gone));

    /// <summary>Every pack in <c>packs/</c>, sorted by name - there's no index file, matching every other kind. A pack file that can't be read is left out.</summary>
    public IReadOnlyList<AssetPack> ListPacks()
    {
        if (!Directory.Exists(PacksDir))
            return [];

        return Directory.EnumerateFiles(PacksDir, "*." + ProjectPaths.JsonExtension)
            .Select(path => StoreReads.Read(path, ProjectJson.Read<AssetPack>, skipUnreadable: true))
            .OfType<AssetPack>()
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(p => p.Id.Value, StringComparer.Ordinal)
            .ToList();
    }

    public AssetPack LoadPack(AssetPackId id)
    {
        var path = ProjectPaths.FindEntityFile(PacksDir, id, ProjectPaths.JsonExtension)
            ?? throw new FileNotFoundException($"No pack with id '{id.Value}' was found.");
        return ProjectJson.Read<AssetPack>(path);
    }

    /// <summary>Writes a pack with its members sorted (by kind, then id) so adding one is a one-line diff.</summary>
    public void SavePack(AssetPack pack)
    {
        var path = ProjectPaths.ResolveOrCreateEntityFilePath(PacksDir, pack.Id, pack.Name, ProjectPaths.JsonExtension);
        ProjectJson.Write(path, pack with { Members = SortedMembers(pack.Members) });
    }

    /// <summary>Deletes a pack; the assets it listed stay in My Assets. A no-op if it was never saved.</summary>
    public void RemovePack(AssetPackId id)
    {
        if (ProjectPaths.FindEntityFile(PacksDir, id, ProjectPaths.JsonExtension) is { } path)
            File.Delete(path);
    }

    /// <summary>Whether there's something with this id, readable or not.</summary>
    public bool Has(AssetPackMember member) => Existing(member) != null;

    private string? Existing(AssetPackMember member) => member.Kind switch
    {
        AssetKind.Character => ProjectPaths.FindEntityDir(Path.Combine(RootDirectory, ProjectPaths.CharactersDirName), CharacterId.FromValue(member.Id)),
        AssetKind.ObjectGroup => ProjectPaths.FindEntityDir(Path.Combine(RootDirectory, ProjectPaths.ObjectsDirName), ObjectGroupId.FromValue(member.Id)),
        AssetKind.Shape => Shapes.Find(ShapeAssetId.FromValue(member.Id)),
        AssetKind.Sticker => Stickers.Find(StickerId.FromValue(member.Id)),
        AssetKind.Pattern => Patterns.Find(PatternAssetId.FromValue(member.Id)),
        AssetKind.Background => Backgrounds.Find(BackgroundId.FromValue(member.Id)),
        AssetKind.Pose => Poses.Find(PoseId.FromValue(member.Id)),
        _ => null
    };

    /// <summary>
    /// Saves several things and a pack together: all of them, or - if anything goes wrong -
    /// none, with what was there still there. Everything is written to a folder of its own inside
    /// this one first, where a full disk does no harm, and only then moved into place.
    /// </summary>
    /// <param name="replacing">What may take the place of the one with its id. Anything else that turns out to be there already is a failure.</param>
    /// <exception cref="IOException">Nothing was saved. (In the unlikely case that something replaced couldn't be put back, the message says where it is.)</exception>
    public void SaveTogether(SharedAssets assets, IReadOnlySet<AssetPackMember> replacing)
    {
        // The dot keeps it out of what the library watches for changes.
        var work = Path.Combine(RootDirectory, ".adding-" + EntityIdValue.NewToken());
        var before = Path.Combine(work, "before");
        var undo = new Stack<Action>();
        try
        {
            var staged = new MyAssets(Path.Combine(work, "new"));
            Directory.CreateDirectory(before);
            staged.SaveAll(assets);

            void Place(string from, string? existing, bool mayReplace)
            {
                if (existing != null && !mayReplace)
                    throw new IOException(T("\"{0}\" is there already.", Path.GetFileName(existing)));
                var to = existing ?? Path.Combine(RootDirectory, Path.GetRelativePath(staged.RootDirectory, from));
                if (existing != null)
                {
                    var aside = Path.Combine(before, undo.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    Directory.Move(existing, aside); // moves a file just as well
                    undo.Push(() => Directory.Move(aside, existing));
                }
                var kind = Path.GetDirectoryName(to)!;
                if (!Directory.Exists(kind))
                {
                    Directory.CreateDirectory(kind);
                    undo.Push(() => Directory.Delete(kind));
                }
                Directory.Move(from, to);
                undo.Push(() => Directory.Move(to, from));
            }

            foreach (var member in assets.Members)
                Place(staged.Existing(member)!, Existing(member), replacing.Contains(member));
            if (assets.Pack is { } pack)
            {
                staged.SavePack(pack);
                Place(ProjectPaths.FindEntityFile(staged.PacksDir, pack.Id, ProjectPaths.JsonExtension)!,
                    ProjectPaths.FindEntityFile(PacksDir, pack.Id, ProjectPaths.JsonExtension), mayReplace: true);
            }
        }
        catch (Exception e) when (StoreReads.IsUnreadable(e))
        {
            try
            {
                while (undo.TryPop(out var step))
                    step();
            }
            catch (Exception stuck) when (StoreReads.IsUnreadable(stuck))
            {
                throw new IOException(T("{0} What was replaced couldn't be put back: it's in {1}.", e.Message, before), e);
            }
            Discard(work);
            throw;
        }
        Discard(work);
    }

    private void SaveAll(SharedAssets assets)
    {
        foreach (var character in assets.Characters)
            SaveCharacter(character);
        foreach (var group in assets.Groups)
            SaveObjectGroup(group);
        foreach (var shape in assets.Shapes)
            Shapes.Save(shape);
        foreach (var sticker in assets.Stickers)
            Stickers.Save(sticker);
        foreach (var pattern in assets.Patterns)
            Patterns.Save(pattern);
        foreach (var background in assets.Backgrounds)
            Backgrounds.Save(background);
        foreach (var pose in assets.Poses)
            Poses.Save(pose);
    }

    private static void Discard(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left over, but nothing reads it.
        }
    }

    private static IReadOnlyList<AssetPackMember> SortedMembers(IReadOnlyList<AssetPackMember> members) =>
        members.OrderBy(m => m.Kind).ThenBy(m => m.Id, StringComparer.Ordinal).ToList();

    private void RemoveMember(AssetKind kind, string id)
    {
        foreach (var pack in ListPacks())
        {
            if (!pack.Members.Any(m => m.Kind == kind && m.Id == id))
                continue;
            SavePack(pack with { Members = pack.Members.Where(m => m.Kind != kind || m.Id != id).ToList() });
        }
    }
}

using System.Text.Json;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// The user's My Assets folder as the editors see it (docs/asset-packs.md §6): one per
/// user, shared by every comic opened in this window, so keeping something from one comic
/// shows up in every picker and on File › My Assets straight away (<see cref="Changed"/>).
/// Writing happens immediately, not on the comic's next save - My Assets isn't part of any
/// comic, so the comic's undo can't reach it (docs/my-characters.md §4.1).
/// </summary>
public sealed class MyAssetsLibrary
{
    private MyAssets _store;

    private readonly Dictionary<AssetKind, IKeptKind> _simple;

    public MyAssetsLibrary(string rootDirectory)
    {
        _store = new MyAssets(rootDirectory);
        KeptShapes = new(() => _store.Shapes, s => s.Id, s => s.Name, (s, name) => s with { Name = name }, RaiseChanged);
        Stickers = new(() => _store.Stickers, s => s.Id, s => s.Sticker.Name, (s, name) => s with { Sticker = s.Sticker with { Name = name } }, RaiseChanged);
        Patterns = new(() => _store.Patterns, p => p.Id, p => p.Name, (p, name) => p with { Name = name }, RaiseChanged);
        Backgrounds = new(() => _store.Backgrounds, b => b.Id, b => b.Name, (b, name) => b with { Name = name }, RaiseChanged);
        Poses = new(() => _store.Poses, p => p.Id, p => p.Name, (p, name) => p with { Name = name }, RaiseChanged);
        _simple = new()
        {
            [AssetKind.Shape] = KeptShapes,
            [AssetKind.Sticker] = Stickers,
            [AssetKind.Pattern] = Patterns,
            [AssetKind.Background] = Backgrounds,
            [AssetKind.Pose] = Poses
        };
    }

    /// <summary>Kept shapes (docs/shape-characters.md §9.3) - what every comic's shape galleries list under My shapes.</summary>
    public KeptKind<ShapeAssetId, ShapeAsset> KeptShapes { get; }

    /// <summary>Kept stickers, for the galleries of the slot each goes in.</summary>
    public KeptKind<StickerId, StickerAsset> Stickers { get; }

    /// <summary>Kept patterns and textures, for the galleries in a colour's dropdown.</summary>
    public KeptKind<PatternAssetId, PatternAsset> Patterns { get; }

    /// <summary>Kept panel backgrounds, for every Background picker.</summary>
    public KeptKind<BackgroundId, BackgroundAsset> Backgrounds { get; }

    /// <summary>Kept poses, for the pose galleries.</summary>
    public KeptKind<PoseId, Pose> Poses { get; }

    /// <summary>The folder My Assets lives in.</summary>
    public string RootDirectory => _store.RootDirectory;

    /// <summary>Raised after anything is kept, saved, renamed or removed - and when the folder itself moves.</summary>
    public event Action? Changed;

    /// <summary>Points at another folder (File › Options › My Assets); what's in the old one stays there.</summary>
    public void MoveTo(string rootDirectory)
    {
        if (string.Equals(Path.GetFullPath(rootDirectory), RootDirectory, StringComparison.Ordinal))
            return;
        _store = new MyAssets(rootDirectory);
        RaiseChanged();
    }

    // ---------------------------------------------------------------- staying in step

    // What's there now with its fingerprints, read once and kept until something changes: every
    // edit of a comic asks how its copies compare. A folder that's missing or can't be read is
    // simply empty here, so comics behave as if nothing were kept.
    private (Dictionary<CharacterId, KeptCharacter> Characters, List<KeptGroup> Groups, IReadOnlyList<AssetPack> Packs)? _kept;
    private string? _readSignature;

    private (Dictionary<CharacterId, KeptCharacter> Characters, List<KeptGroup> Groups, IReadOnlyList<AssetPack> Packs) KeptNow
    {
        get
        {
            if (_kept is { } kept)
                return kept;
            _readSignature = Signature(RootDirectory); // before reading: a change while it reads is noticed next time
            var characters = Quietly(_store.ListCharacters)
                .DistinctBy(c => c.Id).ToDictionary(c => c.Id, c => new KeptCharacter(c, AssetFingerprint.CharacterFingerprint(c)));
            var groups = Quietly(_store.ListObjectGroups)
                .DistinctBy(g => g.Id).Select(g => new KeptGroup(g, AssetFingerprint.ObjectGroupFingerprint(g))).ToList();
            _kept = (characters, groups, Quietly(_store.ListPacks));
            return _kept.Value;
        }
    }

    internal static IReadOnlyList<T> Quietly<T>(Func<IReadOnlyList<T>> list)
    {
        try
        {
            return list();
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return [];
        }
    }

    /// <summary>The character as My Assets has it now, or null if it doesn't (or can't be read).</summary>
    public KeptCharacter? Kept(CharacterId id) => KeptNow.Characters.GetValueOrDefault(id);

    /// <summary>The object group as My Assets has it now, or null if it doesn't (or can't be read).</summary>
    public KeptGroup? Kept(ObjectGroupId id) => KeptNow.Groups.FirstOrDefault(g => g.Group.Id == id);

    /// <summary>Every kept object group, by name; none if My Assets can't be read.</summary>
    public IReadOnlyList<ObjectGroup> KeptObjectGroups() => KeptNow.Groups.Select(g => g.Group).ToList();

    /// <summary>
    /// Looks whether anything in the folder changed since it was last read - another Stanley
    /// window, a sync, a git pull - and raises <see cref="Changed"/> if so. Only sizes and dates
    /// are looked at, off the UI thread, as the folder may be on a slow or sleeping drive.
    /// </summary>
    public async Task CheckForChangesAsync()
    {
        if (_readSignature is not { } read)
            return; // nobody has read anything yet
        var root = RootDirectory;
        var now = await Task.Run(() => Signature(root));
        if (now != read && read == _readSignature && root == RootDirectory)
            RaiseChanged();
    }

    /// <summary><see cref="CheckForChangesAsync"/> here and now - before writing over something without being asked again.</summary>
    public void CheckForChanges()
    {
        if (_readSignature != null && Signature(RootDirectory) != _readSignature)
            RaiseChanged();
    }

    private static string Signature(string root)
    {
        try
        {
            if (!Directory.Exists(root))
                return "";
            return string.Join('\n', new DirectoryInfo(root).EnumerateFiles("*", SearchOption.AllDirectories)
                .Where(f => !Path.GetRelativePath(root, f.FullName).StartsWith('.')) // a .git folder, say
                .Select(f => $"{f.FullName}|{f.Length}|{f.LastWriteTimeUtc.Ticks}")
                .Order(StringComparer.Ordinal));
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return "?";
        }
    }

    private void RaiseChanged()
    {
        _kept = null;
        _readSignature = null;
        foreach (var kind in _simple.Values)
            kind.Forget();
        if (_batches > 0)
            _changedInBatch = true;
        else
            Changed?.Invoke();
    }

    private int _batches;
    private bool _changedInBatch;

    /// <summary>Several writes as one: <see cref="Changed"/> comes once, after <paramref name="writes"/> is done (or has failed partway).</summary>
    internal void Batch(Action writes)
    {
        _batches++;
        try
        {
            writes();
        }
        finally
        {
            if (--_batches == 0 && _changedInBatch)
            {
                _changedInBatch = false;
                Changed?.Invoke();
            }
        }
    }

    /// <summary>Raised after a comic wrote something here at the user's asking, for the window to say so and offer to take it back.</summary>
    public event Action<MyAssetsWrite>? Written;

    internal void Announce(string text, Action? undo) => Written?.Invoke(new MyAssetsWrite(text, undo));

    /// <summary>
    /// What puts back what a write is about to replace: the copy there now, or nothing if there
    /// was none. Null if there's something there that can't be read, which then can't be put back.
    /// </summary>
    private Action? Restoring<T>(Func<T> load, Action<T> save, Action remove)
    {
        T before;
        try
        {
            before = load();
        }
        catch (DirectoryNotFoundException)
        {
            return () => { remove(); RaiseChanged(); };
        }
        catch (Exception e) when (IsUnreadable(e))
        {
            return null;
        }
        return () => { save(before); RaiseChanged(); };
    }

    /// <summary>Throws what's wrong if the folder can't be read - for whoever should be told, where everything else here takes it as empty.</summary>
    public void CheckReadable()
    {
        if (!Directory.Exists(RootDirectory))
            return;
        _ = Directory.EnumerateFileSystemEntries(RootDirectory).Any();
        _ = Everything();
        _ = _store.ListPacks();
    }

    /// <summary>What reading or writing the folder - or a shared file - throws when it can't be done, as opposed to a mistake in Stanley.</summary>
    public static bool IsUnreadable(Exception e) =>
        e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or FormatException or ArgumentException or NotSupportedException;

    // ---------------------------------------------------------------- characters

    /// <summary>Every kept character, by name. A folder that can't be read is left out; a missing My Assets folder is just empty.</summary>
    public IReadOnlyList<CharacterDefinition> Characters() => _store.ListCharacters();

    /// <summary>
    /// Keeps <paramref name="character"/> in My Assets - or saves it over the copy already
    /// there - and returns it stamped with the fingerprint it now matches
    /// (<see cref="CharacterDefinition.MyAssetsVersion"/>), for the comic to record.
    /// </summary>
    public CharacterDefinition KeepCharacter(CharacterDefinition character) => KeepCharacter(character, out _);

    /// <param name="character">What to keep.</param>
    /// <param name="undo">Puts My Assets back as it was; null if that can't be done.</param>
    public CharacterDefinition KeepCharacter(CharacterDefinition character, out Action? undo)
    {
        undo = Restoring(() => _store.LoadCharacter(character.Id), _store.SaveCharacter, () => _store.RemoveCharacter(character.Id));
        var kept = character with { MyAssetsVersion = AssetFingerprint.CharacterFingerprint(character) };
        _store.SaveCharacter(kept);
        RaiseChanged();
        return kept;
    }

    /// <summary>Takes a character out of My Assets (and out of every pack). Comics that use it keep their own copy.</summary>
    public void RemoveCharacter(CharacterId id)
    {
        _store.RemoveCharacter(id);
        RaiseChanged();
    }

    // ---------------------------------------------------------------- object groups

    /// <summary>Every kept object group, by name. A folder that can't be read is left out.</summary>
    public IReadOnlyList<ObjectGroup> ObjectGroups() => _store.ListObjectGroups();

    /// <summary>The kept object group with <paramref name="id"/>, or null if My Assets doesn't have it (or can't read it).</summary>
    public ObjectGroup? FindObjectGroup(ObjectGroupId id) => ObjectGroups().FirstOrDefault(g => g.Id == id);

    /// <summary>Keeps <paramref name="group"/> in My Assets (or saves over the copy there) and returns it stamped with the fingerprint it now matches.</summary>
    public ObjectGroup KeepObjectGroup(ObjectGroup group) => KeepObjectGroup(group, out _);

    /// <param name="group">What to keep.</param>
    /// <param name="undo">Puts My Assets back as it was; null if that can't be done.</param>
    public ObjectGroup KeepObjectGroup(ObjectGroup group, out Action? undo)
    {
        undo = Restoring(() => _store.LoadObjectGroup(group.Id), _store.SaveObjectGroup, () => _store.RemoveObjectGroup(group.Id));
        var kept = group with { MyAssetsVersion = AssetFingerprint.ObjectGroupFingerprint(group) };
        _store.SaveObjectGroup(kept);
        RaiseChanged();
        return kept;
    }

    /// <summary>Renames a kept object group. Comics that use it keep the name they have until they take the new version.</summary>
    public void RenameObjectGroup(ObjectGroupId id, string name)
    {
        if (FindObjectGroup(id) is not { } group || string.IsNullOrWhiteSpace(name) || group.Name == name.Trim())
            return;
        KeepObjectGroup(group with { Name = name.Trim() });
    }

    /// <summary>Takes an object group out of My Assets (and out of every pack). Comics that use it keep their own copy.</summary>
    public void RemoveObjectGroup(ObjectGroupId id)
    {
        _store.RemoveObjectGroup(id);
        RaiseChanged();
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>Every kept shape, by name.</summary>
    public IReadOnlyList<ShapeAsset> Shapes() => KeptShapes.All();

    /// <summary>The kept shape with <paramref name="id"/>, or null if My Assets doesn't have it (or can't read it).</summary>
    public ShapeAsset? FindShape(ShapeAssetId id) => KeptShapes.Find(id);

    /// <summary>
    /// Keeps <paramref name="outline"/> (in its own proportions, <see cref="ShapeAsset.Shape"/>)
    /// in My Assets as a new shape called <paramref name="name"/>, and returns it - a comic's
    /// copy records <see cref="AssetFingerprint.ShapeFingerprint"/> of it.
    /// </summary>
    public ShapeAsset KeepShape(string name, ModuleShape outline) =>
        KeptShapes.Keep(new ShapeAsset(ShapeAssetId.New(), name.Trim(), outline with { Source = null, MyAssetsVersion = null }), out _);

    /// <summary>Renames a kept shape. Its fingerprint leaves the name out, so the characters that use it don't see a change.</summary>
    public void RenameShape(ShapeAssetId id, string name) => KeptShapes.Rename(id, name);

    public void RemoveShape(ShapeAssetId id) => KeptShapes.Remove(id);

    public string NextShapeName(string name) => KeptShapes.NextName(name);

    // ---------------------------------------------------------------- any kind

    /// <summary>Renames what a tile on File › My Assets shows. A character's name is changed in a comic instead.</summary>
    internal void Rename(AssetPackMember member, string name)
    {
        if (_simple.TryGetValue(member.Kind, out var kind))
            kind.Rename(member.Id, name);
        else if (member.Kind == AssetKind.ObjectGroup)
            RenameObjectGroup(ObjectGroupId.FromValue(member.Id), name);
    }

    internal void Remove(AssetPackMember member)
    {
        if (_simple.TryGetValue(member.Kind, out var kind))
            kind.Remove(member.Id);
        else if (member.Kind == AssetKind.ObjectGroup)
            RemoveObjectGroup(ObjectGroupId.FromValue(member.Id));
        else
            RemoveCharacter(CharacterId.FromValue(member.Id));
    }

    /// <summary>Everything kept, for File › My Assets: object groups, then characters, then the simple kinds, each by name. Throws if My Assets can't be read.</summary>
    public SharedAssets Everything() => new(Characters(), ObjectGroups(), Shapes()) { Stickers = Stickers.All(), Patterns = Patterns.All(), Backgrounds = Backgrounds.All(), Poses = Poses.All() };

    // ---------------------------------------------------------------- shared files

    /// <summary>Whether there's something with this id in the folder, even if it can't be read.</summary>
    internal bool IsTaken(AssetPackMember member) => _store.Has(member);

    /// <summary>What a shared file with <paramref name="members"/> would hold, as they are here now - and the pack, if one is shared; what isn't there (any more) is left out.</summary>
    public SharedAssets ToShare(IEnumerable<AssetPackMember> members, AssetPack? pack = null)
    {
        var wanted = members.Distinct().ToList();
        return new SharedAssets(
            wanted.Where(m => m.Kind == AssetKind.Character).Select(m => Kept(CharacterId.FromValue(m.Id))?.Character).OfType<CharacterDefinition>().ToList(),
            wanted.Where(m => m.Kind == AssetKind.ObjectGroup).Select(m => Kept(ObjectGroupId.FromValue(m.Id))?.Group).OfType<ObjectGroup>().ToList(),
            Wanted(AssetKind.Shape, KeptShapes, ShapeAssetId.FromValue),
            pack)
        {
            Stickers = Wanted(AssetKind.Sticker, Stickers, StickerId.FromValue),
            Patterns = Wanted(AssetKind.Pattern, Patterns, PatternAssetId.FromValue),
            Backgrounds = Wanted(AssetKind.Background, Backgrounds, BackgroundId.FromValue),
            Poses = Wanted(AssetKind.Pose, Poses, PoseId.FromValue)
        };

        List<T> Wanted<TId, T>(AssetKind kind, KeptKind<TId, T> kept, Func<string, TId> id) where TId : struct, IStrongId<TId> where T : class =>
            wanted.Where(m => m.Kind == kind).Select(m => kept.Find(id(m.Id))).OfType<T>().ToList();
    }

    /// <summary>Saves what came from a shared file, and its pack: everything, or - when this throws - nothing (<see cref="MyAssets.SaveTogether"/>).</summary>
    internal void SaveShared(SharedAssets assets, IReadOnlySet<AssetPackMember> replacing)
    {
        try
        {
            _store.SaveTogether(assets with
            {
                Characters = assets.Characters.Select(c => c with { MyAssetsVersion = AssetFingerprint.CharacterFingerprint(c) }).ToList(),
                Groups = assets.Groups.Select(g => g with { MyAssetsVersion = AssetFingerprint.ObjectGroupFingerprint(g) }).ToList()
            }, replacing);
        }
        finally
        {
            RaiseChanged();
        }
    }

    // ---------------------------------------------------------------- packs

    /// <summary>Every pack, by name (docs/asset-packs.md §6.2); none if My Assets can't be read. One may list things that aren't there any more - <see cref="Has"/> tells.</summary>
    public IReadOnlyList<AssetPack> Packs() => KeptNow.Packs;

    /// <summary>Whether what a pack lists is in My Assets now.</summary>
    public bool Has(AssetPackMember member) => member.Kind switch
    {
        AssetKind.Character => KeptNow.Characters.Keys.Any(id => id.Value == member.Id),
        AssetKind.ObjectGroup => KeptNow.Groups.Any(g => g.Group.Id.Value == member.Id),
        _ => _simple.TryGetValue(member.Kind, out var kind) && kind.Has(member.Id)
    };

    /// <summary>Makes a pack called <paramref name="name"/> (or that and a number, if one is called that already) of <paramref name="members"/>.</summary>
    /// <param name="undo">Takes the pack away again, leaving what's in it.</param>
    public AssetPack NewPack(string name, IEnumerable<AssetPackMember> members, out Action undo)
    {
        var pack = new AssetPack(AssetPackId.New(), NextPackName(name.Trim()), members.Distinct().ToList());
        _store.SavePack(pack);
        RaiseChanged();
        undo = () => RemovePack(pack.Id);
        return pack;
    }

    /// <summary>Puts <paramref name="members"/> in a pack too. Returns what takes just those out again; null if they all were in it already, or the pack is gone.</summary>
    public Action? AddToPack(AssetPackId id, IEnumerable<AssetPackMember> members)
    {
        var added = new List<AssetPackMember>();
        EditPack(id, pack =>
        {
            added.AddRange(members.Distinct().Except(pack.Members));
            return pack with { Members = [.. pack.Members, .. added] };
        });
        return added.Count == 0 ? null : () => TakeOutOfPack(id, added);
    }

    /// <summary>Takes <paramref name="members"/> out of a pack; they stay in My Assets. Returns what puts them back; null if none was in it.</summary>
    public Action? TakeOutOfPack(AssetPackId id, IEnumerable<AssetPackMember> members)
    {
        var gone = new List<AssetPackMember>();
        EditPack(id, pack =>
        {
            gone.AddRange(pack.Members.Intersect(members));
            return pack with { Members = pack.Members.Except(gone).ToList() };
        });
        return gone.Count == 0 ? null : () => AddToPack(id, gone);
    }

    public void RenamePack(AssetPackId id, string name)
    {
        if (!string.IsNullOrWhiteSpace(name))
            EditPack(id, pack => pack with { Name = name.Trim() });
    }

    /// <summary>Deletes a pack. What's in it stays in My Assets, and in its other packs.</summary>
    public void RemovePack(AssetPackId id)
    {
        _store.RemovePack(id);
        RaiseChanged();
    }

    /// <summary>"New pack", "New pack 2"... - <paramref name="name"/>, or the first number after it that no pack has yet.</summary>
    public string NextPackName(string name)
    {
        var taken = Packs().Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        var next = name;
        for (var n = 2; taken.Contains(next); n++)
            next = $"{name} {n}";
        return next;
    }

    // From what's in the file now, not what was read earlier: another window may have added to it since.
    private void EditPack(AssetPackId id, Func<AssetPack, AssetPack> edit)
    {
        AssetPack before;
        try
        {
            before = _store.LoadPack(id);
        }
        catch (FileNotFoundException)
        {
            RaiseChanged(); // deleted elsewhere: the lists catch up, and there's nothing to edit
            return;
        }
        var after = edit(before);
        if (after.Name == before.Name && after.Members.Count == before.Members.Count)
            return;
        _store.SavePack(after);
        RaiseChanged();
    }

    /// <summary>"Group 1", "Group 2"... - the first name neither My Assets nor <paramref name="alsoTaken"/> uses yet.</summary>
    public string NextObjectGroupName(IEnumerable<string>? alsoTaken = null)
    {
        var taken = ObjectGroups().Select(g => g.Name).Concat(alsoTaken ?? []).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        for (var n = 1; ; n++)
        {
            var name = T("Group {0}", n);
            if (!taken.Contains(name))
                return name;
        }
    }
}

/// <summary>Something just written to My Assets.</summary>
/// <param name="Undo">Takes it back - in My Assets and in what the comic recorded about it; null if that can't be done. Throws what file writing throws.</param>
public sealed record MyAssetsWrite(string Text, Action? Undo);

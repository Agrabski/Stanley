using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;

namespace Stanley.Editors;

/// <summary>How something in a shared file stands to My Assets.</summary>
public enum SharedItemState
{
    New,

    /// <summary>My Assets has just this: there's nothing to do, or to ask.</summary>
    Same,

    /// <summary>My Assets has another version of it.</summary>
    Different
}

public enum SharedItemChoice
{
    Skip,
    Add,
    Replace,
    KeepBoth
}

/// <summary>Something from My Assets or a shared file, to draw small: exactly one of the three.</summary>
public sealed record AssetPreview(CharacterDefinition? Character = null, ObjectGroup? Group = null, ShapeAsset? Shape = null)
{
    public bool IsCharacter => Character != null;
    public bool IsGroup => Group != null;
    public bool IsShape => Shape != null;
    public ModuleShape? Outline => Shape?.Shape;
    public Avalonia.Media.IBrush ShapeFill { get; } = ModuleNames.Brush(CharacterDefinition.DefaultSkin);
}

/// <summary>One thing in a shared file, beside the one My Assets has if it has another version, and what's to be done with it.</summary>
public sealed partial class SharedItem : ObservableObject
{
    private readonly Action _changed;

    internal SharedItem(AssetPackMember member, string name, AssetPreview incoming, AssetPreview? kept, SharedItemState state, string detail, Action changed)
    {
        (Member, Name, Incoming, Kept, State, Detail, _changed) = (member, name, incoming, kept, state, detail, changed);
        // Keeping both loses nothing either way, whoever just clicks on.
        Choice = state switch
        {
            SharedItemState.New => SharedItemChoice.Add,
            SharedItemState.Different => SharedItemChoice.KeepBoth,
            _ => SharedItemChoice.Skip
        };
    }

    public AssetPackMember Member { get; }
    public string Name { get; }
    public AssetPreview Incoming { get; }

    /// <summary>My Assets' version; null if it has none, or one that can't be read.</summary>
    public AssetPreview? Kept { get; }

    public SharedItemState State { get; }

    /// <summary>What's different, in a few words; empty when a look says it all.</summary>
    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    public string KindText => Member.Kind switch
    {
        AssetKind.Character => "Character",
        AssetKind.Shape => "Shape",
        _ => "Object group"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdded), nameof(IsReplace), nameof(IsKeepBoth), nameof(IsSkip))]
    public partial SharedItemChoice Choice { get; set; }

    partial void OnChoiceChanged(SharedItemChoice value) => _changed?.Invoke();

    /// <summary>A new thing's tick.</summary>
    public bool IsAdded
    {
        get => Choice == SharedItemChoice.Add;
        set => Choice = value ? SharedItemChoice.Add : SharedItemChoice.Skip;
    }

    public bool IsReplace { get => Choice == SharedItemChoice.Replace; set { if (value) Choice = SharedItemChoice.Replace; } }
    public bool IsKeepBoth { get => Choice == SharedItemChoice.KeepBoth; set { if (value) Choice = SharedItemChoice.KeepBoth; } }
    public bool IsSkip { get => Choice == SharedItemChoice.Skip; set { if (value) Choice = SharedItemChoice.Skip; } }
}

/// <summary>What <see cref="AssetImport.Add"/> put in My Assets.</summary>
/// <param name="Name">The pack's name, the one thing's, or "3 things".</param>
/// <param name="Members">Where each thing from the file is now - under a new id if both were kept - leaving out what was skipped.</param>
public sealed record AddedAssets(string Name, int Count, IReadOnlyList<AssetPackMember> Members, AssetPackId? Pack);

/// <summary>
/// An opened <c>.stpack</c> file before anything of it is kept (docs/asset-packs.md §10.3,
/// AssetImportView.axaml): what's in it, and a question for each thing My Assets has another
/// version of. Nothing is written until <see cref="Add"/>, which writes all of it or nothing.
/// </summary>
public sealed class AssetImport : ObservableObject
{
    private readonly MyAssetsLibrary _library;
    private readonly SharedAssets _assets;
    private IReadOnlyList<SharedItem> _items = [];

    public AssetImport(MyAssetsLibrary library, SharedAssets assets, string fileName)
    {
        (_library, _assets, FileName) = (library, assets, fileName);
        Compare();
    }

    public string FileName { get; }

    public string Title => _assets.Pack?.Name ?? (_items.Count == 1 ? _items[0].Name : Path.GetFileNameWithoutExtension(FileName));

    public IReadOnlyList<SharedItem> Items => _items;

    /// <summary>The ones there's a question about.</summary>
    public IReadOnlyList<SharedItem> Different => _items.Where(i => i.State == SharedItemState.Different).ToList();
    public IReadOnlyList<SharedItem> New => _items.Where(i => i.State == SharedItemState.New).ToList();
    public IReadOnlyList<SharedItem> Same => _items.Where(i => i.State == SharedItemState.Same).ToList();
    public bool HasDifferent => Different.Count > 0;
    public bool HasNew => New.Count > 0;
    public bool HasSame => Same.Count > 0;

    public string SourceText => IsNothingNew ? $"From {FileName}." : $"From {FileName}. Nothing is added until you say so.";

    /// <summary>About the pack, if it has one.</summary>
    public string PackText => _assets.Pack is null || IsNothingNew ? ""
        : ExistingPack is { } mine ? $"You have this pack already{(mine.Name == _assets.Pack.Name ? "" : $", as {mine.Name}")}. What you add goes in it too; nothing is taken out."
        : "A pack - it's kept together in My Assets, to add to a comic in one go.";

    public bool HasPackText => PackText.Length > 0;

    /// <summary>There's nothing in it that isn't in My Assets already.</summary>
    public bool IsNothingNew => _items.All(i => i.State == SharedItemState.Same) && !PackChanges;

    private AssetPack? ExistingPack => _assets.Pack is { } pack ? _library.Packs().FirstOrDefault(p => p.Id == pack.Id) : null;

    private int Count => _items.Count(i => i.Choice != SharedItemChoice.Skip);

    private bool PackChanges
    {
        get
        {
            if (_assets.Pack is not { } pack)
                return false;
            var mine = ExistingPack;
            return _items.Any(i => pack.Members.Contains(i.Member) && Ends(i) && (mine is null || i.Choice == SharedItemChoice.KeepBoth || !mine.Members.Contains(i.Member)));
        }
    }

    /// <summary>Whether it - or the one that's there - is in My Assets once this is done.</summary>
    private static bool Ends(SharedItem item) => item.State != SharedItemState.New || item.Choice == SharedItemChoice.Add;

    public bool CanAdd => Count > 0 || PackChanges;

    public string AddText => Count > 0 ? $"Add {Count} to My Assets" : PackChanges ? "Add the pack to My Assets" : "Add to My Assets";

    /// <summary>What went wrong adding it; null when nothing did.</summary>
    public string? Problem
    {
        get;
        private set => SetProperty(ref field, value);
    }

    private void Compare()
    {
        SharedItem Item(AssetPackMember member, string name, AssetPreview incoming, AssetPreview? kept, bool same, Func<string>? detail = null)
        {
            var state = kept is null && !_library.IsTaken(member) ? SharedItemState.New : same ? SharedItemState.Same : SharedItemState.Different;
            var words = state != SharedItemState.Different ? "" : kept is null ? "The one in My Assets can't be read" : detail?.Invoke() ?? "";
            return new SharedItem(member, name, incoming, kept, state, words, NotifyChoices);
        }

        var mine = _library.ToShare(_assets.Members); // what My Assets has of the same
        _items =
        [
            .. _assets.Groups.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).Select(g =>
            {
                var kept = mine.Groups.FirstOrDefault(m => m.Id == g.Id);
                return Item(new(AssetKind.ObjectGroup, g.Id.Value), g.Name, new(Group: g), kept is null ? null : new(Group: kept),
                    kept != null && SharedForm.Fingerprint(kept) == SharedForm.Fingerprint(g), () => Renamed(kept!.Name, g.Name));
            }),
            .. _assets.Characters.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(c =>
            {
                var kept = mine.Characters.FirstOrDefault(m => m.Id == c.Id);
                return Item(new(AssetKind.Character, c.Id.Value), c.Name, new(Character: c), kept is null ? null : new(Character: kept),
                    kept != null && SharedForm.Fingerprint(kept) == SharedForm.Fingerprint(c),
                    () => AssetSync.Differences(SharedForm.Of(kept!), SharedForm.Of(c)) is { Count: > 0 } parts ? $"Different: {string.Join(", ", parts)}" : "");
            }),
            .. _assets.Shapes.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase).Select(s =>
            {
                var kept = mine.Shapes.FirstOrDefault(m => m.Id == s.Id);
                return Item(new(AssetKind.Shape, s.Id.Value), s.Name, new(Shape: s), kept is null ? null : new(Shape: kept),
                    kept != null && SharedForm.Fingerprint(kept) == SharedForm.Fingerprint(s), () => Renamed(kept!.Name, s.Name));
            })
        ];
        OnPropertyChanged(string.Empty);
    }

    private static string Renamed(string mine, string theirs) => mine == theirs ? "" : $"Yours is called {mine}";

    private void NotifyChoices()
    {
        OnPropertyChanged(nameof(CanAdd));
        OnPropertyChanged(nameof(AddText));
    }

    /// <summary>
    /// Does what was chosen. Null - with <see cref="Problem"/> saying why - if it couldn't be
    /// done, or if My Assets has changed since the questions were asked, which are then asked again:
    /// nothing is replaced that wasn't shown.
    /// </summary>
    public AddedAssets? Add()
    {
        Problem = null;
        var asked = _items;
        _library.CheckForChanges();
        Compare();
        if (!_items.Select(Shown).SequenceEqual(asked.Select(Shown)))
        {
            Problem = "My Assets has changed since you opened this file. Have another look, then add it again.";
            return null;
        }
        foreach (var (item, before) in _items.Zip(asked))
            item.Choice = before.Choice;

        var now = new Dictionary<AssetPackMember, AssetPackMember>();
        HashSet<string> characterNames, groupNames, shapeNames;
        try
        {
            characterNames = Names(_library.Characters().Select(c => c.Name), _assets.Characters.Select(c => c.Name));
            groupNames = Names(_library.ObjectGroups().Select(g => g.Name), _assets.Groups.Select(g => g.Name));
            shapeNames = Names(_library.Shapes().Select(s => s.Name), _assets.Shapes.Select(s => s.Name));
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Problem = $"Couldn't read My Assets, so nothing was added: {e.Message}";
            return null;
        }
        var (characters, groups, shapes) = (new List<CharacterDefinition>(), new List<ObjectGroup>(), new List<ShapeAsset>());
        foreach (var item in _items)
        {
            if (Ends(item))
                now[item.Member] = item.Member;
            if (item.Choice == SharedItemChoice.Skip)
                continue;
            var both = item.Choice == SharedItemChoice.KeepBoth;
            if (item.Incoming.Character is { } character)
            {
                characters.Add(both ? Another(character, Free(character.Name, characterNames)) : character);
                now[item.Member] = new AssetPackMember(AssetKind.Character, characters[^1].Id.Value);
            }
            else if (item.Incoming.Group is { } group)
            {
                groups.Add(both ? Another(group, Free(group.Name, groupNames)) : group);
                now[item.Member] = new AssetPackMember(AssetKind.ObjectGroup, groups[^1].Id.Value);
            }
            else if (item.Incoming.Shape is { } shape)
            {
                shapes.Add(both ? shape with { Id = ShapeAssetId.New(), Name = Free(shape.Name, shapeNames) } : shape);
                now[item.Member] = new AssetPackMember(AssetKind.Shape, shapes[^1].Id.Value);
            }
        }

        AssetPack? pack = null;
        if (_assets.Pack is { } shared && PackChanges)
        {
            var members = shared.Members.Where(now.ContainsKey).Select(m => now[m]).ToList();
            pack = ExistingPack is { } mine
                ? mine with { Members = mine.Members.Union(members).ToList() }
                : shared with { Name = _library.NextPackName(shared.Name), Members = members };
        }
        try
        {
            _library.SaveShared(new SharedAssets(characters, groups, shapes, pack), _items.Where(i => i.Choice == SharedItemChoice.Replace).Select(i => i.Member).ToHashSet());
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Problem = $"Couldn't write to My Assets, so nothing was added: {e.Message}";
            return null;
        }
        var count = characters.Count + groups.Count + shapes.Count;
        var name = pack?.Name ?? ExistingPack?.Name ?? (count == 1 ? characters.Select(c => c.Name).Concat(groups.Select(g => g.Name)).Concat(shapes.Select(s => s.Name)).First() : $"{count} things");
        return new AddedAssets(name, count, _items.Where(i => now.ContainsKey(i.Member)).Select(i => now[i.Member]).ToList(), pack?.Id ?? ExistingPack?.Id);

        // The version the question showed: the kept one's fingerprint, not just whether there is one.
        static (AssetPackMember, SharedItemState, string?) Shown(SharedItem item) => (item.Member, item.State,
            item.Kept is not { } kept ? null
            : kept.Character is { } character ? SharedForm.Fingerprint(character)
            : kept.Group is { } group ? SharedForm.Fingerprint(group)
            : SharedForm.Fingerprint(kept.Shape!));
    }

    private static HashSet<string> Names(IEnumerable<string> kept, IEnumerable<string> incoming) => kept.Concat(incoming).ToHashSet(StringComparer.CurrentCultureIgnoreCase);

    private static CharacterDefinition Another(CharacterDefinition character, string name)
    {
        var id = CharacterId.New();
        return character with { Id = id, Name = name, Revisions = character.Revisions.ToDictionary(r => r.Key, r => r.Value with { CharacterId = id }) };
    }

    // What's in a kept group is named after it (ObjectGroupLibrary.FromElement).
    private static ObjectGroup Another(ObjectGroup group, string name)
    {
        var id = ObjectGroupId.New();
        return group with { Id = id, Name = name, Children = ObjectGroupLibrary.WithStableIds(ObjectGroupLibrary.ToElement(group), id.Value).Children };
    }

    /// <summary>"Alice (2)", "Alice (3)"... - the first that's free, which it then isn't any more.</summary>
    private static string Free(string name, HashSet<string> taken)
    {
        for (var n = 2; ; n++)
        {
            if (taken.Add($"{name} ({n})"))
                return $"{name} ({n})";
        }
    }
}

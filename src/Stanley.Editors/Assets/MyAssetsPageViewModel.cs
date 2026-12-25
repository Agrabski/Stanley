using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Which kinds File › My Assets shows - the chips above the grid (docs/asset-packs.md §6.2). They narrow what's shown, nothing else.</summary>
public enum MyAssetsFilter
{
    All,
    ObjectGroups,
    Characters,
    Shapes,
    Stickers,
    Patterns,
    Backgrounds,
    Poses
}

/// <summary>One tile on File › My Assets: something kept, of any kind.</summary>
public sealed partial class MyAssetTile : ObservableObject
{
    private readonly Action<MyAssetTile, string>? _rename;

    /// <param name="asset">What's kept.</param>
    /// <param name="rename">Null if it can't be renamed here.</param>
    public MyAssetTile(AssetPreview asset, Action<MyAssetTile, string>? rename) => (Asset, _rename) = (asset, rename);

    /// <summary>What's kept, as its picture shows it.</summary>
    public AssetPreview Asset { get; }

    public AssetKind Kind => Member.Kind;

    /// <summary>The asset's id token, unique within its kind.</summary>
    public string Id => Member.Id;

    /// <summary>What a pack holding it lists.</summary>
    public AssetPackMember Member => Asset.Member;

    /// <summary>Picked, to put in a pack with the other picked ones - whichever chip shows them.</summary>
    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    /// <summary>Told when <see cref="IsSelected"/> changes; set by the page once the tile is as it should be.</summary>
    internal Action<MyAssetTile>? SelectionChanged { get; set; }

    partial void OnIsSelectedChanged(bool value) => SelectionChanged?.Invoke(this);

    public CharacterDefinition? Character => Asset.Character;
    public ObjectGroup? ObjectGroup => Asset.Group;
    public ShapeAsset? Shape => Asset.Shape;

    public bool IsCharacter => Asset.IsCharacter;
    public bool IsObjectGroup => Asset.IsGroup;
    public bool IsShape => Asset.IsShape;

    /// <summary>A kept shape's outline, in its own proportions.</summary>
    public ModuleShape? ShapeOutline => Asset.Outline;

    public string KindText => Asset.KindText;

    /// <summary>Everything but a character is renamed here - a character's name is changed in a comic, then saved to My Assets.</summary>
    public bool CanRename => _rename != null;

    /// <summary>The name shown; setting it (from the rename box) renames the asset in My Assets.</summary>
    public string Name
    {
        get => Asset.Name;
        set
        {
            IsEditingName = false;
            if (string.IsNullOrWhiteSpace(value) || value.Trim() == Name)
                return;
            _rename?.Invoke(this, value.Trim());
        }
    }

    public bool IsNotEditingName => !IsEditingName;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotEditingName))]
    public partial bool IsEditingName { get; set; }
}

/// <summary>A pack's chip on File › My Assets: a click shows just what's in it, and tiles can be dropped on it.</summary>
public sealed class MyAssetPack(MyAssetsPageViewModel page, AssetPack pack, int count) : ObservableObject
{
    public AssetPack Pack { get; } = pack;
    public AssetPackId Id => Pack.Id;
    public string Name => Pack.Name;

    /// <summary>How many of the things it lists are in My Assets.</summary>
    public int Count { get; } = count;

    public string Text => $"{Name} ({Count})";

    public bool IsOpen
    {
        get => page.OpenPack == this;
        set
        {
            if (value)
                page.Show(this);
        }
    }

    internal void NotifyIsOpen() => OnPropertyChanged(nameof(IsOpen));
}

/// <summary>
/// File › My Assets (docs/asset-packs.md §6.2, §9): everything kept, in one grid, with kind
/// chips above it, and where packs are made and sorted: click things to pick them (a pick
/// stays while other chips are looked at), then New pack… or Add to pack, or drag them onto a
/// pack's chip. Everything but a character is renamed here too; keeping happens where the
/// thing is (a group's or a character's right-click menu, a sticker's own settings), and adding from the pickers.
/// Removing asks first, in a bar rather than a dialog, and never touches a comic: each keeps
/// its own copy. Deleting a pack asks the same way, and never touches what's in it.
/// </summary>
public sealed partial class MyAssetsPageViewModel : ObservableObject
{
    private readonly MyAssetsLibrary _library;
    private IReadOnlyList<MyAssetTile> _all = [];

    public MyAssetsPageViewModel(MyAssetsLibrary library)
    {
        _library = library;
        _library.Changed += Refresh;
        RemoveCommand = new RelayCommand<MyAssetTile?>(tile => PendingRemoval = tile, tile => tile != null);
        ConfirmRemoveCommand = new RelayCommand(ConfirmRemove, () => HasPendingRemoval);
        CancelRemoveCommand = new RelayCommand(() => (PendingRemoval, PendingPackDeletion) = (null, null));
        RenameCommand = new RelayCommand<MyAssetTile?>(tile =>
        {
            if (tile is { CanRename: true })
                tile.IsEditingName = true;
        }, tile => tile is { CanRename: true });
        ClearSelectionCommand = new RelayCommand(ClearSelection);
        NewPackCommand = new RelayCommand(StartNewPack, () => HasSelection);
        MakePackCommand = new RelayCommand(MakePack, () => !string.IsNullOrWhiteSpace(NewPackName));
        CancelNewPackCommand = new RelayCommand(() => IsNamingPack = false);
        TakeOutOfPackCommand = new RelayCommand(() =>
        {
            if (OpenPack is { } open)
                TakeOut(open.Pack, SelectedMembers);
        }, () => OpenPack is { } open && SelectedMembers.Any(open.Pack.Members.Contains));
        RenamePackCommand = new RelayCommand<MyAssetPack?>(pack =>
        {
            if (pack != null)
                Show(pack);
            IsEditingPackName = OpenPack != null;
        });
        DeletePackCommand = new RelayCommand<MyAssetPack?>(pack => PendingPackDeletion = pack ?? OpenPack);
        InitializeSharing();
        Refresh();
    }

    /// <summary>Where My Assets lives on disk - shown on the page, for people who look after their own files.</summary>
    public string FolderText => _library.RootDirectory;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAll), nameof(IsObjectGroups), nameof(IsCharacters), nameof(IsShapes), nameof(IsStickers), nameof(IsPatterns), nameof(IsBackgrounds), nameof(IsPoses))]
    public partial MyAssetsFilter Filter { get; set; }

    public bool IsAll { get => IsShowing(MyAssetsFilter.All); set { if (value) Show(MyAssetsFilter.All); } }
    public bool IsObjectGroups { get => IsShowing(MyAssetsFilter.ObjectGroups); set { if (value) Show(MyAssetsFilter.ObjectGroups); } }
    public bool IsCharacters { get => IsShowing(MyAssetsFilter.Characters); set { if (value) Show(MyAssetsFilter.Characters); } }
    public bool IsShapes { get => IsShowing(MyAssetsFilter.Shapes); set { if (value) Show(MyAssetsFilter.Shapes); } }

    public bool IsPatterns { get => IsShowing(MyAssetsFilter.Patterns); set { if (value) Show(MyAssetsFilter.Patterns); } }
    public bool IsBackgrounds { get => IsShowing(MyAssetsFilter.Backgrounds); set { if (value) Show(MyAssetsFilter.Backgrounds); } }
    public bool IsPoses { get => IsShowing(MyAssetsFilter.Poses); set { if (value) Show(MyAssetsFilter.Poses); } }
    public bool IsStickers { get => IsShowing(MyAssetsFilter.Stickers); set { if (value) Show(MyAssetsFilter.Stickers); } }

    private bool IsShowing(MyAssetsFilter filter) => OpenPack is null && Filter == filter;

    private void Show(MyAssetsFilter filter)
    {
        OpenPack = null;
        Filter = filter;
        OnPropertyChanged(nameof(Tiles));
        OnPropertyChanged(nameof(IsFilteredEmpty));
        OnPropertyChanged(nameof(ShowsPickHint));
    }

    /// <summary>What the grid shows: what's in the open pack, or what's under the current kind chip - object groups first, then characters, then the simpler kinds, each by name.</summary>
    public IReadOnlyList<MyAssetTile> Tiles => OpenPack is { } open ? _all.Where(t => open.Pack.Members.Contains(t.Member)).ToList() : Filter switch
    {
        MyAssetsFilter.ObjectGroups => _all.Where(t => t.IsObjectGroup).ToList(),
        MyAssetsFilter.Characters => _all.Where(t => t.IsCharacter).ToList(),
        MyAssetsFilter.Shapes => Of(AssetKind.Shape),
        MyAssetsFilter.Stickers => Of(AssetKind.Sticker),
        MyAssetsFilter.Patterns => Of(AssetKind.Pattern),
        MyAssetsFilter.Backgrounds => Of(AssetKind.Background),
        MyAssetsFilter.Poses => Of(AssetKind.Pose),
        _ => _all
    };

    public string AllText => T("All ({0})", _all.Count);
    public string ObjectGroupsText => T("Object groups ({0})", _all.Count(t => t.IsObjectGroup));
    public string CharactersText => T("Characters ({0})", _all.Count(t => t.IsCharacter));
    public string ShapesText => T("Shapes ({0})", _all.Count(t => t.IsShape));

    private List<MyAssetTile> Of(AssetKind kind) => _all.Where(t => t.Kind == kind).ToList();

    // These have a chip only once there's one of them: most people never keep any.
    public bool HasStickers => Of(AssetKind.Sticker).Count > 0;
    public string StickersText => T("Stickers ({0})", Of(AssetKind.Sticker).Count);
    public bool HasPatterns => Of(AssetKind.Pattern).Count > 0;
    public string PatternsText => T("Patterns ({0})", Of(AssetKind.Pattern).Count);
    public bool HasBackgrounds => Of(AssetKind.Background).Count > 0;
    public string BackgroundsText => T("Backgrounds ({0})", Of(AssetKind.Background).Count);
    public bool HasPoses => Of(AssetKind.Pose).Count > 0;
    public string PosesText => T("Poses ({0})", Of(AssetKind.Pose).Count);

    /// <summary>Nothing kept yet at all: the page explains how things get here instead of showing a grid.</summary>
    public bool IsEmpty => _all.Count == 0;

    /// <summary>Things are kept, just none of the chosen kind (or in the open pack).</summary>
    public bool IsFilteredEmpty => !IsEmpty && Tiles.Count == 0;

    /// <summary>The tile whose removal is waiting on the bar's Remove / Cancel; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRemoval), nameof(RemovalQuestion), nameof(ConfirmRemoveText))]
    public partial MyAssetTile? PendingRemoval { get; set; }

    /// <summary>The pack whose deletion is waiting on the same bar; null for none.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPendingRemoval), nameof(RemovalQuestion), nameof(ConfirmRemoveText))]
    public partial MyAssetPack? PendingPackDeletion { get; set; }

    public bool HasPendingRemoval => PendingRemoval != null || PendingPackDeletion != null;

    public string ConfirmRemoveText => PendingPackDeletion != null ? T("Delete pack") : T("Remove");

    public string RemovalQuestion => PendingPackDeletion is { } pack
        ? pack.Count == 0 ? T("Delete the pack {0}? Nothing else is deleted.", pack.Name) : T("Delete the pack {0}? What's in it stays in My Assets - only the pack goes.", pack.Name)
        : PendingRemoval is { } tile
        ? tile.Kind is AssetKind.Shape or AssetKind.Sticker or AssetKind.Pattern ? T("Remove {0} from My Assets? Characters that use it keep their own copy.", tile.Name)
            : tile.IsCharacter ? T("Remove {0} from My Assets? Comics that use them keep their own copy.", tile.Name)
            : T("Remove {0} from My Assets? Comics that use it keep their own copy.", tile.Name)
        : "";

    public IRelayCommand<MyAssetTile?> RemoveCommand { get; }
    public IRelayCommand ConfirmRemoveCommand { get; }
    public IRelayCommand CancelRemoveCommand { get; }
    public IRelayCommand<MyAssetTile?> RenameCommand { get; }

    /// <summary>What the open comic uses that has a newer version here, listed first; null with no comic open.</summary>
    [ObservableProperty]
    public partial MyAssetsUpdates? Updates { get; set; }

    /// <summary>What went wrong reading or writing My Assets, if anything did last time; null when all's well.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Reads My Assets again - on showing the page, and after anything is kept or removed.</summary>
    public void Refresh()
    {
        try
        {
            _all = AssetPreview.Of(_library.Everything()).Select(a => new MyAssetTile(a, a.IsCharacter ? null : Rename)).ToList();
            _packs = _library.Packs().Select(p => new MyAssetPack(this, p, _all.Count(t => p.Members.Contains(t.Member)))).ToList();
            Problem = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _all = [];
            _packs = [];
            Problem = T("Couldn't read My Assets: {0}", e.Message);
        }
        if (PendingRemoval is { } pending && !_all.Any(t => t.Kind == pending.Kind && t.Id == pending.Id))
            PendingRemoval = null;
        if (PendingPackDeletion is { } deleting)
            PendingPackDeletion = _packs.FirstOrDefault(p => p.Id == deleting.Id);
        if (Filter == MyAssetsFilter.Stickers && !HasStickers || Filter == MyAssetsFilter.Patterns && !HasPatterns || Filter == MyAssetsFilter.Backgrounds && !HasBackgrounds || Filter == MyAssetsFilter.Poses && !HasPoses)
            Filter = MyAssetsFilter.All; // its chip is gone with the last one
        // The same pack and the same picks as before, as far as they're still there.
        _selected.IntersectWith(_all.Select(t => t.Member));
        foreach (var tile in _all)
        {
            tile.IsSelected = _selected.Contains(tile.Member);
            tile.SelectionChanged = OnTileSelectionChanged;
        }
        OpenPack = OpenPack is { } open ? _packs.FirstOrDefault(p => p.Id == open.Id) : null;
        OnPropertyChanged(nameof(Packs));
        OnPropertyChanged(nameof(HasPacks));
        NotifySelection();
        OnPropertyChanged(nameof(Tiles));
        OnPropertyChanged(nameof(AllText));
        OnPropertyChanged(nameof(ObjectGroupsText));
        OnPropertyChanged(nameof(CharactersText));
        OnPropertyChanged(nameof(ShapesText));
        foreach (var kind in new[] { nameof(HasStickers), nameof(StickersText), nameof(HasPatterns), nameof(PatternsText), nameof(HasBackgrounds), nameof(BackgroundsText), nameof(HasPoses), nameof(PosesText) })
            OnPropertyChanged(kind);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsFilteredEmpty));
        OnPropertyChanged(nameof(FolderText));
    }

    // ---------------------------------------------------------------- picking things

    private readonly HashSet<AssetPackMember> _selected = [];

    /// <summary>What's picked, whether the current chip shows it or not.</summary>
    public IReadOnlyList<AssetPackMember> SelectedMembers => _all.Select(t => t.Member).Where(_selected.Contains).ToList();

    public bool HasSelection => _selected.Count > 0;

    public string SelectionText => T("{0} selected", _selected.Count);

    /// <summary>With nothing picked, a line says what picking is for, in the place the selection's buttons then take - so the grid doesn't jump.</summary>
    public bool ShowsPickHint => !HasSelection && !IsEmpty && !IsFilteredEmpty;

    public string PickHint => HasOpenPack
        ? T("Click things to take them out of this pack, or to put them in another one too.")
        : T("Click things that belong together to make a pack of them - any comic can then add them all in one go.");

    private void OnTileSelectionChanged(MyAssetTile tile)
    {
        if (tile.IsSelected ? _selected.Add(tile.Member) : _selected.Remove(tile.Member))
            NotifySelection();
    }

    private void ClearSelection()
    {
        foreach (var tile in _all)
            tile.IsSelected = false;
    }

    private void NotifySelection()
    {
        if (!HasSelection)
            IsNamingPack = false;
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(ShowsPickHint));
        NewPackCommand.NotifyCanExecuteChanged();
        ShareSelectionCommand.NotifyCanExecuteChanged();
        TakeOutOfPackCommand.NotifyCanExecuteChanged();
    }

    /// <summary>What a right-click or a drag on <paramref name="tile"/> is about: everything picked if it's one of them, else just it.</summary>
    public IReadOnlyList<AssetPackMember> MembersAt(MyAssetTile tile) => tile.IsSelected ? SelectedMembers : [tile.Member];

    // ---------------------------------------------------------------- packs

    private IReadOnlyList<MyAssetPack> _packs = [];

    /// <summary>Every pack, by name - a row of chips that isn't there until there's a pack.</summary>
    public IReadOnlyList<MyAssetPack> Packs => _packs;

    public bool HasPacks => _packs.Count > 0;

    /// <summary>The pack whose things the grid shows; null under a kind chip.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenPack), nameof(PickHint), nameof(OpenPackName), nameof(IsAll), nameof(IsObjectGroups), nameof(IsCharacters), nameof(IsShapes), nameof(IsStickers), nameof(IsPatterns), nameof(IsBackgrounds), nameof(IsPoses))]
    public partial MyAssetPack? OpenPack { get; set; }

    public bool HasOpenPack => OpenPack != null;

    /// <summary>The open pack's name; setting it (from its name box) renames it.</summary>
    public string OpenPackName
    {
        get => OpenPack?.Name ?? "";
        set
        {
            IsEditingPackName = false;
            if (OpenPack is { } open && !string.IsNullOrWhiteSpace(value) && value.Trim() != open.Name)
                Write(() => _library.RenamePack(open.Id, value));
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotEditingPackName))]
    public partial bool IsEditingPackName { get; set; }

    public bool IsNotEditingPackName => !IsEditingPackName;

    partial void OnOpenPackChanged(MyAssetPack? oldValue, MyAssetPack? newValue)
    {
        if (oldValue?.Id != newValue?.Id)
            IsEditingPackName = false;
        oldValue?.NotifyIsOpen();
        newValue?.NotifyIsOpen();
        SharePackCommand.NotifyCanExecuteChanged();
        TakeOutOfPackCommand.NotifyCanExecuteChanged();
    }

    internal void Show(MyAssetPack pack)
    {
        OpenPack = pack;
        OnPropertyChanged(nameof(Tiles));
        OnPropertyChanged(nameof(IsFilteredEmpty));
        OnPropertyChanged(nameof(ShowsPickHint));
    }

    /// <summary>The new pack is being named, in the selection's row; Esc or Cancel leaves everything as it was.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotNamingPack))]
    public partial bool IsNamingPack { get; set; }

    public bool IsNotNamingPack => !IsNamingPack;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(MakePackCommand))]
    public partial string NewPackName { get; set; } = "";

    public IRelayCommand ClearSelectionCommand { get; }

    /// <summary>New pack…: asks for its name; <see cref="MakePackCommand"/> makes it.</summary>
    public IRelayCommand NewPackCommand { get; }
    public IRelayCommand MakePackCommand { get; }
    public IRelayCommand CancelNewPackCommand { get; }

    /// <summary>Takes what's picked out of the open pack; it stays in My Assets.</summary>
    public IRelayCommand TakeOutOfPackCommand { get; }

    /// <summary>Puts the name of a pack (the open one, given none) in a box to edit.</summary>
    public IRelayCommand<MyAssetPack?> RenamePackCommand { get; }

    /// <summary>Asks whether to delete a pack (the open one, given none), in the bar removing asks in.</summary>
    public IRelayCommand<MyAssetPack?> DeletePackCommand { get; }

    private void StartNewPack()
    {
        NewPackName = _library.NextPackName(T("New pack"));
        IsNamingPack = true;
    }

    /// <summary>New pack… from <paramref name="tile"/>'s right-click menu: picks it, unless it's picked along with others, and asks for the name.</summary>
    public void StartNewPack(MyAssetTile tile)
    {
        if (!tile.IsSelected)
        {
            ClearSelection();
            tile.IsSelected = true;
        }
        StartNewPack();
    }

    /// <summary>What's picked becomes a pack, which opens to show it.</summary>
    private void MakePack()
    {
        var members = SelectedMembers;
        if (members.Count == 0 || string.IsNullOrWhiteSpace(NewPackName))
            return;
        Write(() =>
        {
            var made = _library.NewPack(NewPackName, members, out _);
            ClearSelection();
            if (_packs.FirstOrDefault(p => p.Id == made.Id) is { } pack)
                Show(pack);
        });
    }

    /// <summary>Whether everything in <paramref name="members"/> is in <paramref name="pack"/> - ticked in Add to pack.</summary>
    public static bool AreIn(AssetPack pack, IReadOnlyList<AssetPackMember> members) => members.All(pack.Members.Contains);

    /// <summary>Add to pack: puts <paramref name="members"/> in <paramref name="pack"/>, or takes them out if all of them are in it.</summary>
    public void Toggle(AssetPack pack, IReadOnlyList<AssetPackMember> members)
    {
        if (AreIn(pack, members))
            TakeOut(pack, members);
        else
            PutIn(pack.Id, members);
    }

    /// <summary>Puts <paramref name="members"/> in a pack - dropped on its chip, say. Whatever was picked is done with then.</summary>
    public void PutIn(AssetPackId pack, IReadOnlyList<AssetPackMember> members) => Write(() =>
    {
        _library.AddToPack(pack, members);
        ClearSelection();
    });

    private void TakeOut(AssetPack pack, IReadOnlyList<AssetPackMember> members) => Write(() =>
    {
        _library.TakeOutOfPack(pack.Id, members);
        ClearSelection();
    });

    // ---------------------------------------------------------------- removing and renaming

    private void ConfirmRemove()
    {
        if (PendingPackDeletion is { } pack)
        {
            PendingPackDeletion = null;
            Write(() => _library.RemovePack(pack.Id));
            return;
        }
        if (PendingRemoval is not { } tile)
            return;
        PendingRemoval = null;
        Write(() => _library.Remove(tile.Member));
    }

    private void Rename(MyAssetTile tile, string name) => Write(() => _library.Rename(tile.Member, name));

    private void Write(Action write)
    {
        try
        {
            write();
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Problem = T("Couldn't change My Assets: {0}", e.Message);
        }
    }

    // One question at a time, in the one bar.
    partial void OnPendingRemovalChanged(MyAssetTile? value)
    {
        if (value != null)
            PendingPackDeletion = null;
        ConfirmRemoveCommand.NotifyCanExecuteChanged();
    }

    partial void OnPendingPackDeletionChanged(MyAssetPack? value)
    {
        if (value != null)
            PendingRemoval = null;
        ConfirmRemoveCommand.NotifyCanExecuteChanged();
    }
}

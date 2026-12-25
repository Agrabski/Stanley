using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Storage;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Object groups and My Assets (docs/asset-packs.md §6.1, §6.3): keeping a group from the
/// page, and putting a kept one on it. Panel backgrounds too (§10.5), as plain copies.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>The user's My Assets; null for a page edited without one, which then offers neither keeping nor inserting.</summary>
    public MyAssetsLibrary? MyAssets
    {
        get;
        set
        {
            if (ReferenceEquals(field, value))
                return;
            if (field != null)
                field.Changed -= OnMyAssetsChanged;
            field = value;
            if (field != null)
                field.Changed += OnMyAssetsChanged;
            OnMyAssetsChanged();
        }
    }

    /// <summary>The comic's own copies of kept object groups (its <c>objects/</c> folder); a kept group's copy goes here, to be saved with the comic.</summary>
    public ObjectGroupLibrary? ObjectGroups { get; set; }

    public bool HasMyAssets => MyAssets != null;

    /// <summary>My Assets' packs as this comic sees them (docs/asset-packs.md §6.2); null without a My Assets.</summary>
    public ComicPacks? Packs
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                NotifyKeepAll();
        }
    }

    /// <summary>The characters and groups in a selection of several things - what can be kept in one go, as a pack.</summary>
    internal (IReadOnlyList<CharacterId> Characters, IReadOnlyList<GroupElement> Groups) KeepableSelection()
    {
        if (!HasMultiSelection || SelectedPanel is not { } panel)
            return ([], []);
        var items = SelectedItemsInPanel(panel);
        return (items.Where(i => i.Kind == SelectionKind.Character).Select(i => panel.CharacterInstances[i.Index].CharacterId).Distinct().ToList(),
            items.Where(i => i.Kind == SelectionKind.Element).Select(i => panel.Elements[i.Index]).OfType<GroupElement>().ToList());
    }

    /// <summary>Two or more characters and groups are selected, which can be kept together as a pack.</summary>
    public bool CanKeepAll => Packs != null && KeepableSelection() is var (characters, groups) && characters.Count + groups.Count >= 2;

    /// <summary>"Keep 2 characters, 1 group" - it says what, as a loose shape or a bubble in the selection can't be kept by itself.</summary>
    public string KeepAllText => KeepableSelection() is var (characters, groups) ? T("Keep {0}", ComicPacks.Contents(characters.Count, groups.Count)) : "";

    public bool HasMyAssetsProperties => IsGroupKeepable || CanKeepAll;

    private void NotifyKeepAll()
    {
        OnPropertyChanged(nameof(CanKeepAll));
        OnPropertyChanged(nameof(KeepAllText));
        OnPropertyChanged(nameof(HasMyAssetsProperties));
    }

    /// <summary>Every object group kept in My Assets - Insert › From My Assets. Read when first asked for and again after My Assets changes.</summary>
    public IReadOnlyList<ObjectGroup> MyAssetsObjectGroups => MyAssets?.KeptObjectGroups() ?? [];

    public bool HasMyAssetsObjectGroups => MyAssetsObjectGroups.Count > 0;

    /// <summary>No kept groups and no packs: the picker says how things get there instead.</summary>
    public bool HasNothingToInsertFromMyAssets => !HasMyAssetsObjectGroups && Packs?.HasChoices != true;

    public IRelayCommand KeepGroupInMyAssetsCommand { get; private set; } = null!;
    public IRelayCommand<ObjectGroup?> InsertObjectGroupCommand { get; private set; } = null!;

    /// <summary>For a kept group changed here: keeps it as something of its own instead of changing the one in My Assets.</summary>
    public IRelayCommand KeepGroupAsNewCommand { get; private set; } = null!;

    /// <summary>My Assets' version in the selected group's place, whatever was changed here.</summary>
    public IRelayCommand UpdateGroupFromMyAssetsCommand { get; private set; } = null!;

    private void InitializeMyAssetsCommands()
    {
        KeepGroupInMyAssetsCommand = new RelayCommand(() => KeepGroupInMyAssets(), () => MyAssets != null && !HasMultiSelection && SelectedElement is GroupElement);
        KeepGroupAsNewCommand = new RelayCommand(() => KeepGroupInMyAssets(asNew: true), () => KeepGroupInMyAssetsCommand.CanExecute(null));
        UpdateGroupFromMyAssetsCommand = new RelayCommand(() =>
        {
            if (SelectedElement is GroupElement { SourceId: { } id } group)
                UpdateGroups(id, g => g.Id == group.Id);
        });
        // Not at every step of a drag: comparing drawings costs too much for that.
        PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Committed) or nameof(HasMultiSelection) || e.PropertyName == nameof(Working) && !IsGestureActive)
            {
                RefreshSelectedGroup();
                NotifyKeepAll();
                RefreshCanKeepPose();
            }
        };
        SelectionChanged += RefreshSelectedGroup;
        SelectionChanged += NotifyKeepAll;
        KeepBackgroundCommand = new RelayCommand(() => KeepBackgroundInMyAssets(_selectedPanelId!.Value), () => CanKeepBackground);
        UseKeptBackgroundCommand = new RelayCommand<BackgroundAsset?>(asset =>
        {
            if (asset != null && _selectedPanelId is { } panelId)
                UseKeptBackground(panelId, asset);
        }, _ => HasSelectedPanel);
        InitializeKeptPoseCommands();
        InsertObjectGroupCommand = new RelayCommand<ObjectGroup?>(group =>
        {
            if (group != null)
                InsertObjectGroup(group);
        }, group => group != null && Working.PanelOrder.Count > 0);
    }

    private void NotifyMyAssetsCommands()
    {
        KeepGroupInMyAssetsCommand?.NotifyCanExecuteChanged();
        KeepGroupAsNewCommand?.NotifyCanExecuteChanged();
        InsertObjectGroupCommand?.NotifyCanExecuteChanged();
        UseKeptBackgroundCommand?.NotifyCanExecuteChanged();
        NotifyCanKeepBackground();
    }

    private void OnMyAssetsChanged()
    {
        OnPropertyChanged(nameof(HasMyAssets));
        OnPropertyChanged(nameof(MyAssetsObjectGroups));
        OnPropertyChanged(nameof(HasMyAssetsObjectGroups));
        OnPropertyChanged(nameof(HasNothingToInsertFromMyAssets));
        OnPropertyChanged(nameof(KeptBackgrounds));
        RefreshCanKeepPose();
        RaiseKeptPosesChanged();
        NotifyMyAssetsCommands();
        RefreshSelectedGroup();
    }

    // ---------------------------------------------------------------- backgrounds

    /// <summary>The backgrounds kept in My Assets, which every Background picker shows after its own.</summary>
    public IReadOnlyList<BackgroundAsset> KeptBackgrounds => MyAssets?.Backgrounds.Quietly() ?? [];

    /// <summary>Whether keeping the selected panel's background would add anything (<see cref="CanKeepBackgroundOf"/>).</summary>
    public bool CanKeepBackground => _selectedPanelId is { } panelId && CanKeepBackgroundOf(panelId);

    public IRelayCommand KeepBackgroundCommand { get; private set; } = null!;
    public IRelayCommand<BackgroundAsset?> UseKeptBackgroundCommand { get; private set; } = null!;

    private void NotifyCanKeepBackground()
    {
        OnPropertyChanged(nameof(CanKeepBackground));
        KeepBackgroundCommand?.NotifyCanExecuteChanged();
    }

    /// <summary>The panel is filled with something of the user's own - a picture, or a colour or gradient the picker doesn't have - that isn't kept yet.</summary>
    public bool CanKeepBackgroundOf(PanelId panelId) =>
        MyAssets != null && Working.Panels.TryGetValue(panelId, out var panel)
        && BackgroundAsset.From(BackgroundId.New(), "", panel.Background, PictureSnapshot) is { } own
        && !BackgroundChoices.Any(b => Equals(b.Background, own.Background)) && !KeptBackgrounds.Any(b => Equals(b.Background, own.Background));

    /// <summary>Keeps the panel's background in My Assets, with its picture. The page isn't changed. False, with the reason, if it can't.</summary>
    public bool KeepBackgroundInMyAssets(PanelId panelId)
    {
        if (!CanKeepBackgroundOf(panelId) || BackgroundAsset.From(BackgroundId.New(), MyAssets!.Backgrounds.NextName(T("Background")), Working.Panels[panelId].Background, PictureSnapshot) is not { } own)
            return false;
        try
        {
            MyAssets.Backgrounds.Keep(own, out var undo);
            MyAssets.Announce(T("{0} saved to My Assets", own.Name), undo);
            return true;
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Apply(EditResult<PageDocument>.Failure(T("Couldn't keep it in My Assets: {0}", e.Message)));
            return false;
        }
    }

    /// <summary>Fills a panel with a kept background - a plain copy, its picture taken into the comic - in one undo step.</summary>
    public void UseKeptBackground(PanelId panelId, BackgroundAsset asset)
    {
        var renames = TakeInPictures(asset.ArtFiles);
        SetPanelBackground(panelId, asset.Background is InlineBackground picture && renames.TryGetValue(picture.ArtFileName, out var name) ? new InlineBackground(name) : asset.Background);
    }

    // ---------------------------------------------------------------- the selected group, for the inspector

    private (GroupElement Group, ObjectGroup? Copy, KeptGroup? There)? _comparedGroup;

    /// <summary>One group, and nothing else, is selected, and there's a My Assets to keep it in.</summary>
    public bool IsGroupKeepable { get; private set; }

    /// <summary>How the selected group stands to My Assets.</summary>
    public KeptState SelectedGroupState { get; private set; }

    public bool IsSelectedGroupNotKept => IsGroupKeepable && SelectedGroupState is KeptState.NotKept;
    public bool IsSelectedGroupKept => IsGroupKeepable && SelectedGroupState is KeptState.Kept;

    /// <summary>It differs from the one in My Assets, with nothing new there to decide about.</summary>
    public bool IsSelectedGroupChangedHere => IsGroupKeepable && SelectedGroupState is KeptState.ChangedHere or KeptState.Different;

    public string SelectedGroupKeptText { get; private set; } = "";

    /// <summary>My Assets' newer version beside the selected group, while there is one to decide about.</summary>
    public AssetUpdate? SelectedGroupUpdate { get; private set; }

    public bool HasSelectedGroupUpdate => SelectedGroupUpdate != null;

    private void RefreshSelectedGroup()
    {
        var group = MyAssets != null && !HasMultiSelection ? SelectedElement as GroupElement : null;
        var there = group?.SourceId is { } source ? MyAssets!.Kept(source) : null;
        var copy = group?.SourceId is { } id ? ObjectGroups?.Groups.GetValueOrDefault(id) : null;
        if (_comparedGroup is { } last ? ReferenceEquals(last.Group, group) && ReferenceEquals(last.Copy, copy) && ReferenceEquals(last.There, there) : group is null)
            return;
        _comparedGroup = group is null ? null : (group, copy, there);

        IsGroupKeepable = group != null;
        SelectedGroupState = group is null ? KeptState.NotKept : KeptAssets.StateOf(group, copy, there, PictureSnapshot);
        SelectedGroupKeptText = SelectedGroupState switch
        {
            KeptState.Kept => T("Kept as {0}", there!.Group.Name),
            KeptState.ChangedHere => T("Changed just here - not in {0} in My Assets", there!.Group.Name),
            KeptState.Different => T("Different from {0} in My Assets", there!.Group.Name),
            _ => ""
        };
        SelectedGroupUpdate = group != null && SelectedGroupState is KeptState.ChangedInMyAssets or KeptState.ChangedInBoth
            ? UpdateOf(group!, there!, SelectedGroupState, places: 1, g => g.Id == group!.Id)
            : null;
        foreach (var name in new[]
                 {
                     nameof(IsGroupKeepable), nameof(SelectedGroupState), nameof(IsSelectedGroupNotKept), nameof(IsSelectedGroupKept), nameof(IsSelectedGroupChangedHere),
                     nameof(SelectedGroupKeptText), nameof(SelectedGroupUpdate), nameof(HasSelectedGroupUpdate)
                 })
            OnPropertyChanged(name);
    }

    private AssetUpdate UpdateOf(GroupElement group, KeptGroup there, KeptState state, int places, Func<GroupElement, bool> which)
    {
        var id = there.Group.Id;
        return AssetUpdate.Of(ObjectGroupLibrary.FromElement(group, id, there.Group.Name, PictureSnapshot), there.Group, state, places,
            () => UpdateGroups(id, which), () => KeepGroupsAsIs(id, which), () => KeepGroupInMyAssets());
    }

    private sealed record ComparedGroup(ObjectGroup? Copy, KeptGroup There, KeptState State);

    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<GroupElement, ComparedGroup> _statesOfGroups = [];

    /// <summary>The groups on this page that My Assets has a newer version of, with whether each was changed here too.</summary>
    internal IEnumerable<(GroupElement Group, KeptGroup There, KeptState State)> OutdatedGroups()
    {
        if (MyAssets is not { } myAssets)
            yield break;
        foreach (var group in Working.Panels.Values.SelectMany(p => p.Elements).OfType<GroupElement>())
        {
            if (group.SourceId is not { } id || myAssets.Kept(id) is not { } there)
                continue;
            var copy = ObjectGroups?.Groups.GetValueOrDefault(id);
            if ((group.MyAssetsVersion ?? copy?.MyAssetsVersion) == there.Version)
                continue; // nothing new there, whatever was done here
            // Asked after every edit, and most of the page is the same as before it.
            if (!_statesOfGroups.TryGetValue(group, out var known) || !ReferenceEquals(known.Copy, copy) || !ReferenceEquals(known.There, there))
            {
                known = new ComparedGroup(copy, there, KeptAssets.StateOf(group, copy, there, PictureSnapshot));
                _statesOfGroups.AddOrUpdate(group, known);
            }
            var state = known.State;
            if (state is KeptState.ChangedInMyAssets or KeptState.ChangedInBoth)
                yield return (group, there, state);
        }
    }

    /// <summary>Puts My Assets' version of <paramref name="id"/> in place of this page's groups <paramref name="which"/> picks - each where it is, as turned and as many times bigger as it was; one undo step.</summary>
    public void UpdateGroups(ObjectGroupId id, Func<GroupElement, bool> which)
    {
        if (MyAssets?.Kept(id) is not { } there)
            return;
        var copy = ObjectGroups?.Groups.GetValueOrDefault(id);
        var renames = TakeInPictures(there.Group.ArtFiles);
        EditGroups(id, which, (group, panel) => ElementEditing.KeepReachable(WithPictures(KeptAssets.InPlaceOf(group, there, copy), renames), Bounds(panel)));
        ObjectGroups?.Put(there.Group with { MyAssetsVersion = there.Version });
        RefreshSelectedGroup();
    }

    /// <summary>Leaves those groups as they are, recording that they've seen My Assets' version, so it isn't brought up again until that changes; one undo step.</summary>
    public void KeepGroupsAsIs(ObjectGroupId id, Func<GroupElement, bool> which)
    {
        if (MyAssets?.Kept(id) is { } there)
            EditGroups(id, which, (group, _) => group with { MyAssetsVersion = there.Version });
    }

    private void EditGroups(ObjectGroupId id, Func<GroupElement, bool> which, Func<GroupElement, Panel, PanelElement> edit)
    {
        var panels = Working.Panels.ToDictionary(p => p.Key, p =>
        {
            var changed = false;
            var elements = p.Value.Elements.Select(e =>
            {
                if (e is not GroupElement group || group.SourceId != id || !which(group))
                    return e;
                changed = true;
                return edit(group, p.Value);
            }).ToList();
            return changed ? p.Value with { Elements = elements } : p.Value;
        });
        if (panels.Any(p => !ReferenceEquals(p.Value, Working.Panels[p.Key])))
            Apply(EditResult<PageDocument>.Success(Working with { Panels = panels }));
    }

    /// <summary>How the selected group stands to My Assets; <see cref="KeptState.NotKept"/> for anything else.</summary>
    public KeptState SelectedGroupKeptState()
    {
        RefreshSelectedGroup();
        return SelectedGroupState;
    }

    /// <summary>
    /// Right-click › Keep in My Assets (or Save to My Assets) on a group: writes it to My
    /// Assets straight away, with the pictures it shows, and gives the comic its own copy
    /// (<c>objects/</c>) recording which version it matches. A group that isn't kept yet gets
    /// a name ("Group 3", renamed on File › My Assets) and is linked to it by id - one undo
    /// step on the page; undoing it leaves My Assets as it is, which the note that comes
    /// up offers to undo. Returns what was kept, or null.
    /// </summary>
    /// <param name="asNew">Keep it as something of its own, though it came from something there.</param>
    public ObjectGroup? KeepGroupInMyAssets(bool asNew = false)
    {
        if (MyAssets is not { } myAssets || _selectedPanelId is not { } panelId || SelectedElement is not GroupElement group
            || WriteToMyAssets(group, asNew) is not { } written)
            return null;
        var forget = RecordKept(panelId, group, written.Kept);
        myAssets.Announce(T("{0} saved to My Assets", written.Kept.Name), written.Undo is null ? null : () =>
        {
            written.Undo();
            forget();
        });
        return written.Kept;
    }

    /// <summary>Writes a group on this page to My Assets, with a name if it isn't kept yet; null (having said so) if it couldn't. The comic's side is <see cref="RecordKept"/>.</summary>
    internal (ObjectGroup Kept, Action? Undo)? WriteToMyAssets(GroupElement group, bool asNew = false)
    {
        if (MyAssets is not { } myAssets)
            return null;
        var id = asNew ? ObjectGroupId.New() : group.SourceId ?? ObjectGroupId.New();
        var name = ObjectGroups?.Groups.GetValueOrDefault(id)?.Name
            ?? myAssets.FindObjectGroup(id)?.Name
            ?? myAssets.NextObjectGroupName(ObjectGroups?.Groups.Values.Select(g => g.Name));

        try
        {
            var kept = myAssets.KeepObjectGroup(ObjectGroupLibrary.FromElement(group, id, name, PictureSnapshot), out var undo);
            return (kept, undo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Apply(EditResult<PageDocument>.Failure(T("Couldn't keep it in My Assets: {0}", e.Message)));
            return null;
        }
    }

    /// <summary>Gives the comic its own copy of what was just <paramref name="kept"/> and links <paramref name="group"/> to it, one undo step. Returns what takes the link back.</summary>
    internal Action RecordKept(PanelId panelId, GroupElement group, ObjectGroup kept)
    {
        ObjectGroups?.Put(kept);
        SetGroupLink(panelId, group.Id, kept.Id, kept.MyAssetsVersion);
        return () => SetGroupLink(panelId, group.Id, group.SourceId, group.MyAssetsVersion);
    }

    /// <summary>What a group on this page records about My Assets, one undo step; a no-op if it's gone or already does.</summary>
    private void SetGroupLink(PanelId panelId, ElementId elementId, ObjectGroupId? source, string? version)
    {
        if (!Working.Panels.TryGetValue(panelId, out var panel) || panel.Elements.OfType<GroupElement>().FirstOrDefault(g => g.Id == elementId) is not { } group
            || group.SourceId == source && group.MyAssetsVersion == version)
            return;
        Apply(EditPanel(Working, panelId, p => EditResult<Panel>.Success(p with
        {
            Elements = p.Elements.Select(e => e is GroupElement g && g.Id == elementId ? g with { SourceId = source, MyAssetsVersion = version } : e).ToList()
        })));
    }

    // ---------------------------------------------------------------- taken apart and put together again

    // Kept groups ungrouped on this page. The way to change what's in a group is to take it apart,
    // so grouping (most of) the same pieces again gives back the same kept group, changed.
    private readonly List<(HashSet<ElementId> Pieces, ObjectGroupId Source, string? Version)> _takenApart = [];

    private void RememberTakenApart(GroupElement group)
    {
        if (group.SourceId is { } source)
            _takenApart.Add((group.Children.Select(c => c.Id).ToHashSet(), source, group.MyAssetsVersion));
    }

    private GroupElement AsBeforeTakenApart(GroupElement group)
    {
        var ids = group.Children.Select(c => c.Id).ToHashSet();
        foreach (var (pieces, source, version) in Enumerable.Reverse(_takenApart))
        {
            if (pieces.Count(ids.Contains) * 2 > Math.Max(pieces.Count, ids.Count))
                return group with { SourceId = source, MyAssetsVersion = version };
        }
        return group;
    }

    /// <summary>
    /// Insert › From My Assets: a copy of a kept object group in the selected panel (else the
    /// first), centred in it - shrunk to fit if it's bigger - stepped aside from anything in
    /// that spot, and selected; one undo step, as Paste is. It keeps pointing at the kept
    /// group by id, and the comic gets its own copy of it (<c>objects/</c>). False if nothing
    /// was inserted.
    /// </summary>
    public bool InsertObjectGroup(ObjectGroup group) => InsertObjectGroup(group, bounds => bounds);

    private PanelId? InsertTarget => _selectedPanelId is { } selected && Working.Panels.ContainsKey(selected) ? selected
        : Working.PanelOrder.Count > 0 ? Working.PanelOrder[0]
        : null;

    /// <summary>
    /// Several kept groups at once, for a whole pack: side by side in the selected panel (else the
    /// first), each centred in a share of it, and selected together. One undo step inside an
    /// <see cref="EditorHistory.Group"/>. Returns how many went in - none on a page without panels.
    /// </summary>
    internal int InsertObjectGroups(IReadOnlyList<ObjectGroup> groups)
    {
        if (InsertTarget is not { } panelId || groups.Count == 0)
            return 0;
        var columns = (int)Math.Ceiling(Math.Sqrt(groups.Count));
        var rows = (groups.Count + columns - 1) / columns;
        var placed = new List<ElementId>();
        for (var i = 0; i < groups.Count; i++)
        {
            var (row, column) = (i / columns, i % columns);
            if (InsertObjectGroup(groups[i], b => new(b.X + b.Width * column / columns, b.Y + b.Height * row / rows, b.Width / columns, b.Height / rows))
                && SelectedElement is { } element)
                placed.Add(element.Id);
        }
        if (placed.Count > 1)
            SelectCopies(panelId, placed.Select(id => new SelectedItem(SelectionKind.Element, IndexOfElement(panelId, id))).ToList());
        return placed.Count;
    }

    /// <param name="group">What to insert.</param>
    /// <param name="share">The part of the panel to centre it in and fit it to, given the panel's bounds.</param>
    private bool InsertObjectGroup(ObjectGroup group, Func<Rect2D, Rect2D> share)
    {
        if (InsertTarget is not { } panelId || group.Children.Count == 0)
            return false;

        var bounds = Bounds(Working.Panels[panelId]);
        var room = share(bounds);
        // Whatever its file says, this copy matches it exactly now.
        group = group with { MyAssetsVersion = AssetFingerprint.ObjectGroupFingerprint(group) };
        PanelElement element = ObjectGroupLibrary.ToElement(group);
        var box = PanelElements.Bounds(element);
        var fit = Math.Min(1, Math.Min(room.Width * 0.8 / Math.Max(box.Width, 1e-9), room.Height * 0.8 / Math.Max(box.Height, 1e-9)));
        if (fit < 1 && ElementEditing.Resize(element, new(box.X, box.Y, box.Width * fit, box.Height * fit)) is { IsValid: true } shrunk)
            element = shrunk.Value;
        box = PanelElements.Bounds(element);
        element = ElementEditing.Move(element, room.X + (room.Width - box.Width) / 2 - box.X, room.Y + (room.Height - box.Height) / 2 - box.Y);

        if (!PutBack(new ElementClipping(panelId, bounds, element), group.ArtFiles, panelId))
            return false;
        ObjectGroups?.Put(group);
        return true;
    }
}

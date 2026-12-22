using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Storage;

namespace Stanley.Editors;

/// <summary>
/// Object groups and My Assets (docs/asset-packs.md §6.1, §6.3): keeping a group from the
/// page, and putting a kept one on it.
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

    /// <summary>Every object group kept in My Assets - Insert › From My Assets. Read when first asked for and again after My Assets changes.</summary>
    public IReadOnlyList<ObjectGroup> MyAssetsObjectGroups => MyAssets?.KeptObjectGroups() ?? [];

    public bool HasMyAssetsObjectGroups => MyAssetsObjectGroups.Count > 0;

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
                RefreshSelectedGroup();
        };
        SelectionChanged += RefreshSelectedGroup;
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
    }

    private void OnMyAssetsChanged()
    {
        OnPropertyChanged(nameof(HasMyAssets));
        OnPropertyChanged(nameof(MyAssetsObjectGroups));
        OnPropertyChanged(nameof(HasMyAssetsObjectGroups));
        NotifyMyAssetsCommands();
        RefreshSelectedGroup();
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
            KeptState.Kept => $"Kept as {there!.Group.Name}",
            KeptState.ChangedHere => $"Changed just here - not in {there!.Group.Name} in My Assets",
            KeptState.Different => $"Different from {there!.Group.Name} in My Assets",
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
        if (MyAssets is not { } myAssets || _selectedPanelId is not { } panelId || SelectedElement is not GroupElement group)
            return null;

        var id = asNew ? ObjectGroupId.New() : group.SourceId ?? ObjectGroupId.New();
        var name = ObjectGroups?.Groups.GetValueOrDefault(id)?.Name
            ?? myAssets.FindObjectGroup(id)?.Name
            ?? myAssets.NextObjectGroupName(ObjectGroups?.Groups.Values.Select(g => g.Name));

        ObjectGroup kept;
        Action? undo;
        try
        {
            kept = myAssets.KeepObjectGroup(ObjectGroupLibrary.FromElement(group, id, name, PictureSnapshot), out undo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Apply(EditResult<PageDocument>.Failure($"Couldn't keep it in My Assets: {e.Message}"));
            return null;
        }
        ObjectGroups?.Put(kept);

        SetGroupLink(panelId, group.Id, id, kept.MyAssetsVersion);
        myAssets.Announce($"{kept.Name} saved to My Assets", undo is null ? null : () =>
        {
            undo();
            SetGroupLink(panelId, group.Id, group.SourceId, group.MyAssetsVersion);
        });
        return kept;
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
    public bool InsertObjectGroup(ObjectGroup group)
    {
        var target = _selectedPanelId is { } selected && Working.Panels.ContainsKey(selected) ? selected
            : Working.PanelOrder.Count > 0 ? Working.PanelOrder[0]
            : (PanelId?)null;
        if (target is not { } panelId || group.Children.Count == 0)
            return false;

        var bounds = Bounds(Working.Panels[panelId]);
        // Whatever its file says, this copy matches it exactly now.
        group = group with { MyAssetsVersion = AssetFingerprint.ObjectGroupFingerprint(group) };
        PanelElement element = ObjectGroupLibrary.ToElement(group);
        var box = PanelElements.Bounds(element);
        var fit = Math.Min(1, Math.Min(bounds.Width * 0.8 / Math.Max(box.Width, 1e-9), bounds.Height * 0.8 / Math.Max(box.Height, 1e-9)));
        if (fit < 1 && ElementEditing.Resize(element, new(box.X, box.Y, box.Width * fit, box.Height * fit)) is { IsValid: true } shrunk)
            element = shrunk.Value;
        box = PanelElements.Bounds(element);
        element = ElementEditing.Move(element, bounds.X + (bounds.Width - box.Width) / 2 - box.X, bounds.Y + (bounds.Height - box.Height) / 2 - box.Y);

        if (!PutBack(new ElementClipping(panelId, bounds, element), group.ArtFiles, panelId))
            return false;
        ObjectGroups?.Put(group);
        return true;
    }
}

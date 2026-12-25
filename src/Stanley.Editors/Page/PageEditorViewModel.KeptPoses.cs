using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>A pose kept in My Assets, with what it gives the selected character (for its preview).</summary>
public sealed record KeptPoseChoice(Pose Kept, CharacterDefinition Character, PoseData Pose)
{
    public string Name => Kept.Name;
}

/// <summary>Poses in My Assets (docs/asset-packs.md §10.5): the selected character's, kept, and the kept ones for anybody.</summary>
public sealed partial class PageEditorViewModel
{
    public IRelayCommand KeepPoseCommand { get; private set; } = null!;
    public IRelayCommand<KeptPoseChoice?> ApplyKeptPoseCommand { get; private set; } = null!;

    private void InitializeKeptPoseCommands()
    {
        KeepPoseCommand = new RelayCommand(() => KeepPoseInMyAssets(_selectedPanelId!.Value, _selectedCharacterIndex), () => CanKeepPose);
        ApplyKeptPoseCommand = new RelayCommand<KeptPoseChoice?>(choice =>
        {
            if (choice != null && HasSelectedCharacter)
                ApplyKeptPose(_selectedPanelId!.Value, _selectedCharacterIndex, choice.Kept);
        });
    }

    /// <summary>The kept poses, each on the selected character as it would stand in it; empty with nothing kept, and then the gallery has no such part.</summary>
    public IReadOnlyList<KeptPoseChoice> KeptPoseChoices
    {
        get
        {
            if (MyAssets?.Poses.Quietly() is not { Count: > 0 } kept || SelectedCharacter is not { } instance || !CharacterSnapshot.TryGetValue(instance.CharacterId, out var character))
                return [];
            return kept.Select(p => new KeptPoseChoice(p, character, KeptPoses.Apply(character, instance, p).Pose)).ToList();
        }
    }

    public bool HasKeptPoses => MyAssets?.Poses.Quietly().Count > 0 && HasSelectedCharacter;

    /// <summary>Whether the selected character's pose is one of the user's own that isn't kept yet. While it's being dragged, as it was before.</summary>
    public bool CanKeepPose { get; private set; }

    /// <summary>Whether there's anything about My Assets to show by the poses at all.</summary>
    public bool ShowsKeptPoses => HasKeptPoses || CanKeepPose;

    private (CharacterInstance? Instance, CharacterDefinition? Character, IReadOnlyList<Pose>? Kept) _keepPoseKey;

    private void RefreshCanKeepPose()
    {
        if (IsGestureActive)
            return;
        var key = (SelectedCharacter, SelectedCharacterDefinition, MyAssets?.Poses.Quietly());
        if (ReferenceEquals(key.Item1, _keepPoseKey.Instance) && ReferenceEquals(key.Item2, _keepPoseKey.Character) && ReferenceEquals(key.Item3, _keepPoseKey.Kept))
            return; // working it out tries every ready-made pose
        _keepPoseKey = key;
        CanKeepPose = HasSelectedCharacter && CanKeepPoseOf(_selectedPanelId!.Value, _selectedCharacterIndex);
        OnPropertyChanged(nameof(CanKeepPose));
        OnPropertyChanged(nameof(ShowsKeptPoses));
        KeepPoseCommand?.NotifyCanExecuteChanged();
    }

    private void RaiseKeptPosesChanged()
    {
        OnPropertyChanged(nameof(KeptPoseChoices));
        OnPropertyChanged(nameof(HasKeptPoses));
        OnPropertyChanged(nameof(ShowsKeptPoses));
    }

    private (CharacterInstance Instance, CharacterDefinition Character)? PosedCharacter(PanelId panelId, int index) =>
        Working.Panels.TryGetValue(panelId, out var panel) && index >= 0 && index < panel.CharacterInstances.Count
        && CharacterSnapshot.TryGetValue(panel.CharacterInstances[index].CharacterId, out var character)
            ? (panel.CharacterInstances[index], character)
            : null;

    public bool CanKeepPoseOf(PanelId panelId, int index) =>
        MyAssets != null && PosedCharacter(panelId, index) is var (instance, character)
        && KeptPoses.IsOwn(character, instance) && !MyAssets.Poses.Quietly().Any(p => KeptPoses.IsIn(character, instance, p));

    /// <summary>Keeps a character's whole pose in My Assets, named after them. The page isn't changed. False, with the reason, if it can't.</summary>
    public bool KeepPoseInMyAssets(PanelId panelId, int index)
    {
        if (!CanKeepPoseOf(panelId, index) || PosedCharacter(panelId, index) is not var (instance, character))
            return false;
        try
        {
            var kept = MyAssets!.Poses.Keep(KeptPoses.ToKeep(character, instance, PoseId.New(), MyAssets.Poses.NextName(T("{0}'s pose", character.Name))), out var undo);
            MyAssets.Announce(T("{0} saved to My Assets", kept.Name), undo);
            return true;
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            Apply(EditResult<PageDocument>.Failure(T("Couldn't keep it in My Assets: {0}", e.Message)));
            return false;
        }
    }

    /// <summary>Puts a character in a kept pose, as it was kept: turned to its view, looking where it looked. One undo step.</summary>
    public void ApplyKeptPose(PanelId panelId, int index, Pose kept)
    {
        if (PosedCharacter(panelId, index) is not var (_, character))
            return;
        Apply(EditCharacterInPanel(Working, panelId, index, c => KeptPoses.Apply(character, c, kept)));
        RaiseCharacterViewChanged();
    }
}

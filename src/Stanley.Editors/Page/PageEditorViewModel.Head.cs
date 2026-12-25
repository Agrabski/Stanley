using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Poses;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>One way the selected character's head can look, with the pose that shows it (a close-up of the head on a body facing the reader).</summary>
public sealed record HeadChoice(HeadDirection Direction, string Name, CharacterDefinition Character, PoseData Pose, bool IsCurrent, ICommand Pick);

/// <summary>Where the selected character's head looks, apart from its body (#110, docs/turned-view.md §7).</summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>Whether the selected character has a head to turn against its body.</summary>
    public bool CanTurnSelectedHead => SelectedCharacterDefinition is { } character && CharacterRig.CanTurnHead(character);

    /// <summary>Turns the head to look <paramref name="direction"/> on the page, or - null - back to going with the body. One undo step.</summary>
    public void TurnHead(PanelId panelId, int index, HeadDirection? direction)
    {
        if (!Working.Panels.TryGetValue(panelId, out var panel) || index < 0 || index >= panel.CharacterInstances.Count
            || HeadTurning.Look(panel.CharacterInstances[index], direction) == panel.CharacterInstances[index])
            return; // already there: nothing to undo
        Apply(EditCharacterInPanel(Working, panelId, index, c => HeadTurning.Look(c, direction)));
        RaiseCharacterViewChanged();
    }

    /// <summary>Whether the head goes with the body, as it does until it's told where to look.</summary>
    public bool IsHeadWithBody
    {
        get => SelectedCharacter is { Pose.HeadView: null };
        set
        {
            if (value && HasSelectedCharacter)
                TurnHead(_selectedPanelId!.Value, _selectedCharacterIndex, null);
            OnPropertyChanged(); // a toggle that flipped itself off locally hears "no, you're still on"
        }
    }

    /// <summary>The ways the head can look, from the page's left to its right, each a close-up of the selected character as this panel shows it.</summary>
    public IReadOnlyList<HeadChoice> HeadChoices
    {
        get
        {
            if (!CanTurnSelectedHead || SelectedCharacter is not { } instance || SelectedPanelView is not { } character)
                return [];
            var (panelId, index) = (_selectedPanelId!.Value, _selectedCharacterIndex);
            var current = HeadTurning.DirectionOf(instance);
            var expression = new SortedDictionary<string, string>(instance.Pose.Expression ?? [], StringComparer.Ordinal);
            return Enum.GetValues<HeadDirection>()
                .Select(d => new HeadChoice(d, NameOf(d), character, new PoseData(ViewAngle.Front, [], expression, HeadView: HeadTurning.ViewFor(d, mirrored: false)), d == current,
                    new RelayCommand(() => TurnHead(panelId, index, d))))
                .ToList();
        }
    }

    private static string NameOf(HeadDirection direction) => direction switch
    {
        HeadDirection.Left => T("Look left"),
        HeadDirection.PartlyLeft => T("Look partly left"),
        HeadDirection.PartlyRight => T("Look partly right"),
        HeadDirection.Right => T("Look right"),
        _ => T("Look at the reader")
    };
}

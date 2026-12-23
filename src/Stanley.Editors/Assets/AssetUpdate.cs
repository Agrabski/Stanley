using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Something this comic uses that has changed in My Assets (docs/asset-packs.md §6.4): both
/// versions side by side and what can be done about it - see AssetUpdateCard.axaml, which
/// shows it from the Characters pane, the inspector and File › My Assets.
/// </summary>
public sealed class AssetUpdate
{
    private AssetUpdate(string name, KeptState state, string detail, Action update, Action keepAsIs, Action? save)
    {
        Name = name;
        Text = state == KeptState.ChangedInBoth ? T("{0} was changed in My Assets - and in this comic too. Updating replaces the one here.", name) : T("{0} was changed in My Assets.", name);
        Detail = detail;
        UpdateCommand = new RelayCommand(update);
        KeepAsIsCommand = new RelayCommand(keepAsIs);
        CanSave = state == KeptState.ChangedInBoth && save != null;
        SaveCommand = new RelayCommand(() => save?.Invoke(), () => CanSave);
    }

    public static AssetUpdate Of(CharacterDefinition here, CharacterDefinition there, KeptState state, Action update, Action keepAsIs, Action save)
    {
        var differences = AssetSync.Differences(KeptAssets.Essentials(here), KeptAssets.Essentials(there));
        return new(here.Name, state, differences.Count == 0 ? "" : T("Different: {0}", string.Join(", ", differences.Select(d => T(d)))), update, keepAsIs, save)
        {
            CharacterHere = here,
            CharacterThere = there
        };
    }

    /// <param name="places">How many places on the pages Update changes.</param>
    public static AssetUpdate Of(ObjectGroup here, ObjectGroup there, KeptState state, int places, Action update, Action keepAsIs, Action? save) =>
        new(there.Name, state, places > 1 ? Tn(places, "In {0} place in this issue - it keeps its spot and size", "In {0} places in this issue - each keeps its spot and size") : "", update, keepAsIs, save)
        {
            GroupHere = here,
            GroupThere = there
        };

    public string Name { get; }

    /// <summary>What happened, in a sentence.</summary>
    public string Text { get; }

    /// <summary>What's different, or where it's used; empty when there's nothing to add.</summary>
    public string Detail { get; }

    public bool HasDetail => Detail.Length > 0;

    public CharacterDefinition? CharacterHere { get; private init; }
    public CharacterDefinition? CharacterThere { get; private init; }
    public ObjectGroup? GroupHere { get; private init; }
    public ObjectGroup? GroupThere { get; private init; }

    public bool IsCharacter => CharacterHere != null;

    /// <summary>My Assets' version takes this one's place - one undo step.</summary>
    public IRelayCommand UpdateCommand { get; }

    /// <summary>Leaves this comic's copy alone, and doesn't bring it up again until My Assets changes once more - remembered in the comic, one undo step.</summary>
    public IRelayCommand KeepAsIsCommand { get; }

    /// <summary>Changed in both: this comic's version goes to My Assets instead.</summary>
    public IRelayCommand SaveCommand { get; }

    public bool CanSave { get; }
}

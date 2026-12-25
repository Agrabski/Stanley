using System.Text.Json;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Storage;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>One tile in the Add character gallery: a character from My Assets or from another comic.</summary>
/// <param name="InThisComic">This comic already has it (same id) - picking it just shows it in the list.</param>
public sealed record CharacterChoice(CharacterDefinition Character, bool FromOtherComic, bool InThisComic = false)
{
    public string Name => Character.Name;

    /// <summary>One already in this comic is drawn faded.</summary>
    public double FigureOpacity => InThisComic ? 0.5 : 1;

    public string Tip => InThisComic ? T("{0} is already in this comic", Name)
        : FromOtherComic ? T("Add {0} to this comic - and keep them in My Assets", Name)
        : T("Add {0} to this comic", Name);
}

/// <summary>A recent comic's characters, as the Add character gallery lists them.</summary>
public sealed record OtherComicCharacters(string Title, IReadOnlyList<CharacterChoice> Characters);

/// <summary>
/// The Characters pane and My Assets (docs/asset-packs.md §6.1, §6.3; docs/my-characters.md
/// §4.1-§4.2): keeping a character, and the Add character gallery - a new character, the
/// ones in My Assets, and the ones in the user's other recent comics.
/// </summary>
public sealed partial class CharacterLibraryViewModel
{
    // Recent comics' characters, read once a session: title and characters, or null for one that couldn't be read.
    private readonly Dictionary<string, (string Title, IReadOnlyList<CharacterDefinition> Characters)?> _otherComics = new(StringComparer.Ordinal);

    /// <summary>The user's My Assets; null for none, which hides keeping and the gallery's My Assets section.</summary>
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

    public bool HasMyAssets => MyAssets != null;

    /// <summary>My Assets' packs as this comic sees them (docs/asset-packs.md §6.2); null without a My Assets.</summary>
    public ComicPacks? Packs { get; set; }

    /// <summary>The comics on the recent list, most recent first - where "From your other comics" looks. Set by the app.</summary>
    public Func<IReadOnlyList<string>>? RecentComics { get; set; }

    /// <summary>This comic's own folder, left out of "From your other comics"; null while it's unsaved.</summary>
    public string? ComicLocation { get; set; }

    /// <summary>Raised to bring a character into view in the pane without opening it - one just added from the gallery, or one it already had.</summary>
    public event Action<CharacterItem>? CharacterRevealed;

    public IRelayCommand<CharacterItem?> KeepInMyAssetsCommand { get; private set; } = null!;
    public IRelayCommand<CharacterChoice?> AddChoiceCommand { get; private set; } = null!;

    /// <summary>Gallery: every character in My Assets. Filled by <see cref="RefreshGallery"/>.</summary>
    public IReadOnlyList<CharacterChoice> GalleryMyAssets { get; private set; } = [];

    /// <summary>Gallery: characters in the other recent comics that are neither in this comic nor in My Assets, by comic. Filled by <see cref="RefreshGallery"/>.</summary>
    public IReadOnlyList<OtherComicCharacters> GalleryOtherComics { get; private set; } = [];

    public bool HasGalleryMyAssets => GalleryMyAssets.Count > 0;
    public bool HasGalleryOtherComics => GalleryOtherComics.Count > 0;

    /// <summary>With nothing to pick from, the gallery says where things come from instead.</summary>
    public bool IsGalleryEmpty => !HasGalleryMyAssets && !HasGalleryOtherComics;

    private void InitializeMyAssetsCommands()
    {
        KeepInMyAssetsCommand = new RelayCommand<CharacterItem?>(
            item =>
            {
                if ((item ?? Current) is { } target)
                    KeepInMyAssets(target);
            },
            item => MyAssets != null && (item ?? Current) != null);
        AddChoiceCommand = new RelayCommand<CharacterChoice?>(choice =>
        {
            if (choice != null)
                AddFromGallery(choice);
        });
    }

    private void OnMyAssetsChanged()
    {
        foreach (var item in Items)
        {
            RefreshKept(item);
            item.Editor.OnMyAssetsChanged();
        }
        OnPropertyChanged(nameof(HasMyAssets));
        KeepInMyAssetsCommand?.NotifyCanExecuteChanged();
    }

    // ---------------------------------------------------------------- staying in step (docs/asset-packs.md §6.4)

    // The version a character's Everywhere writes brought My Assets to. Kept apart from the
    // character, whose own record is part of its undo history: undoing a change that already
    // went to My Assets is one more change to send there, not a newer version found there.
    private readonly Dictionary<CharacterId, string> _sentVersions = [];
    // Answered "Just in this comic": not asked again until the comic is opened anew.
    private readonly HashSet<CharacterId> _justHere = [];
    // What each item's state was worked out from, as fingerprints cost too much for every step of a drag.
    private readonly Dictionary<CharacterItem, (CharacterDefinition Here, string? Version, KeptCharacter? There)> _comparedKept = [];

    /// <summary>Where a character is used across the whole comic, its other issues included; set by whoever knows the pages.</summary>
    public Func<CharacterId, CharacterUses> Uses { get; set; } = _ => CharacterUses.None;

    private string? VersionOf(CharacterDefinition character) => _sentVersions.GetValueOrDefault(character.Id) ?? character.MyAssetsVersion;

    /// <summary>Brings an item's star, mark and bar up to date with its character and My Assets.</summary>
    private void RefreshKept(CharacterItem item)
    {
        var here = item.Editor.Committed;
        var there = MyAssets?.Kept(item.Id);
        var version = VersionOf(here);
        item.IsKept = there != null && version != null;
        if (_comparedKept.TryGetValue(item, out var last) && ReferenceEquals(last.Here, here) && last.Version == version && ReferenceEquals(last.There, there))
            return;
        _comparedKept[item] = (here, version, there);

        var before = item.KeptState;
        var state = KeptAssets.StateOf(here, version, there);
        item.KeptState = state;
        var update = item.Update;
        item.Update = there != null && state is KeptState.ChangedInMyAssets or KeptState.ChangedInBoth
            ? AssetUpdate.Of(here, there!.Character, state, () => UpdateFromMyAssets(item), () => KeepAsIs(item), () => KeepInMyAssets(item))
            : null;
        if (state != KeptState.ChangedHere)
            item.IsAskingWhere = false;
        else if (before == KeptState.Kept && !item.IsChangingEverywhere && !_justHere.Contains(item.Id))
            item.IsAskingWhere = true;
        if (item.Update != update)
            UpdatesChanged?.Invoke();
    }

    /// <summary>Raised when some character came to have, or no longer has, a newer version in My Assets to decide about.</summary>
    public event Action? UpdatesChanged;

    /// <summary>How <paramref name="item"/> stands to My Assets - what its right-click menu offers.</summary>
    public KeptState KeptStateOf(CharacterItem item)
    {
        RefreshKept(item);
        return item.KeptState;
    }

    /// <summary>
    /// Right-click › Keep in My Assets (or Save to My Assets): writes the character to My
    /// Assets straight away - its stickers, patterns and looks with it - and records in this
    /// comic which version it now matches, as one undo step. Undoing forgets that record but
    /// leaves My Assets as it is: the comic's undo can't reach My Assets - the note that comes
    /// up offers its own Undo for that. Returns what was kept, or null (with no My Assets, or
    /// when it couldn't be written).
    /// </summary>
    public CharacterDefinition? KeepInMyAssets(CharacterItem item)
    {
        if (!Items.Contains(item) || WriteToMyAssets(item) is not { } written)
            return null;
        var forget = RecordKept(item, written.Kept);
        MyAssets!.Announce(T("{0} saved to My Assets", item.Name), written.Undo is null ? null : () =>
        {
            written.Undo();
            forget();
        });
        return written.Kept;
    }

    /// <summary>Records in the comic that <paramref name="item"/> matches what was just <paramref name="kept"/>, one undo step. Returns what forgets that again, unless it has moved on since.</summary>
    internal Action RecordKept(CharacterItem item, CharacterDefinition kept)
    {
        var before = VersionOf(item.Editor.Committed);
        _sentVersions.Remove(item.Id);
        SetVersion(item, kept.MyAssetsVersion, $"Keep \"{item.Name}\" in My Assets");
        return () =>
        {
            if (item.Editor.Committed.MyAssetsVersion == kept.MyAssetsVersion)
                SetVersion(item, before, $"Take \"{item.Name}\" back from My Assets");
        };
    }

    /// <summary>Tells the user something couldn't be done in My Assets.</summary>
    internal void ReportKeepFailed(string message) => KeepFailed?.Invoke(message);

    internal (CharacterDefinition Kept, Action? Undo)? WriteToMyAssets(CharacterItem item)
    {
        if (MyAssets is not { } myAssets)
            return null;
        try
        {
            // Without what was only tried on, as the comic itself is saved.
            var kept = myAssets.KeepCharacter(KeptAssets.Essentials(item.Editor.Committed), out var undo);
            return (kept, undo);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            KeepFailed?.Invoke(T("Couldn't keep {0} in My Assets: {1}", item.Name, e.Message));
            return null;
        }
    }

    private void SetVersion(CharacterItem item, string? version, string description)
    {
        if (item.Editor.Committed.MyAssetsVersion != version)
            EditCharacter(item.Id, description, c => c with { MyAssetsVersion = version }, this);
        RefreshKept(item);
    }

    /// <summary>
    /// My Assets' version of the character in place of this comic's, one undo step - keeping any
    /// look or sticker the comic still shows that the new version hasn't got
    /// (<see cref="AssetSync.Update"/>).
    /// </summary>
    public void UpdateFromMyAssets(CharacterItem item)
    {
        if (!Items.Contains(item) || MyAssets?.Kept(item.Id) is not { } there)
            return;
        var uses = Uses(item.Id);
        _sentVersions.Remove(item.Id);
        EditCharacter(item.Id, $"Update \"{item.Name}\" from My Assets",
            here => AssetSync.Update(here, there.Character, uses) with { MyAssetsVersion = there.Version }, this);
        RefreshKept(item);
    }

    /// <summary>Leaves this comic's version as it is and records that it has seen My Assets' one, so it isn't brought up again until that changes; one undo step.</summary>
    public void KeepAsIs(CharacterItem item)
    {
        if (!Items.Contains(item) || MyAssets?.Kept(item.Id) is not { } there)
            return;
        _sentVersions.Remove(item.Id);
        SetVersion(item, there.Version, $"Keep \"{item.Name}\" as is");
    }

    /// <summary>The bar's Just in this comic: nothing more to do, and no asking again.</summary>
    public void ChangeJustHere(CharacterItem item)
    {
        _justHere.Add(item.Id);
        item.IsAskingWhere = false;
    }

    /// <summary>The bar's Everywhere: the change goes to My Assets now, and later ones each time the comic is saved (<see cref="SaveEverywhere"/>), until <see cref="StopChangingEverywhere"/>.</summary>
    public void ChangeEverywhere(CharacterItem item)
    {
        if (KeptStateOf(item) != KeptState.ChangedHere || SendToMyAssets(item) is not { } sent)
            return;
        item.IsChangingEverywhere = true;
        RefreshKept(item);
        MyAssets!.Announce(T("{0} saved to My Assets", item.Name), sent.Undo is null ? null : () =>
        {
            StopChangingEverywhere(item);
            ChangeJustHere(item);
            sent.Undo();
            if (_sentVersions.GetValueOrDefault(item.Id) == sent.Version)
                _sentVersions.Remove(item.Id);
            RefreshKept(item);
        });
    }

    public void StopChangingEverywhere(CharacterItem item) => item.IsChangingEverywhere = false;

    /// <summary>
    /// Called as the comic is saved: sends the characters being changed everywhere to My Assets.
    /// One that has meanwhile been changed there by something else - another window, another
    /// computer - is left alone and shows as updated instead, for the user to choose.
    /// </summary>
    public void SaveEverywhere()
    {
        if (!Items.Any(i => i.IsChangingEverywhere))
            return;
        MyAssets?.CheckForChanges();
        foreach (var item in Items.Where(i => i.IsChangingEverywhere).ToList())
        {
            if (KeptStateOf(item) == KeptState.ChangedHere && SendToMyAssets(item) is null)
                StopChangingEverywhere(item); // said once, not at every save
        }
    }

    private (string Version, Action? Undo)? SendToMyAssets(CharacterItem item)
    {
        var known = _sentVersions.GetValueOrDefault(item.Id);
        if (WriteToMyAssets(item) is not { } written)
            return null;
        _sentVersions[item.Id] = written.Kept.MyAssetsVersion!;
        RefreshKept(item);
        return (written.Kept.MyAssetsVersion!, written.Undo is null ? null : () =>
        {
            written.Undo();
            if (known != null)
                _sentVersions[item.Id] = known;
        });
    }

    /// <summary>A character as it's saved with the comic: recording the My Assets version it last matched, a version sent there by Everywhere included.</summary>
    private CharacterDefinition Recorded(CharacterDefinition character) =>
        VersionOf(character) is var version && version == character.MyAssetsVersion ? character : character with { MyAssetsVersion = version };

    /// <summary>Raised when something couldn't be written to My Assets, with what to tell the user.</summary>
    public event Action<string>? KeepFailed;

    /// <summary>
    /// Fills the gallery: My Assets (read fresh - another window may have kept something) and
    /// the other recent comics (read once a session; one that can't be read is skipped
    /// without a message).
    /// </summary>
    public void RefreshGallery()
    {
        Packs?.Refresh();
        var inComic = Items.Select(i => i.Id).ToHashSet();
        IReadOnlyList<CharacterDefinition> kept;
        try
        {
            kept = MyAssets?.Characters() ?? [];
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            kept = [];
        }
        GalleryMyAssets = kept.Select(c => new CharacterChoice(c, FromOtherComic: false, InThisComic: inComic.Contains(c.Id))).ToList();

        var keptIds = kept.Select(c => c.Id).ToHashSet();
        var seen = new HashSet<CharacterId>();
        var others = new List<OtherComicCharacters>();
        foreach (var folder in RecentComics?.Invoke() ?? [])
        {
            if (ComicLocation is { } here && SameFolder(here, folder) || ReadComic(folder) is not { } comic)
                continue;
            // A character in several recent comics shows once, under the most recent.
            var choices = comic.Characters
                .Where(c => !inComic.Contains(c.Id) && !keptIds.Contains(c.Id) && seen.Add(c.Id))
                .Select(c => new CharacterChoice(c, FromOtherComic: true))
                .ToList();
            if (choices.Count > 0)
                others.Add(new OtherComicCharacters(comic.Title, choices));
        }
        GalleryOtherComics = others;

        OnPropertyChanged(nameof(GalleryMyAssets));
        OnPropertyChanged(nameof(GalleryOtherComics));
        OnPropertyChanged(nameof(HasGalleryMyAssets));
        OnPropertyChanged(nameof(HasGalleryOtherComics));
        OnPropertyChanged(nameof(IsGalleryEmpty));
    }

    /// <summary>
    /// Picking a gallery tile: a copy of the character in this comic with the same ids (one
    /// undo step), brought into view but not opened - most likely it's about to be placed. One
    /// the comic already has is just brought into view. A character from another comic is
    /// kept in My Assets too, so it has one home. Returns the character's entry in the pane.
    /// </summary>
    public CharacterItem? AddFromGallery(CharacterChoice choice)
    {
        var character = choice.Character;
        if (Items.FirstOrDefault(i => i.Id == character.Id) is { } existing)
        {
            CharacterRevealed?.Invoke(existing);
            return existing;
        }

        if (!choice.FromOtherComic)
            // Whatever My Assets' file says, this copy matches it exactly now.
            character = character with { MyAssetsVersion = AssetFingerprint.CharacterFingerprint(character) };
        else
            character = KeepPicked(character);

        var item = AddCharacter(character, $"Add character \"{character.Name}\"");
        CharacterRevealed?.Invoke(item);
        return item;
    }

    /// <summary>A character picked from another comic, kept in My Assets so it has one home - or, without My Assets (or if it can't be written), not linked to it at all.</summary>
    private CharacterDefinition KeepPicked(CharacterDefinition character)
    {
        if (MyAssets is { } myAssets)
        {
            try
            {
                return myAssets.KeepCharacter(character);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                KeepFailed?.Invoke(T("Couldn't keep {0} in My Assets: {1}", character.Name, e.Message));
            }
        }
        return character with { MyAssetsVersion = null };
    }

    private (string Title, IReadOnlyList<CharacterDefinition> Characters)? ReadComic(string folder)
    {
        if (_otherComics.TryGetValue(folder, out var cached))
            return cached;
        (string, IReadOnlyList<CharacterDefinition>)? read = null;
        try
        {
            if (ProjectRepository.IsInitialized(folder))
            {
                var repository = new ProjectRepository(folder);
                read = (repository.LoadManifest().Title, repository.ListCharacters());
            }
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
        }
        _otherComics[folder] = read;
        return read;
    }

    private static bool SameFolder(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

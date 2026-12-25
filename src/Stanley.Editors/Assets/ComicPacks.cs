using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>A pack as the pickers in a comic offer it: what Add all would bring, and whether anything is left to bring.</summary>
/// <param name="Contents">"2 characters, 1 group", and how many of them the comic has already.</param>
/// <param name="Previews">The first few things in it, drawn small beside its name.</param>
public sealed record PackChoice(AssetPack Pack, string Contents, IReadOnlyList<PackPreview> Previews, string Tip, ICommand AddCommand)
{
    public string Name => Pack.Name;
}

/// <summary>One of a pack's things, drawn small: a character or an object group.</summary>
public sealed record PackPreview(CharacterDefinition? Character, ObjectGroup? Group)
{
    public bool IsCharacter => Character != null;
    public bool IsGroup => Group != null;
}

/// <summary>
/// My Assets' packs and the open comic (docs/asset-packs.md §6.2): adding everything in one,
/// keeping several things as one, and what the right-click menus need to put a kept thing in
/// one. Making and sorting packs happens on File › My Assets
/// (<see cref="MyAssetsPageViewModel"/>). A comic never records which packs its things came from.
/// </summary>
public sealed class ComicPacks(MyAssetsLibrary library, EditorHistory history, PageNavigatorViewModel navigator, CharacterLibraryViewModel characters) : ObservableObject
{
    private const int PreviewCount = 4;

    /// <summary>
    /// The packs with something in them a comic can take, by name. Only what a comic has a list
    /// or a page of counts (<see cref="GoesInAComic"/>). Worked out when
    /// asked, so the pickers call <see cref="Refresh"/> as they open.
    /// </summary>
    public IReadOnlyList<PackChoice> Choices => library.Packs().Select(ChoiceOf).OfType<PackChoice>().ToList();

    public bool HasChoices => library.Packs().Any(pack => pack.Members.Any(m => GoesInAComic(m.Kind) && library.Has(m)));

    /// <summary>Whether adding something of this kind to a comic does anything. The rest are picked on a character or panel, from galleries that list every kept one already.</summary>
    internal static bool GoesInAComic(AssetKind kind) => kind is AssetKind.Character or AssetKind.ObjectGroup;

    public void Refresh()
    {
        OnPropertyChanged(nameof(Choices));
        OnPropertyChanged(nameof(HasChoices));
    }

    private PageEditorViewModel Page => navigator.CurrentPage.Editor;

    private PackChoice? ChoiceOf(AssetPack pack)
    {
        var (people, groups) = In(pack.Members);
        var total = people.Count + groups.Count;
        if (total == 0)
            return null;
        var (newPeople, newGroups) = (people.Where(c => !HasCharacter(c.Id)).ToList(), groups.Where(g => !HasGroup(g.Id)).ToList());
        var here = total - newPeople.Count - newGroups.Count;
        var canPlace = Page.Working.PanelOrder.Count > 0;
        var tip = here == total ? T("This comic has everything in it already")
            : newGroups.Count == 0 ? T("Add {0} to this comic's characters", Contents(newPeople.Count, 0))
            : newPeople.Count == 0 ? T("Put {0} in the selected panel", Contents(0, newGroups.Count))
            : T("Add {0} to this comic's characters, and put {1} in the selected panel", Contents(newPeople.Count, 0), Contents(0, newGroups.Count));
        return new PackChoice(pack,
            here == 0 ? Contents(people.Count, groups.Count) : here == total ? T("{0} - all in this comic", Contents(people.Count, groups.Count)) : T("{0} - {1} already in this comic", Contents(people.Count, groups.Count), here),
            people.Select(c => new PackPreview(c, null)).Concat(groups.Select(g => new PackPreview(null, g))).Take(PreviewCount).ToList(),
            tip,
            new RelayCommand(() => AddAll(pack.Id), () => newPeople.Count > 0 || newGroups.Count > 0 && canPlace));
    }

    private (IReadOnlyList<CharacterDefinition> Characters, IReadOnlyList<ObjectGroup> Groups) In(IReadOnlyList<AssetPackMember> members)
    {
        var people = members.Where(m => m.Kind == AssetKind.Character)
            .Select(m => library.Kept(CharacterId.FromValue(m.Id))?.Character).OfType<CharacterDefinition>()
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        var groups = members.Where(m => m.Kind == AssetKind.ObjectGroup)
            .Select(m => library.Kept(ObjectGroupId.FromValue(m.Id))?.Group).OfType<ObjectGroup>()
            .OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return (people, groups);
    }

    private bool HasCharacter(CharacterId id) => characters.Items.Any(i => i.Id == id);

    // By what's on this issue's pages, not by the comic's objects/ copies: those stay behind when a group is deleted.
    private bool HasGroup(ObjectGroupId id)
    {
        bool Shows(PanelElement element) => element is GroupElement group && (group.SourceId == id || group.Children.Any(Shows));
        return navigator.AllPages.Any(page => page.Editor.Working.Panels.Values.Any(panel => panel.Elements.Any(Shows)));
    }

    /// <summary>
    /// Everything in a pack the comic hasn't got yet, as one undo step: characters join the
    /// Characters pane, object groups go side by side in the selected panel. The pack as it's
    /// in My Assets now, so a picker left open can't add a stale one.
    /// </summary>
    public void AddAll(AssetPackId id)
    {
        if (library.Packs().FirstOrDefault(p => p.Id == id) is not { } pack)
            return;
        AddAll(pack.Name, pack.Members);
    }

    /// <summary>The same for any things in My Assets - what just came from a shared file.</summary>
    /// <param name="name">What they're called together, in the undo step and the note.</param>
    /// <returns>How many went in; the comic has the others already, or no panel to put a group in.</returns>
    public int AddAll(string name, IReadOnlyList<AssetPackMember> members)
    {
        var (people, groups) = In(members);
        people = people.Where(c => !HasCharacter(c.Id)).ToList();
        groups = groups.Where(g => !HasGroup(g.Id)).ToList();
        if (people.Count + groups.Count == 0)
            return 0;

        var page = Page;
        var placed = 0;
        using (history.Group($"Add \"{name}\"", groups.Count > 0 ? page : characters))
        {
            foreach (var character in people)
                characters.AddFromGallery(new CharacterChoice(character, FromOtherComic: false));
            if (groups.Count > 0)
            {
                navigator.Reveal(navigator.CurrentPage); // a character may be open over it
                placed = page.InsertObjectGroups(groups);
            }
        }
        if (people.Count + placed > 0)
            library.Announce(T("{0} added to this comic", name), undo: null); // the comic's own Undo does that
        Refresh();
        return people.Count + placed;
    }

    // ---------------------------------------------------------------- keeping several things as a pack

    /// <summary>Every character in the comic, kept as a pack (<see cref="Keep"/>).</summary>
    public AssetPack? KeepAllCharacters(AssetPackId? into = null) => Keep(characters.Items.ToList(), null, [], into);

    /// <summary>The characters and groups selected on <paramref name="page"/>, kept as a pack (<see cref="Keep"/>).</summary>
    public AssetPack? KeepSelection(PageEditorViewModel page, AssetPackId? into = null)
    {
        var (people, groups) = page.KeepableSelection();
        return Keep(characters.Items.Where(i => people.Contains(i.Id)).ToList(), page, groups, into);
    }

    /// <summary>What <see cref="Keep"/> calls a pack of its own: after the comic, or "New pack" while that has no name.</summary>
    public string NewPackName => library.NextPackName(ComicName ?? T("New pack"));

    /// <summary>The comic's name; null while it has none of its own.</summary>
    internal string? ComicName =>
        navigator.Fields?.Title is { } title && !string.IsNullOrWhiteSpace(title) && title != ComicProject.UntitledTitle ? title.Trim() : null;

    /// <summary>
    /// Keeps what isn't in My Assets yet, and lists it all in one pack: a new one, or
    /// <paramref name="into"/>. Something kept before goes in as it is there, even if it was
    /// changed here since - which of the two to have is a question of its own (§6.4). One undo
    /// step for what the comic records, and one Undo in the note for My Assets. Null if nothing
    /// was put in a pack: a problem is told, and what was kept before it stays kept.
    /// </summary>
    private AssetPack? Keep(IReadOnlyList<CharacterItem> people, PageEditorViewModel? page, IReadOnlyList<GroupElement> groups, AssetPackId? into)
    {
        var members = new List<AssetPackMember>();
        var undos = new List<Action>(); // of My Assets
        var records = new List<Func<Action>>(); // of the comic: each does its record and gives what takes it back
        var allUndoable = true;
        AssetPack? pack = null;

        void Wrote(Action? undo)
        {
            if (undo is null)
                allUndoable = false;
            else
                undos.Add(undo);
        }

        // Files first, together, and what the comic records about them after: each change of My Assets has every comic compare again.
        bool WriteAll()
        {
            foreach (var item in people)
            {
                if (library.Kept(item.Id) is null)
                {
                    if (characters.WriteToMyAssets(item) is not { } written)
                        return false;
                    Wrote(written.Undo);
                    records.Add(() => characters.RecordKept(item, written.Kept));
                }
                members.Add(new AssetPackMember(AssetKind.Character, item.Id.Value));
            }
            foreach (var group in groups)
            {
                if (group.SourceId is { } source && library.Kept(source) != null)
                {
                    members.Add(new AssetPackMember(AssetKind.ObjectGroup, source.Value));
                    continue;
                }
                if (page?.SelectedPanelId is not { } panelId || page.WriteToMyAssets(group) is not { } written)
                    return false;
                Wrote(written.Undo);
                records.Add(() => page.RecordKept(panelId, group, written.Kept));
                members.Add(new AssetPackMember(AssetKind.ObjectGroup, written.Kept.Id.Value));
            }
            return true;
        }

        var name = NewPackName;
        library.Batch(() =>
        {
            if (!WriteAll())
                return;
            Try(() =>
            {
                if (into is { } id)
                {
                    pack = library.Packs().FirstOrDefault(p => p.Id == id);
                    if (pack != null && library.AddToPack(id, members) is { } takeOut)
                        undos.Add(takeOut);
                }
                else
                {
                    pack = library.NewPack(name, members, out var undo);
                    undos.Add(undo);
                }
            });
        });

        object source = groups.Count > 0 ? page! : characters;
        var forgets = new List<Action>();
        using (history.Group("Keep in My Assets", source))
            forgets.AddRange(records.Select(record => record()));
        if (pack is null)
            return null;

        var contents = Contents(members.Count(m => m.Kind == AssetKind.Character), members.Distinct().Count(m => m.Kind == AssetKind.ObjectGroup));
        library.Announce(into is null ? T("{0} saved to My Assets", pack.Name) : T("{0} put in {1}", contents, pack.Name), !allUndoable || undos.Count == 0 ? null : () =>
        {
            library.Batch(() =>
            {
                foreach (var undo in Enumerable.Reverse(undos))
                    undo();
            });
            using (history.Group("Take back from My Assets", source))
                foreach (var forget in Enumerable.Reverse(forgets))
                    forget();
        });
        return pack;
    }

    // ---------------------------------------------------------------- one kept thing in and out of packs

    /// <summary>Every pack, for a menu to list; empty for someone who has none, who is then shown nothing about them.</summary>
    public IReadOnlyList<AssetPack> All => library.Packs();

    public bool Has(AssetPackMember member) => library.Has(member);

    /// <summary>Puts a kept thing in a pack, or takes it out if it's in it; the note that comes up can take that back.</summary>
    public void Toggle(AssetPackId id, AssetPackMember member, string name) => Try(() =>
    {
        if (library.Packs().FirstOrDefault(p => p.Id == id) is not { } pack)
            return;
        var takeOut = pack.Members.Contains(member);
        if ((takeOut ? library.TakeOutOfPack(id, [member]) : library.AddToPack(id, [member])) is { } undo)
            library.Announce(takeOut ? T("{0} taken out of {1}", name, pack.Name) : T("{0} put in {1}", name, pack.Name), undo);
    });

    /// <summary>A pack of its own for a kept thing, to be filled and named on File › My Assets.</summary>
    public void PutInNewPack(AssetPackMember member, string name) => Try(() =>
    {
        var pack = library.NewPack(T("New pack"), [member], out var undo);
        library.Announce(T("{0} put in {1}", name, pack.Name), undo);
    });

    private void Try(Action write)
    {
        try
        {
            write();
        }
        catch (Exception e) when (MyAssetsLibrary.IsUnreadable(e))
        {
            characters.ReportKeepFailed(T("Couldn't change My Assets: {0}", e.Message));
        }
    }

    /// <summary>"2 characters, 1 group" - leaving out what there's none of.</summary>
    internal static string Contents(int characters, int groups) => string.Join(", ", new[]
    {
        characters == 0 ? null : Tn(characters, "{0} character", "{0} characters"), groups == 0 ? null : Tn(groups, "{0} group", "{0} groups")
    }.OfType<string>());
}

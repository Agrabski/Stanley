using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.StickerLibrary;

namespace Stanley.Editors.Tests;

/// <summary>Packs of kept things (docs/asset-packs.md §10 slice 5): made and sorted on File › My Assets, filled from a comic, added to one in one go.</summary>
public sealed class AssetPacksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-packs-tests-" + Guid.NewGuid().ToString("N"));
    private readonly MyAssetsLibrary _library;

    public AssetPacksTests() => _library = new MyAssetsLibrary(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
        else if (File.Exists(_root))
            File.Delete(_root);
    }

    private CharacterDefinition Person(string name) => _library.KeepCharacter(CharacterDefinition.Create(name));

    private ObjectGroup Thing(string name) => _library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), name,
        [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name, TextStylePresets.Style(TextStylePreset.Caption))]));

    private ShapeAsset Shape(string name) => _library.KeepShape(name, ShapeLibrary.Instantiate(ShapeLibrary.All[0].Key));

    private static AssetPackMember Of(CharacterDefinition character) => new(AssetKind.Character, character.Id.Value);
    private static AssetPackMember Of(ObjectGroup group) => new(AssetKind.ObjectGroup, group.Id.Value);
    private static AssetPackMember Of(ShapeAsset shape) => new(AssetKind.Shape, shape.Id.Value);

    private AssetPack Pack(string name, params AssetPackMember[] members) => _library.NewPack(name, members, out _);

    private AssetPack Now(AssetPack pack) => _library.Packs().Single(p => p.Id == pack.Id);

    private static void Pick(MyAssetsPageViewModel page, string name) => page.Tiles.Single(t => t.Name == name).IsSelected = true;

    // ---------------------------------------------------------------- File › My Assets

    [Fact]
    public void Picks_stay_while_other_chips_are_looked_at_and_New_pack_saves_every_kind_in_one_file()
    {
        var (alice, rocket, star) = (Person("Alice"), Thing("Rocket"), Shape("Star"));
        Person("Bob");
        var page = new MyAssetsPageViewModel(_library);
        Assert.False(page.HasPacks);
        Assert.False(page.NewPackCommand.CanExecute(null));

        page.IsCharacters = true;
        Pick(page, "Alice");
        page.IsObjectGroups = true;
        Pick(page, "Rocket");
        page.IsShapes = true;
        Pick(page, "Star");
        Assert.Equal("3 selected", page.SelectionText);

        page.NewPackCommand.Execute(null);
        Assert.Equal("New pack", page.NewPackName);
        Assert.Empty(_library.Packs()); // nothing written until it's named
        page.NewPackName = "Space Cats crew";
        page.MakePackCommand.Execute(null);

        var pack = Assert.Single(_library.Packs());
        Assert.Equal("Space Cats crew", pack.Name);
        Assert.Equal(new[] { Of(alice), Of(rocket), Of(star) }.ToHashSet(), pack.Members.ToHashSet());
        Assert.False(page.HasSelection);
        // And it opens, to show what's in it.
        Assert.Equal(pack.Id, page.OpenPack!.Id);
        Assert.Equal(["Rocket", "Alice", "Star"], page.Tiles.Select(t => t.Name));
        Assert.Equal("Space Cats crew (3)", Assert.Single(page.Packs).Text);
        page.IsAll = true;
        Assert.False(page.HasOpenPack);
        Assert.Equal(4, page.Tiles.Count);
    }

    [Fact]
    public void Cancelling_a_new_packs_name_makes_nothing_and_keeps_the_picks()
    {
        Person("Alice");
        var page = new MyAssetsPageViewModel(_library);
        Pick(page, "Alice");
        page.NewPackCommand.Execute(null);
        page.CancelNewPackCommand.Execute(null);

        Assert.False(page.IsNamingPack);
        Assert.True(page.HasSelection);
        Assert.Empty(_library.Packs());
    }

    [Fact]
    public void Something_can_be_in_two_packs_and_comes_out_of_one_only()
    {
        var alice = Person("Alice");
        var (crew, heroes) = (Pack("Crew", Of(alice)), Pack("Heroes"));
        var page = new MyAssetsPageViewModel(_library);
        var tile = Assert.Single(page.Tiles);

        page.Toggle(heroes, page.MembersAt(tile));
        Assert.Equal([Of(alice)], Now(crew).Members);
        Assert.Equal([Of(alice)], Now(heroes).Members);

        page.Packs.Single(p => p.Id == crew.Id).IsOpen = true;
        Pick(page, "Alice");
        Assert.True(page.TakeOutOfPackCommand.CanExecute(null));
        page.TakeOutOfPackCommand.Execute(null);
        Assert.Empty(Now(crew).Members);
        Assert.Equal([Of(alice)], Now(heroes).Members);
        Assert.Single(_library.Characters());
        Assert.True(page.IsFilteredEmpty);
    }

    [Fact]
    public void A_right_click_or_drag_on_a_picked_tile_means_all_the_picked_ones_and_on_another_just_that()
    {
        var (alice, bob, rocket) = (Person("Alice"), Person("Bob"), Thing("Rocket"));
        var crew = Pack("Crew");
        var page = new MyAssetsPageViewModel(_library);
        Pick(page, "Alice");
        Pick(page, "Rocket");

        Assert.Equal([Of(bob)], page.MembersAt(page.Tiles.Single(t => t.Name == "Bob")));
        var dragged = AssetDrag.Read(AssetDrag.Write(page.MembersAt(page.Tiles.Single(t => t.Name == "Alice"))));
        page.PutIn(crew.Id, dragged);

        Assert.Equal(new[] { Of(alice), Of(rocket) }.ToHashSet(), Now(crew).Members.ToHashSet());
        Assert.False(page.HasSelection);
    }

    [Fact]
    public void Deleting_a_pack_asks_first_says_its_things_stay_and_keeps_them()
    {
        var alice = Person("Alice");
        Pack("Crew", Of(alice));
        var page = new MyAssetsPageViewModel(_library);
        page.Packs[0].IsOpen = true;

        page.DeletePackCommand.Execute(null);
        Assert.True(page.HasPendingRemoval);
        Assert.Contains("stays in My Assets", page.RemovalQuestion);
        Assert.Equal("Delete pack", page.ConfirmRemoveText);
        Assert.Single(_library.Packs());

        page.ConfirmRemoveCommand.Execute(null);
        Assert.Empty(_library.Packs());
        Assert.Single(_library.Characters());
        Assert.False(page.HasPendingRemoval);
        Assert.False(page.HasPacks);
        Assert.True(page.IsAll);
    }

    [Fact]
    public void Renaming_a_pack_keeps_what_is_in_it_and_removing_a_kept_thing_takes_it_out()
    {
        var alice = Person("Alice");
        var crew = Pack("Crew", Of(alice), Of(Thing("Rocket")));
        var page = new MyAssetsPageViewModel(_library);

        page.RenamePackCommand.Execute(page.Packs[0]);
        Assert.True(page.IsEditingPackName);
        page.OpenPackName = "Space Cats";
        Assert.Equal("Space Cats", Now(crew).Name);
        Assert.Equal(2, Now(crew).Members.Count);
        Assert.Equal("Space Cats", page.OpenPackName);

        page.RemoveCommand.Execute(page.Tiles.Single(t => t.Name == "Rocket"));
        page.ConfirmRemoveCommand.Execute(null);
        Assert.Equal([Of(alice)], Now(crew).Members);
    }

    [Fact]
    public void A_new_packs_name_is_never_one_a_pack_has()
    {
        Assert.Equal("New pack", Pack("New pack").Name);
        Assert.Equal("New pack 2", Pack("New pack").Name);
        Assert.Equal("New pack 3", _library.NextPackName("New pack"));
    }

    [Fact]
    public void Adding_to_a_pack_keeps_what_another_window_put_in_it_meanwhile()
    {
        var (alice, bob) = (Person("Alice"), Person("Bob"));
        var crew = Pack("Crew");
        Assert.Empty(Now(crew).Members); // read, and remembered
        new MyAssetsLibrary(_root).AddToPack(crew.Id, [Of(bob)]);

        _library.AddToPack(crew.Id, [Of(alice)]);

        Assert.Equal(2, Now(crew).Members.Count);
    }

    [Fact]
    public void A_My_Assets_that_cannot_be_written_says_so_and_one_that_is_missing_has_no_packs()
    {
        Assert.Empty(_library.Packs()); // no folder at all
        Person("Alice");
        var page = new MyAssetsPageViewModel(_library);
        Pick(page, "Alice");
        File.WriteAllText(Path.Combine(_root, "packs"), "in the way"); // so nothing can be written in packs/
        page.NewPackCommand.Execute(null);
        page.MakePackCommand.Execute(null);

        Assert.StartsWith("Couldn't change My Assets", page.Problem);
        Assert.Empty(_library.Packs());
    }

    // ---------------------------------------------------------------- in a comic

    private (EditorSession Session, PageEditorViewModel Page, ComicPacks Packs, EditorHistory History) Comic(string title = ComicProject.UntitledTitle)
    {
        var project = ComicProject.CreateNew();
        project.Title = title;
        var session = PageEditorHost.CreateWorkspace(project, _library);
        return (session, session.Navigator.CurrentPage.Editor, session.Characters.Packs!, session.Workspace.History);
    }

    [Fact]
    public void Add_all_brings_characters_and_groups_in_one_undo_step_leaving_what_the_comic_has()
    {
        var (alice, bob, rocket, planet) = (Person("Alice"), Person("Bob"), Thing("Rocket"), Thing("Planet"));
        Pack("Crew", Of(alice), Of(bob), Of(rocket), Of(planet), Of(Shape("Star")));
        var (session, page, packs, history) = Comic();
        session.Characters.RefreshGallery();
        session.Characters.AddFromGallery(session.Characters.GalleryMyAssets.Single(c => c.Name == "Alice"));

        var choice = Assert.Single(packs.Choices);
        Assert.Equal("2 characters, 2 groups - 1 already in this comic", choice.Contents);
        choice.AddCommand.Execute(null);

        Assert.Equal(["Alice", "Bob"], session.Characters.Items.Select(i => i.Name));
        Assert.All(session.Characters.Items, i => Assert.True(i.IsKept));
        var panel = page.Working.Panels[page.Working.PanelOrder[0]];
        var placed = panel.Elements.OfType<GroupElement>().ToList();
        Assert.Equal(new[] { rocket.Id, planet.Id }.ToHashSet(), placed.Select(g => g.SourceId!.Value).ToHashSet());
        var (a, b) = (PanelElements.Bounds(placed[0]), PanelElements.Bounds(placed[1]));
        Assert.True(a.Right <= b.X || b.Right <= a.X, "side by side");
        Assert.Equal(2, page.SelectionCount);

        history.Undo();
        Assert.Equal(["Alice"], session.Characters.Items.Select(i => i.Name));
        Assert.Empty(page.Working.Panels[page.Working.PanelOrder[0]].Elements);
        history.Redo();
        Assert.Equal(2, session.Characters.Items.Count);

        // All there now: nothing to add, and it says so.
        choice = Assert.Single(packs.Choices);
        Assert.Contains("all in this comic", choice.Contents);
        Assert.False(choice.AddCommand.CanExecute(null));
    }

    [Fact]
    public void A_group_deleted_from_the_page_is_added_again()
    {
        Pack("Things", Of(Thing("Rocket")));
        var (_, page, packs, _) = Comic();
        packs.Choices[0].AddCommand.Execute(null);
        Assert.False(packs.Choices[0].AddCommand.CanExecute(null));

        page.DeleteSelection();

        Assert.True(packs.Choices[0].AddCommand.CanExecute(null));
    }

    [Fact]
    public void The_pickers_leave_out_packs_with_nothing_a_comic_can_take()
    {
        var (_, page, packs, _) = Comic();
        Assert.False(packs.HasChoices);
        Assert.True(page.HasNothingToInsertFromMyAssets);
        Pack("Shapes", Of(Shape("Star")));
        Pack("Gone", new AssetPackMember(AssetKind.Character, "abcdefgh"));
        Assert.False(packs.HasChoices);
        Assert.Empty(packs.Choices);
        Pack("Crew", Of(Person("Alice")));
        Assert.True(packs.HasChoices);
        Assert.Equal("Crew", Assert.Single(packs.Choices).Name);
        Assert.False(page.HasNothingToInsertFromMyAssets);
    }

    [Fact]
    public void Keeping_every_character_makes_a_pack_named_after_the_comic_and_its_Undo_takes_all_of_it_back()
    {
        var (session, _, packs, history) = Comic("Space Cats");
        session.Characters.CreateCharacter();
        session.Characters.CreateCharacter();
        var kept = session.Characters.Items[0];
        session.Characters.KeepInMyAssets(kept);
        MyAssetsWrite? written = null;
        _library.Written += w => written = w;

        var pack = packs.KeepAllCharacters();

        Assert.Equal("Space Cats", pack!.Name);
        Assert.Equal(2, Now(pack).Members.Count);
        Assert.All(session.Characters.Items, i => Assert.Equal(KeptState.Kept, i.KeptState));
        Assert.Equal("Space Cats saved to My Assets", written!.Text);

        written.Undo!();
        Assert.Empty(_library.Packs());
        Assert.Equal(kept.Id, Assert.Single(_library.Characters()).Id); // that one was kept before
        Assert.Equal(KeptState.NotKept, session.Characters.Items[1].KeptState);

        // The comic's own undo has one step for the keeping (and one for taking it back).
        history.Undo();
        history.Undo();
        Assert.Null(session.Characters.Items[1].Editor.Committed.MyAssetsVersion);
        Assert.Equal(2, session.Characters.Items.Count);
    }

    [Fact]
    public void Keeping_every_character_never_overwrites_one_already_there()
    {
        var (session, _, packs, _) = Comic();
        session.Characters.CreateCharacter();
        session.Characters.CreateCharacter();
        var item = session.Characters.Items[0];
        session.Characters.KeepInMyAssets(item);
        session.Characters.EditCharacter(item.Id, "Rename", c => c with { Name = "Changed here" }, null);
        var crew = Pack("Crew");

        packs.KeepAllCharacters(into: crew.Id);

        Assert.Equal(2, Now(crew).Members.Count);
        Assert.DoesNotContain(_library.Characters(), c => c.Name == "Changed here");
        Assert.Equal(KeptState.ChangedHere, item.KeptState);
    }

    [Fact]
    public void A_character_and_a_group_selected_together_are_kept_as_a_pack()
    {
        var (session, page, packs, history) = Comic();
        var alice = session.Characters.CreateCharacter();
        var panel = page.Working.PanelOrder[0];
        page.InsertCharacter(alice.Id);
        page.InsertObjectGroup(new ObjectGroup(ObjectGroupId.New(), "Rocket",
            [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), "Zoom", TextStylePresets.Style(TextStylePreset.Caption))]));
        Assert.False(page.CanKeepAll); // one thing: that's plain Keep in My Assets
        page.ToggleSelect(panel, characterIndex: 0);
        Assert.True(page.CanKeepAll);
        Assert.True(page.HasMyAssetsProperties);
        Assert.Equal("Keep 1 character, 1 group", page.KeepAllText);

        var pack = packs.KeepSelection(page)!;

        Assert.Equal([AssetKind.ObjectGroup, AssetKind.Character], Now(pack).Members.Select(m => m.Kind));
        Assert.Single(_library.Characters());
        var group = Assert.Single(_library.ObjectGroups());
        Assert.Equal(group.Id, Assert.Single(page.Working.Panels[panel].Elements.OfType<GroupElement>()).SourceId);
        history.Undo();
        Assert.Null(session.Characters.Items[0].Editor.Committed.MyAssetsVersion);
        Assert.Single(session.Characters.Items);
    }

    [Fact]
    public void Putting_one_kept_character_in_a_pack_from_a_comic_can_be_undone_from_the_note()
    {
        var alice = Person("Alice");
        var crew = Pack("Crew");
        var (_, _, packs, _) = Comic();
        MyAssetsWrite? written = null;
        _library.Written += w => written = w;

        packs.Toggle(crew.Id, Of(alice), "Alice");
        Assert.Equal([Of(alice)], Now(crew).Members);
        Assert.Equal("Alice put in Crew", written!.Text);
        written.Undo!();
        Assert.Empty(Now(crew).Members);
    }

    [Fact]
    public void Keeping_everything_with_nowhere_to_write_gives_one_message_and_changes_nothing()
    {
        File.WriteAllText(_root, "a file where the folder should be");
        var (session, _, packs, history) = Comic();
        session.Characters.CreateCharacter();
        session.Characters.CreateCharacter();
        var problems = new List<string>();
        session.Characters.KeepFailed += problems.Add;

        Assert.Null(packs.KeepAllCharacters());

        Assert.Single(problems);
        Assert.All(session.Characters.Items, i => Assert.Null(i.Editor.Committed.MyAssetsVersion));
    }
}

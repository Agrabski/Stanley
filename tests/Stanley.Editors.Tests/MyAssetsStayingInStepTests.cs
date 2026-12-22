using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Storage;

namespace Stanley.Editors.Tests;

/// <summary>A comic's copies and My Assets staying in step (docs/asset-packs.md §10 slice 4): characters and object groups changed here, there or in both.</summary>
public sealed class MyAssetsStayingInStepTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-in-step-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string AssetsFolder => Path.Combine(_root, "My Assets");

    private MyAssetsLibrary NewLibrary() => new(AssetsFolder);

    private static EditorSession Session(MyAssetsLibrary library) => PageEditorHost.CreateWorkspace(ComicProject.CreateNew(), library);

    private static (CharacterLibraryViewModel Pane, CharacterItem Item, EditorHistory History) Pane(MyAssetsLibrary? library, CharacterDefinition character)
    {
        var history = new EditorHistory();
        var pane = new CharacterLibraryViewModel(history, [character]) { MyAssets = library };
        return (pane, pane.Items[0], history);
    }

    private static CharacterDefinition Skin(CharacterDefinition character, string hex) =>
        LookEditing.SetColor(character, CharacterDefinition.SkinSlot, ColorValue.FromHex(hex));

    private static void Edit(CharacterLibraryViewModel pane, CharacterItem item, string hex) =>
        pane.EditCharacter(item.Id, "Skin", c => Skin(c, hex), null);

    // ---------------------------------------------------------------- characters: every row of the table in docs/my-characters.md §6.3

    [Fact]
    public void Each_state_follows_from_what_changed_where()
    {
        var library = NewLibrary();
        var alice = CharacterDefinition.Create("Alice");
        var (pane, item, _) = Pane(library, alice);
        Assert.Equal(KeptState.NotKept, pane.KeptStateOf(item));
        Assert.False(item.ShowsMyAssetsBar);

        pane.KeepInMyAssets(item);
        Assert.Equal(KeptState.Kept, item.KeptState);
        Assert.True(item.ShowsStar);
        Assert.False(item.ShowsMyAssetsBar);

        library.KeepCharacter(Skin(alice, "#101010")); // another comic
        Assert.Equal(KeptState.ChangedInMyAssets, item.KeptState);
        Assert.False(item.ShowsStar);
        Assert.False(item.Update!.CanSave);
        Assert.Equal("Different: colors", item.Update.Detail);

        Edit(pane, item, "#202020");
        Assert.Equal(KeptState.ChangedInBoth, item.KeptState);
        Assert.True(item.Update!.CanSave);
        Assert.Contains("in this comic too", item.Update.Text);

        library.KeepCharacter(alice); // back to what it was: only this comic differs now
        Assert.Equal(KeptState.ChangedHere, item.KeptState);
        Assert.Null(item.Update);

        library.KeepCharacter(Skin(alice, "#202020")); // the same change made in both places
        Assert.Equal(KeptState.Kept, item.KeptState);

        library.RemoveCharacter(alice.Id);
        Assert.Equal(KeptState.NotKept, item.KeptState);
        Assert.False(item.ShowsStar);
    }

    [Fact]
    public void A_different_character_the_comic_never_followed_is_only_offered_in_the_menu()
    {
        var library = NewLibrary();
        var alice = CharacterDefinition.Create("Alice");
        library.KeepCharacter(alice);

        var (pane, item, _) = Pane(library, Skin(alice, "#303030"));

        Assert.Equal(KeptState.Different, pane.KeptStateOf(item));
        Assert.Null(item.Update);
        Assert.False(item.IsKept);
        Assert.False(item.ShowsMyAssetsBar);
    }

    [Fact]
    public void Updating_is_one_undo_step_and_undoing_it_offers_the_update_again()
    {
        var library = NewLibrary();
        var (pane, item, history) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        var before = item.Editor.Committed;
        library.KeepCharacter(Skin(before, "#101010") with { Name = "Alicia" });

        item.Update!.UpdateCommand.Execute(null);

        Assert.Equal("Alicia", item.Name);
        Assert.Equal("#101010", item.Editor.Committed.Skin.Hex);
        Assert.Equal(KeptState.Kept, item.KeptState);
        history.Undo();
        Assert.Equal(before, item.Editor.Committed);
        Assert.Equal(KeptState.ChangedInMyAssets, item.KeptState);
    }

    [Fact]
    public void Keep_as_is_leaves_the_character_alone_and_is_quiet_until_My_Assets_changes_again()
    {
        var library = NewLibrary();
        var (pane, item, history) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        var skin = item.Editor.Committed.Skin;
        library.KeepCharacter(Skin(item.Editor.Committed, "#101010"));

        item.Update!.KeepAsIsCommand.Execute(null);

        Assert.Equal(skin, item.Editor.Committed.Skin);
        Assert.Null(item.Update);
        Assert.False(item.IsAskingWhere);
        // The decision is in the comic, so opening it again doesn't bring it back...
        Assert.Null(Pane(library, pane.Snapshot()[0]).Item.Update);
        // ...but another change there does.
        library.KeepCharacter(Skin(item.Editor.Committed, "#444444"));
        Assert.NotNull(item.Update);
        library.KeepCharacter(Skin(item.Editor.Committed, "#101010"));
        history.Undo();
        Assert.NotNull(item.Update);
    }

    [Fact]
    public void Updating_keeps_a_look_an_issue_uses_and_what_a_single_panel_wears()
    {
        var hat = StickerLibrary.StickerLibrary.Find(StickerLibrary.StickerLibrary.DefaultFace[0])!.Instantiate();
        var alice = CharacterDefinition.Create("Alice");
        var (withLooks, used) = LookEditing.NewLook(alice, "Winter");
        (withLooks, _) = LookEditing.NewLook(withLooks, "Unused");
        var here = withLooks with { Wardrobe = new Wardrobe(new Dictionary<StickerId, StickerAsset> { [hat.Id] = hat }, withLooks.Wardrobe.Tiles) };
        var overrides = new CharacterInstanceOverrides(new SortedDictionary<string, IReadOnlyList<StickerId>> { [hat.Sticker.Slot] = [hat.Id] }, null, null);
        var instance = new CharacterInstance(here.Id, new CharacterPlacement(new Point2D(0, 0), 60, false), null, new PoseData(ViewAngle.Front, [], []), overrides);

        var updated = AssetSync.Update(here, Skin(alice, "#101010"), new CharacterUses(new HashSet<CharacterRevisionId> { used }, [instance]));

        Assert.Equal("#101010", updated.Skin.Hex);
        Assert.Equal(used, Assert.Single(updated.Revisions).Key);
        Assert.NotNull(updated.Wardrobe.Find(hat.Id));

        Assert.Empty(AssetSync.Update(here, alice, CharacterUses.None).Revisions);
        // A part of the comic that can't be read might use anything.
        Assert.Equal(2, AssetSync.Update(here, alice, CharacterUses.None with { IsComplete = false }).Revisions.Count);
    }

    // ---------------------------------------------------------------- just here, or everywhere

    [Fact]
    public void The_first_change_to_a_matching_character_asks_where_once()
    {
        var library = NewLibrary();
        var (pane, item, _) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);

        Edit(pane, item, "#101010");
        Assert.True(item.IsAskingWhere);
        Assert.False(item.IsChangedJustHere);

        item.JustHereCommand.Execute(null);
        Assert.False(item.IsAskingWhere);
        Assert.True(item.IsChangedJustHere);
        Assert.NotEqual("#101010", Assert.Single(library.Characters()).Skin.Hex);
        pane.SaveEverywhere();
        Assert.NotEqual("#101010", Assert.Single(library.Characters()).Skin.Hex);

        item.SaveToMyAssetsCommand.Execute(null);
        Assert.Equal("#101010", Assert.Single(library.Characters()).Skin.Hex);
        Edit(pane, item, "#202020");
        Assert.False(item.IsAskingWhere);

        // A comic opened with a character already changed just there isn't asked about either.
        Assert.False(Pane(library, pane.Snapshot()[0]).Item.IsAskingWhere);
    }

    [Fact]
    public void Everywhere_writes_now_and_at_each_save_until_stopped_and_follows_undo()
    {
        var library = NewLibrary();
        var (pane, item, history) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        string Kept() => Assert.Single(library.Characters()).Skin.Hex;

        Edit(pane, item, "#101010");
        item.EverywhereCommand.Execute(null);
        Assert.Equal("#101010", Kept());
        Assert.True(item.IsChangingEverywhere);

        Edit(pane, item, "#202020");
        Assert.Equal("#101010", Kept()); // not at every step of a drag
        pane.SaveEverywhere();
        Assert.Equal("#202020", Kept());
        Assert.Equal(KeptState.Kept, item.KeptState);
        Assert.Equal(AssetFingerprint.CharacterFingerprint(Assert.Single(library.Characters())), pane.Snapshot()[0].MyAssetsVersion);

        history.Undo(); // a change of its own to send there, not a newer version found there
        Assert.Equal(KeptState.ChangedHere, item.KeptState);
        pane.SaveEverywhere();
        Assert.Equal("#101010", Kept());

        item.StopEverywhereCommand.Execute(null);
        Edit(pane, item, "#303030");
        pane.SaveEverywhere();
        Assert.Equal("#101010", Kept());
    }

    [Fact]
    public void Everywhere_never_writes_over_a_change_made_there_by_something_else()
    {
        var library = NewLibrary();
        var (pane, item, _) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        Edit(pane, item, "#101010");
        item.EverywhereCommand.Execute(null);
        Edit(pane, item, "#202020");

        NewLibrary().KeepCharacter(Skin(item.Editor.Committed, "#999999") with { Name = "From another window" });
        pane.SaveEverywhere();

        Assert.Equal("From another window", Assert.Single(library.Characters()).Name);
        Assert.Equal(KeptState.ChangedInBoth, item.KeptState);
        Assert.NotNull(item.Update);
    }

    [Fact]
    public void Undo_on_the_note_puts_My_Assets_back_and_the_comic_with_it()
    {
        var library = NewLibrary();
        MyAssetsWrite? written = null;
        library.Written += w => written = w;
        var (pane, item, _) = Pane(library, CharacterDefinition.Create("Alice"));

        pane.KeepInMyAssets(item);
        written!.Undo!();
        Assert.Empty(library.Characters());
        Assert.Equal(KeptState.NotKept, item.KeptState);
        Assert.Null(item.Editor.Committed.MyAssetsVersion);

        pane.KeepInMyAssets(item);
        var original = item.Editor.Committed.Skin;
        Edit(pane, item, "#101010");
        pane.KeepInMyAssets(item);
        written.Undo!();
        Assert.Equal(original, Assert.Single(library.Characters()).Skin);
        Assert.Equal("#101010", item.Editor.Committed.Skin.Hex);
        Assert.Equal(KeptState.ChangedHere, item.KeptState);

        item.EverywhereCommand.Execute(null);
        written.Undo!();
        Assert.Equal(original, Assert.Single(library.Characters()).Skin);
        Assert.False(item.IsChangingEverywhere);
        Assert.Equal(KeptState.ChangedHere, item.KeptState);
    }

    // ---------------------------------------------------------------- the folder

    [Fact]
    public async Task A_change_made_outside_is_noticed_when_looked_for()
    {
        var library = NewLibrary();
        var (pane, item, _) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        var changes = 0;
        library.Changed += () => changes++;
        await library.CheckForChangesAsync();
        Assert.Equal(0, changes);

        NewLibrary().KeepCharacter(Skin(item.Editor.Committed, "#101010"));
        Assert.Null(item.Update);
        await library.CheckForChangesAsync();

        Assert.NotNull(item.Update);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task With_the_folder_gone_a_kept_character_is_just_a_character()
    {
        var library = NewLibrary();
        var (pane, item, _) = Pane(library, CharacterDefinition.Create("Alice"));
        pane.KeepInMyAssets(item);
        var version = item.Editor.Committed.MyAssetsVersion;

        Directory.Move(AssetsFolder, AssetsFolder + " elsewhere");
        await library.CheckForChangesAsync();
        Assert.Equal(KeptState.NotKept, pane.KeptStateOf(item));
        Assert.False(item.ShowsMyAssetsBar);
        Assert.Equal(version, item.Editor.Committed.MyAssetsVersion); // and it's remembered for when it's back
        Assert.False(Directory.Exists(AssetsFolder));

        library.MoveTo(AssetsFolder + " elsewhere");
        Assert.Equal(KeptState.Kept, pane.KeptStateOf(item));
    }

    [Fact]
    public void Things_only_tried_on_are_no_change()
    {
        var library = NewLibrary();
        var face = StickerLibrary.StickerLibrary.Find(StickerLibrary.StickerLibrary.DefaultFace[0])!.Instantiate();
        var alice = CharacterDefinition.Create("Alice");
        var tried = alice with { Wardrobe = new Wardrobe(new Dictionary<StickerId, StickerAsset> { [face.Id] = face }, alice.Wardrobe.Tiles) };
        var (pane, item, _) = Pane(library, tried);
        pane.KeepInMyAssets(item);

        // The comic saved, which leaves such things out, and opened again.
        var comic = ComicProject.CreateNew();
        var folder = Path.Combine(_root, "comic");
        comic.SaveAs(folder, comic.Pages.Select(p => (p.Id, p.Document)).ToList(), characters: pane.Snapshot());
        var (reopened, again, _) = Pane(library, Assert.Single(ComicProject.Open(folder).Characters));

        Assert.Empty(again.Editor.Committed.Wardrobe.Stickers);
        Assert.Equal(KeptState.Kept, reopened.KeptStateOf(again));
    }

    // ---------------------------------------------------------------- object groups

    private static GroupElement SelectedGroup(PageEditorViewModel editor) => Assert.IsType<GroupElement>(editor.SelectedElement);

    /// <summary>Two rectangles grouped and selected on the first panel.</summary>
    private static PanelId MakeGroup(PageEditorViewModel editor)
    {
        var panel = editor.Working.PanelOrder[0];
        editor.Tool = PageEditorTool.Rectangle;
        foreach (var (x, y) in new[] { (30.0, 30.0), (50.0, 45.0) })
        {
            editor.BeginDrawShape(panel);
            editor.UpdateDrawShape(new Point2D(x, y), new Point2D(x + 17.3, y + 11.7));
            editor.CommitDrawShape();
        }
        editor.Tool = PageEditorTool.Select;
        editor.SelectElement(panel, 0);
        editor.ToggleSelect(panel, elementIndex: 1);
        editor.GroupSelectionCommand.Execute(null);
        return panel;
    }

    private static ObjectGroup Recolored(ObjectGroup group, string hex) =>
        group with { Children = [.. group.Children.Select(c => c is ShapeElement s ? s with { Style = s.Style with { Fill = ColorValue.FromHex(hex) } } : c)] };

    private static void Resize(PageEditorViewModel editor, double sx, double sy)
    {
        var (panel, index) = (editor.SelectedPanelId!.Value, editor.SelectedElementIndex);
        var box = PanelElements.Bounds(editor.SelectedElement!);
        editor.BeginResizeElement(panel, index);
        editor.UpdateResizeElement(panel, index, new Rect2D(box.X, box.Y, box.Width * sx, box.Height * sy));
        editor.EndGesture(commit: true);
        editor.SelectElement(panel, index);
    }

    [Fact]
    public void Putting_a_kept_group_somewhere_else_bigger_turned_or_behind_is_no_change()
    {
        var editor = Session(NewLibrary()).Navigator.CurrentPage.Editor;
        var panel = MakeGroup(editor);
        editor.SelectedRotation = 15; // turned already when it's kept
        editor.KeepGroupInMyAssets();
        Assert.True(editor.IsSelectedGroupKept);

        Resize(editor, 1.37, 1.37);
        editor.SelectedRotation = 15;
        editor.NudgeSelection(3.21, -1.234);
        editor.SetElementLayer(panel, editor.SelectedElementIndex, SelectedGroup(editor).Layer == ElementLayer.Foreground ? ElementLayer.Background : ElementLayer.Foreground);
        Assert.Equal(KeptState.Kept, editor.SelectedGroupKeptState());

        Resize(editor, 1.5, 1);
        Assert.Equal(KeptState.ChangedHere, editor.SelectedGroupKeptState());
        Assert.True(editor.IsSelectedGroupChangedHere);
    }

    [Fact]
    public void A_group_shrunk_to_fit_its_panel_as_it_is_inserted_still_matches()
    {
        var library = NewLibrary();
        var big = new ShapeElement(ElementId.New(), ElementLayer.Foreground, PanelShapes.Rectangle(new Rect2D(0, 0, 900, 300)).Anchors, true, new ShapeStyle(ColorValue.FromHex("#000000"), null, 0.5));
        var note = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 10, 333, 100), "Zoom", new TextStyle(20, ColorValue.FromHex("#000000")));
        var kept = library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), "Rocket", [big, note]));
        var editor = Session(library).Navigator.CurrentPage.Editor;

        Assert.True(editor.InsertObjectGroup(kept));

        Assert.True(PanelElements.Bounds(editor.SelectedElement!).Width < 300);
        Assert.Equal(KeptState.Kept, editor.SelectedGroupKeptState());
    }

    [Fact]
    public void Updating_a_group_keeps_its_spot_size_and_turn_and_undoes_in_one_step()
    {
        var library = NewLibrary();
        var session = Session(library);
        var editor = session.Navigator.CurrentPage.Editor;
        var panel = MakeGroup(editor);
        var kept = editor.KeepGroupInMyAssets()!;
        Resize(editor, 1.5, 1.5);
        editor.SelectedRotation = 30;
        var before = SelectedGroup(editor);

        library.KeepObjectGroup(Recolored(kept, "#ff0000"));
        Assert.True(editor.HasSelectedGroupUpdate);
        Assert.False(editor.SelectedGroupUpdate!.CanSave);
        editor.SelectedGroupUpdate.UpdateCommand.Execute(null);

        var after = SelectedGroup(editor);
        Assert.Equal(before.Id, after.Id);
        Assert.Equal(30, after.Rotation);
        var (was, now) = (PanelElements.Bounds(before), PanelElements.Bounds(after));
        Assert.Equal(was.MidX, now.MidX, 2);
        Assert.Equal(was.Width, now.Width, 2);
        Assert.All(after.Children, c => Assert.Equal("#ff0000", ((ShapeElement)c).Style.Fill?.Hex));
        Assert.Equal(after.Children.Count, after.Children.Select(c => c.Id).Distinct().Count());
        Assert.True(editor.IsSelectedGroupKept);

        session.Workspace.History.Undo();
        Assert.Same(before, editor.Working.Panels[panel].Elements[0]);
        editor.SelectElement(panel, 0);
        Assert.True(editor.HasSelectedGroupUpdate); // each copy knows for itself which version it matched
    }

    [Fact]
    public void Renaming_a_group_in_My_Assets_is_no_update()
    {
        var library = NewLibrary();
        var session = Session(library);
        var editor = session.Navigator.CurrentPage.Editor;
        MakeGroup(editor);
        var kept = editor.KeepGroupInMyAssets()!;
        using var updates = new MyAssetsUpdates(session, library);

        library.RenameObjectGroup(kept.Id, "Rocket");
        Assert.True(editor.IsSelectedGroupKept);
        Resize(editor, 2, 1);
        Assert.Equal(KeptState.ChangedHere, editor.SelectedGroupKeptState());
        Assert.False(updates.HasItems);
    }

    [Fact]
    public void Everything_updated_is_listed_once_and_updates_everywhere_in_the_issue_as_one_step()
    {
        var library = NewLibrary();
        var alice = CharacterDefinition.Create("Alice");
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew(), library);
        library.KeepCharacter(alice);
        session.Characters.RefreshGallery();
        session.Characters.AddFromGallery(session.Characters.GalleryMyAssets[0]);
        var editor = session.Navigator.CurrentPage.Editor;
        MakeGroup(editor);
        var kept = editor.KeepGroupInMyAssets()!;
        editor.Duplicate();
        session.Navigator.AddPageCommand.Execute(null);
        var second = session.Navigator.CurrentPage.Editor;
        Assert.NotSame(editor, second);
        second.InsertObjectGroup(kept);
        using var updates = new MyAssetsUpdates(session, library);
        Assert.False(updates.HasItems);

        library.KeepCharacter(Skin(alice, "#101010"));
        library.KeepObjectGroup(Recolored(kept, "#ff0000"));
        Assert.Equal(["Alice", kept.Name], updates.Items.Select(i => i.Name));
        Assert.Contains("3 places", updates.Items[1].Detail);

        updates.Items[1].UpdateCommand.Execute(null);
        Assert.Equal("Alice", Assert.Single(updates.Items).Name);
        IEnumerable<ShapeElement> Shapes() => new[] { editor, second }.SelectMany(e => e.Working.Panels.Values).SelectMany(p => p.Elements).Cast<GroupElement>().SelectMany(g => g.Children).Cast<ShapeElement>();
        Assert.Equal(6, Shapes().Count(s => s.Style.Fill?.Hex == "#ff0000"));

        session.Workspace.History.Undo();
        Assert.Equal(2, updates.Items.Count);
        Assert.DoesNotContain(Shapes(), s => s.Style.Fill?.Hex == "#ff0000");

        updates.Items[1].KeepAsIsCommand.Execute(null);
        updates.Items[0].KeepAsIsCommand.Execute(null);
        Assert.False(updates.HasItems);
        Assert.DoesNotContain(Shapes(), s => s.Style.Fill?.Hex == "#ff0000");
    }

    [Fact]
    public void Taking_a_kept_group_apart_and_grouping_it_again_is_a_change_to_it_not_a_new_group()
    {
        var library = NewLibrary();
        var editor = Session(library).Navigator.CurrentPage.Editor;
        var panel = MakeGroup(editor);
        var kept = editor.KeepGroupInMyAssets()!;

        editor.UngroupSelectionCommand.Execute(null);
        editor.SelectElement(panel, 1);
        editor.NudgeSelection(8, 0);
        editor.ToggleSelect(panel, elementIndex: 0);
        editor.GroupSelectionCommand.Execute(null);

        Assert.Equal(kept.Id, SelectedGroup(editor).SourceId);
        Assert.Equal(KeptState.ChangedHere, editor.SelectedGroupKeptState());
        editor.KeepGroupInMyAssetsCommand.Execute(null);
        Assert.Single(library.ObjectGroups());
        Assert.True(editor.IsSelectedGroupKept);

        editor.KeepGroupAsNewCommand.Execute(null);
        Assert.Equal(2, library.ObjectGroups().Count);
        Assert.NotEqual(kept.Id, SelectedGroup(editor).SourceId);
    }

    [Fact]
    public void Undo_on_the_note_forgets_a_group_kept_for_the_first_time()
    {
        var library = NewLibrary();
        MyAssetsWrite? written = null;
        library.Written += w => written = w;
        var editor = Session(library).Navigator.CurrentPage.Editor;
        MakeGroup(editor);
        editor.KeepGroupInMyAssets();

        written!.Undo!();

        Assert.Empty(library.ObjectGroups());
        Assert.Null(SelectedGroup(editor).SourceId);
        Assert.True(editor.IsSelectedGroupNotKept);
    }

    [Fact]
    public void A_kept_plant_comes_back_with_its_recipe_and_reshuffling_it_is_a_change()
    {
        var library = NewLibrary();
        var editor = Session(library).Navigator.CurrentPage.Editor;
        editor.InsertGeneratedCommand.Execute(editor.PlantChoices[0]);
        var recipe = SelectedGroup(editor).Recipe;
        editor.KeepGroupInMyAssets();

        var other = Session(library).Navigator.CurrentPage.Editor;
        Assert.True(other.InsertObjectGroup(Assert.Single(NewLibrary().ObjectGroups())));
        Assert.Equal(recipe, SelectedGroup(other).Recipe);
        Assert.Equal(KeptState.Kept, other.SelectedGroupKeptState());

        other.ShuffleGeneratedCommand.Execute(null);
        Assert.Equal(KeptState.ChangedHere, other.SelectedGroupKeptState());
        other.UpdateGroupFromMyAssetsCommand.Execute(null);
        Assert.Equal(recipe, SelectedGroup(other).Recipe);
        Assert.Equal(KeptState.Kept, other.SelectedGroupKeptState());
    }
}

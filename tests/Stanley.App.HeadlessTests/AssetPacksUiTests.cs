using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.StickerLibrary;

namespace Stanley.App.HeadlessTests;

/// <summary>Packs in the window (docs/asset-packs.md §10 slice 5): made by clicking and dragging on File › My Assets, added from both layouts' pickers.</summary>
[Collection("Page Editor Tests")]
public sealed class AssetPacksUiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stanley-packs-ui-" + Guid.NewGuid().ToString("N"));
    private readonly MyAssetsLibrary _library;

    public AssetPacksUiTests()
    {
        _library = new MyAssetsLibrary(_folder);
        foreach (var name in new[] { "Alice", "Bob" })
        {
            var character = CharacterDefinition.Create(name);
            foreach (var key in StickerLibrary.StickerLibrary.DefaultFace)
                character = LookEditing.Wear(character, StickerLibrary.StickerLibrary.Find(key)!.Instantiate());
            _library.KeepCharacter(character);
        }
        foreach (var name in new[] { "Rocket", "Planet" })
            _library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), name,
                [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 40, 20), name, TextStylePresets.Style(TextStylePreset.Caption))]));
        _library.KeepShape("Star", ShapeLibrary.Instantiate(ShapeLibrary.All[0].Key));
    }

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        Directory.Delete(_folder, recursive: true);
    }

    private static T Named<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static Point Middle(Control control, Visual root) => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root)!.Value;

    private static void Click(Control control)
    {
        var root = TopLevel.GetTopLevel(control)!;
        var at = Middle(control, root);
        root.MouseMove(at);
        root.MouseDown(at, MouseButton.Left);
        root.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private MainWindow Open(InterfaceLayout layout = InterfaceLayout.Canvas) => CanvasLayoutHarness.Open(_library, layout);

    private static Backstage ShowMyAssets(MainWindow window)
    {
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        return window.BackstageControl;
    }

    private static ToggleButton Tile(Backstage backstage, string name) =>
        backstage.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is MyAssetTile tile && tile.Name == name);

    private AssetPack Crew() => _library.NewPack("Space Cats crew",
        [.. _library.Characters().Select(c => new AssetPackMember(AssetKind.Character, c.Id.Value)), .. _library.ObjectGroups().Select(g => new AssetPackMember(AssetKind.ObjectGroup, g.Id.Value))], out _);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pack_is_made_by_clicking_things_under_different_chips_and_naming_it(bool dark)
    {
        var theme = dark ? "-dark" : "";
        var window = Open();
        window.ViewModel.IsDarkTheme = dark;
        var backstage = ShowMyAssets(window);
        Assert.False(Named<Control>(backstage, "MyAssetsPacksRow").IsVisible); // no packs, no row for them
        Assert.True(Named<Control>(backstage, "MyAssetsPickHint").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, "packs-none" + theme);
        var top = Middle(Tile(backstage, "Alice"), window).Y;

        Click(Named<RadioButton>(backstage, "MyAssetsCharactersChip"));
        Click(Tile(backstage, "Alice"));
        Click(Named<RadioButton>(backstage, "MyAssetsAllChip"));
        Click(Tile(backstage, "Rocket"));
        Assert.Equal("2 selected", Named<TextBlock>(backstage, "MyAssetsSelectionText").Text);
        Assert.Equal(top, Middle(Tile(backstage, "Alice"), window).Y, 1.0); // the grid stays put as things are picked
        LookTabTests.Snapshot(window, "packs-selected" + theme);

        Click(Named<Button>(backstage, "NewPackButton"));
        var box = Named<TextBox>(backstage, "NewPackNameBox");
        Assert.True(box.IsFocused);
        window.KeyTextInput("Space Cats crew"); // over the suggested name, which is selected
        LookTabTests.Snapshot(window, "packs-naming" + theme);
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        var pack = Assert.Single(_library.Packs());
        Assert.Equal("Space Cats crew", pack.Name);
        Assert.Equal(2, pack.Members.Count);
        Assert.Equal("Space Cats crew", Named<TextBlock>(backstage, "OpenPackNameText").Text);
        Assert.Equal(2, backstage.GetVisualDescendants().OfType<ToggleButton>().Count(b => b.DataContext is MyAssetTile));
        LookTabTests.Snapshot(window, "packs-open" + theme);

        Click(Named<Button>(backstage, "DeletePackButton"));
        var confirm = Named<Button>(backstage, "ConfirmRemoveAssetButton");
        Assert.Contains("danger", confirm.Classes);
        LookTabTests.Snapshot(window, "packs-delete" + theme);
        Click(confirm);
        Assert.Empty(_library.Packs());
        Assert.Equal(2, _library.Characters().Count);
        Assert.True(Named<RadioButton>(backstage, "MyAssetsAllChip").IsChecked);
    }

    [Fact]
    public void Dropping_a_tile_on_a_packs_chip_puts_it_in_and_its_menu_lists_the_packs()
    {
        var pack = _library.NewPack("Heroes_1", [], out _);
        var window = Open();
        var backstage = ShowMyAssets(window);
        var alice = Tile(backstage, "Alice");
        var chip = backstage.GetVisualDescendants().OfType<RadioButton>().Single(b => b.DataContext is MyAssetPack);

        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(AssetDrag.Format, AssetDrag.Write([((MyAssetTile)alice.DataContext!).Member])));
        var at = Middle(chip, window);
        window.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Link);
        window.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Link);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("dropTarget", chip.Classes);
        LookTabTests.Snapshot(window, "packs-drop");
        window.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Link);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(_library.Packs().Single().Members);

        alice = Tile(backstage, "Alice");
        var menu = ((Control)alice.Parent!).ContextMenu!;
        menu.Open((Control)alice.Parent);
        Dispatcher.UIThread.RunJobs();
        var add = menu.Items.OfType<MenuItem>().Single(i => i.Name == "AddToPackItem");
        var item = add.ItemsSource!.OfType<MenuItem>().First();
        Assert.Equal("Heroes__1", item.Header); // not an access key
        Assert.True(item.IsChecked);
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(_library.Packs().Single(p => p.Id == pack.Id).Members);

        // The same list from the button, for everything picked.
        Click(Tile(backstage, "Bob"));
        Click(Tile(backstage, "Star"));
        Click(Named<DropDownButton>(backstage, "AddToPackButton"));
        LookTabTests.Snapshot(window, "packs-add-to");
        var menuItem = window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single().Items.OfType<MenuItem>().First();
        Click(menuItem);
        Assert.Equal(2, _library.Packs().Single(p => p.Id == pack.Id).Members.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Insert_My_Assets_adds_a_whole_pack_in_the_canvas_layout(bool dark)
    {
        Crew();
        var window = Open();
        window.ViewModel.IsDarkTheme = dark;
        var toolbar = CanvasLayoutHarness.PageToolbar(window);
        var insert = Named<Button>(toolbar, "InsertButton");
        insert.Flyout!.ShowAt(insert);
        Dispatcher.UIThread.RunJobs();
        var content = (Control)((Flyout)toolbar.InsertFlyout).Content!;
        Named<RadioButton>(content, "InsertMyAssetsPage").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(TopLevel.GetTopLevel(content)!, "packs-insert-canvas" + (dark ? "-dark" : ""));
        // Every page's chip fits in the flyout, the last one too.
        var scroller = content.FindAncestorOfType<ScrollViewer>()!;
        Assert.True(scroller.Extent.Width <= scroller.Viewport.Width + 0.5, $"{scroller.Extent.Width} in {scroller.Viewport.Width}");

        Click(content.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("addPack")));

        Assert.False(toolbar.InsertFlyout.IsOpen);
        Assert.Equal(["Alice", "Bob"], window.ViewModel.Characters!.Items.Select(i => i.Name));
        Assert.Equal(2, window.Editor.Working.Panels.Values.Sum(p => p.Elements.OfType<GroupElement>().Count()));
        Assert.Equal("Space Cats crew added to this comic", window.ViewModel.MyAssetsNoticeText);
        LookTabTests.Snapshot(window, "packs-added-canvas" + (dark ? "-dark" : ""));

        // Put one of the groups and a character together: the inspector offers to keep them as a pack.
        window.Editor.InsertCharacter(window.ViewModel.Characters.Items[0].Id);
        var panel = window.Editor.Working.PanelOrder[0];
        window.Editor.ToggleSelect(panel, elementIndex: 0);
        Dispatcher.UIThread.RunJobs();
        var keep = CanvasLayoutHarness.Find<DropDownButton>(window, "KeepAllButton")!;
        Assert.True(keep.IsEffectivelyVisible);
        Click(keep);
        LookTabTests.Snapshot(window, "packs-keep-selection" + (dark ? "-dark" : ""));
        var choices = window.GetVisualDescendants().OfType<MenuFlyoutPresenter>().Single().Items.OfType<MenuItem>().ToList();
        Assert.All(choices, c => Assert.True(c.Bounds.Height > 0));
        Assert.Equal(["As a new pack", "In Space Cats crew"], choices.Select(c => c.Header));
        choices[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Contains(_library.Packs(), p => p.Name == "New pack" && p.Members.Count == 2);
    }

    [Fact]
    public void The_ribbons_Insert_and_the_Characters_pane_add_a_whole_pack_too()
    {
        Crew();
        var window = Open(InterfaceLayout.Ribbon);
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("InsertTab");
        Dispatcher.UIThread.RunJobs();
        var insert = ribbon.FindControl<DropDownButton>("InsertFromMyAssetsButton")!;
        insert.Flyout!.ShowAt(insert);
        Dispatcher.UIThread.RunJobs();
        var content = (Control)((Flyout)insert.Flyout).Content!;
        LookTabTests.Snapshot(TopLevel.GetTopLevel(content)!, "packs-insert-ribbon");
        Click(content.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("addPack")));
        Assert.False(insert.Flyout.IsOpen);
        Assert.Equal(2, window.ViewModel.Characters!.Items.Count);

        window.Workspace.Factory.SetActiveDockable(window.ViewModel.Characters);
        Dispatcher.UIThread.RunJobs();
        var pane = window.GetVisualDescendants().OfType<CharacterLibraryView>().Single();
        var reuse = pane.FindControl<DropDownButton>("AddCharacterButton")!;
        reuse.Flyout!.ShowAt(reuse);
        Dispatcher.UIThread.RunJobs();
        content = (Control)((Flyout)reuse.Flyout).Content!;
        LookTabTests.Snapshot(TopLevel.GetTopLevel(content)!, "packs-characters-pane");
        var add = content.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("addPack"));
        Assert.False(add.IsEffectivelyEnabled); // it's all here now

        reuse.Flyout.Hide();
        window.Workspace.History.Undo();
        reuse.Flyout.ShowAt(reuse);
        Dispatcher.UIThread.RunJobs();
        Click(content.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("addPack")));
        Assert.False(reuse.Flyout.IsOpen);
        Assert.Equal(2, window.ViewModel.Characters.Items.Count);
    }

    [Fact]
    public void Renaming_a_tile_takes_spaces_without_picking_it()
    {
        var window = Open();
        window.ViewModel.IsDarkTheme = true;
        var backstage = ShowMyAssets(window);
        window.ViewModel.MyAssetsPage!.RenameCommand.Execute(Tile(backstage, "Rocket").DataContext);
        Dispatcher.UIThread.RunJobs();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        window.KeyTextInput("Big ship");
        LookTabTests.Snapshot(window, "packs-rename-tile");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains(_library.ObjectGroups(), g => g.Name.Trim() == "Big ship");
        Assert.False(window.ViewModel.MyAssetsPage.HasSelection);
    }

    [Fact]
    public void Right_clicking_a_kept_group_or_character_in_a_comic_offers_the_packs()
    {
        var crew = Crew();
        var window = Open();
        window.ViewModel.Characters!.Packs!.AddAll(crew.Id);
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        editor.Select(panel); // not the two groups together, which the menu would be about
        var box = PanelElements.Bounds(editor.Working.Panels[panel].Elements[0]);
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().Single();
        var add = canvas.ContextMenuItems(new Point2D(box.MidX, box.MidY)).OfType<MenuItem>().Single(i => i.Header as string is "Add to pack");
        Assert.True(add.ItemsSource!.OfType<MenuItem>().First().IsChecked);

        window.Workspace.Factory.SetActiveDockable(window.ViewModel.Characters);
        Dispatcher.UIThread.RunJobs();
        var list = window.GetVisualDescendants().OfType<CharacterLibraryView>().Single().List;
        var row = list.GetVisualDescendants().OfType<ListBoxItem>().First();
        var at = Middle(row, window);
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "packs-character-menu");
        var headers = window.GetVisualDescendants().OfType<MenuItem>().Select(i => i.Header as string).ToList();
        Assert.Contains("Add to pack", headers);
        Assert.Contains("Keep all 2 characters in My Assets", headers);
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void The_pickers_show_nothing_about_packs_without_one(InterfaceLayout layout)
    {
        var window = Open(layout);
        window.Workspace.Factory.SetActiveDockable(window.ViewModel.Characters!);
        Dispatcher.UIThread.RunJobs();
        var reuse = window.GetVisualDescendants().OfType<CharacterLibraryView>().Single().FindControl<DropDownButton>("AddCharacterButton")!;
        reuse.Flyout!.ShowAt(reuse);
        Dispatcher.UIThread.RunJobs();
        var picker = ((Control)((Flyout)reuse.Flyout).Content!).GetVisualDescendants().OfType<PackPicker>().Single();
        Assert.Equal(0, picker.Bounds.Height);
    }
}

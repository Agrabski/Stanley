using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;

namespace Stanley.App.HeadlessTests;

/// <summary>A comic and My Assets staying in step, in the window (docs/asset-packs.md §10 slice 4), in both layouts.</summary>
[Collection("Page Editor Tests")]
public sealed class MyAssetsStayingInStepUiTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-in-step-ui-tests").FullName;
    private readonly MyAssetsLibrary _library;

    public MyAssetsStayingInStepUiTests() => _library = new MyAssetsLibrary(Path.Combine(_root, "My Assets"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyVisible);
        Assert.True(button.IsEffectivelyEnabled);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.Command?.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static AssetUpdateCard OpenCard(Button button)
    {
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        return (AssetUpdateCard)((Flyout)button.Flyout).Content!;
    }

    private static Button InCard(Control card, string name) => card.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == name);

    private static CharacterDefinition Recolored(CharacterDefinition character, string hex) =>
        LookEditing.SetColor(character, CharacterDefinition.SkinSlot, ColorValue.FromHex(hex));

    private (MainWindow Window, CharacterItem Alice) OpenWithAlice(InterfaceLayout layout)
    {
        var window = CanvasLayoutHarness.Open(_library, layout);
        var characters = window.ViewModel.Characters!;
        characters.NewCharacterCommand.Execute(null);
        var alice = characters.Items[0];
        alice.Editor.Name = "Alice";
        characters.KeepInMyAssets(alice);
        Dispatcher.UIThread.RunJobs();
        return (window, alice);
    }

    private static void MakeGroup(PageEditorViewModel editor)
    {
        var panel = editor.Working.PanelOrder[0];
        editor.Tool = PageEditorTool.Rectangle;
        foreach (var (x, y) in new[] { (40.0, 40.0), (55.0, 50.0) })
        {
            editor.BeginDrawShape(panel);
            editor.UpdateDrawShape(new Point2D(x, y), new Point2D(x + 20, y + 15));
            editor.CommitDrawShape();
        }
        editor.Tool = PageEditorTool.Select;
        editor.SelectElement(panel, 0);
        editor.ToggleSelect(panel, elementIndex: 1);
        editor.GroupSelectionCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }

    private static ObjectGroup Recolored(ObjectGroup group, string hex) =>
        group with { Children = [.. group.Children.Select(c => c is ShapeElement s ? s with { Style = s.Style with { Fill = ColorValue.FromHex(hex) } } : c)] };

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void Changing_a_kept_character_asks_where_in_its_editor_and_everywhere_can_be_undone(InterfaceLayout layout)
    {
        var (window, alice) = OpenWithAlice(layout);
        window.ViewModel.DismissMyAssetsNoticeCommand.Execute(null);
        var characters = window.ViewModel.Characters!;
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "MyAssetsBar" && b.IsEffectivelyVisible);

        characters.EditCharacter(alice.Id, "Skin", c => Recolored(c, "#8d5524"), null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<StackPanel>(window, "AskWherePanel").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, $"in-step-ask-where-{layout}");

        Click(Named<Button>(window, "EverywhereButton"));
        Assert.Equal("#8d5524", Assert.Single(_library.Characters()).Skin.Hex);
        Assert.Equal("Alice saved to My Assets", Named<TextBlock>(window, "MyAssetsNoticeText").Text);
        Assert.True(Named<Button>(window, "StopEverywhereButton").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, $"in-step-everywhere-{layout}");

        Click(Named<Button>(window, "UndoMyAssetsButton"));
        Assert.NotEqual("#8d5524", Assert.Single(_library.Characters()).Skin.Hex);
        Assert.Equal("#8d5524", alice.Editor.Committed.Skin.Hex);
        Assert.False(window.ViewModel.HasMyAssetsNotice);
        Assert.False(window.ViewModel.HasMyAssetsUpdates);
        Assert.True(Named<Button>(window, "SaveToMyAssetsButton").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, $"in-step-just-here-{layout}");
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void An_updated_character_is_marked_on_its_row_and_updates_from_there(InterfaceLayout layout)
    {
        var (window, alice) = OpenWithAlice(layout);
        window.ViewModel.DismissMyAssetsNoticeCommand.Execute(null);
        var characters = window.ViewModel.Characters!;
        characters.ReturnToPage();
        window.Workspace.Factory.SetActiveDockable(characters);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.ViewModel.HasMyAssetsUpdates);

        _library.KeepCharacter(Recolored(alice.Editor.Committed, "#8d5524"));
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<Button>(window, "MyAssetsUpdatesButton").IsEffectivelyVisible);
        Assert.Equal("1 updated in My Assets", window.ViewModel.MyAssetsUpdatesText);
        var pane = window.GetVisualDescendants().OfType<CharacterLibraryView>().Single();
        var mark = pane.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("assetUpdated") && b.IsEffectivelyVisible);
        var card = OpenCard(mark);
        LookTabTests.Snapshot(window, $"in-step-character-updated-{layout}");

        Click(InCard(card, "UpdateButton"));

        Assert.Equal("#8d5524", alice.Editor.Committed.Skin.Hex);
        Assert.False(window.ViewModel.HasMyAssetsUpdates);
        Assert.False(mark.IsEffectivelyVisible);
        window.ViewModel.UndoCommand.Execute(null);
        Assert.NotEqual("#8d5524", alice.Editor.Committed.Skin.Hex);
    }

    [Fact]
    public void The_inspector_offers_what_a_selected_group_needs()
    {
        var window = CanvasLayoutHarness.Open(_library);
        var editor = window.Editor;
        MakeGroup(editor);

        Assert.Equal("Group", CanvasLayoutHarness.PageInspector(window).Title);
        Assert.StartsWith("Drag to move the group", editor.Hint, StringComparison.Ordinal);
        Click(CanvasLayoutHarness.Find<Button>(window, "KeepGroupButton")!);
        var kept = Assert.Single(_library.ObjectGroups());
        Assert.Equal($"Kept as {kept.Name}", CanvasLayoutHarness.Find<TextBlock>(window, "KeptGroupText")!.Text);
        LookTabTests.Snapshot(window, "in-step-group-kept-Canvas");

        _library.KeepObjectGroup(Recolored(kept, "#e53935"));
        Dispatcher.UIThread.RunJobs();
        var card = CanvasLayoutHarness.Find<AssetUpdateCard>(window, "GroupUpdateCard")!;
        Assert.True(card.IsEffectivelyVisible);
        LookTabTests.Snapshot(window, "in-step-group-updated-Canvas");
        Click(InCard(card, "UpdateButton"));
        Assert.All(((GroupElement)editor.SelectedElement!).Children, c => Assert.Equal("#e53935", ((ShapeElement)c).Style.Fill?.Hex));
        Assert.False(card.IsEffectivelyVisible);

        var (panel, index) = (editor.SelectedPanelId!.Value, editor.SelectedElementIndex);
        var box = PanelElements.Bounds(editor.SelectedElement!);
        editor.BeginResizeElement(panel, index);
        editor.UpdateResizeElement(panel, index, new Rect2D(box.X, box.Y, box.Width * 1.5, box.Height));
        editor.EndGesture(commit: true);
        editor.SelectElement(panel, index);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "in-step-group-changed-here-Canvas");
        Click(CanvasLayoutHarness.Find<Button>(window, "UseKeptGroupButton")!);
        Assert.True(CanvasLayoutHarness.Find<TextBlock>(window, "KeptGroupText")!.IsEffectivelyVisible);
    }

    [Fact]
    public void Right_clicking_an_updated_group_offers_the_same_in_the_ribbon_layout()
    {
        var window = CanvasLayoutHarness.Open(_library, InterfaceLayout.Ribbon);
        var editor = window.Editor;
        MakeGroup(editor);
        var kept = editor.KeepGroupInMyAssets()!;
        _library.KeepObjectGroup(Recolored(kept, "#e53935"));
        Dispatcher.UIThread.RunJobs();
        var box = PanelElements.Bounds(editor.SelectedElement!);
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().Single();
        List<MenuItem> Menu() => canvas.ContextMenuItems(new Point2D(box.MidX, box.MidY)).OfType<MenuItem>().ToList();

        Assert.Contains(Menu(), i => i.Header as string is "Update from My Assets");
        Menu().Single(i => i.Header as string is "Keep as is").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        Assert.Contains(Menu(), i => i.Header as string is "Use the one in My Assets");
        Menu().Single(i => i.Header as string is "Use the one in My Assets").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Contains(Menu(), i => i.Header as string is "Kept in My Assets" && !i.IsEnabled);
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void File_My_Assets_lists_what_the_open_comic_could_update(InterfaceLayout layout)
    {
        var (window, alice) = OpenWithAlice(layout);
        window.ViewModel.Characters!.ReturnToPage();
        MakeGroup(window.Editor);
        var kept = window.Editor.KeepGroupInMyAssets()!;
        _library.KeepCharacter(Recolored(alice.Editor.Committed, "#8d5524"));
        _library.KeepObjectGroup(Recolored(kept, "#e53935"));
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, $"in-step-page-{layout}");

        Click(Named<Button>(window, "MyAssetsUpdatesButton"));
        Assert.True(window.ViewModel.IsBackstageOpen);
        var list = Named<ItemsControl>(window.BackstageControl, "MyAssetsUpdatesList");
        Assert.Equal(2, list.ItemCount);
        LookTabTests.Snapshot(window, $"in-step-backstage-{layout}");

        Click(list.GetVisualDescendants().OfType<Button>().First(b => b.Name == "KeepAsIsButton"));
        Click(list.GetVisualDescendants().OfType<Button>().First(b => b.Name == "UpdateButton"));

        Assert.Equal(0, list.ItemCount);
        Assert.False(window.ViewModel.HasMyAssetsUpdates);
        Assert.NotEqual("#8d5524", alice.Editor.Committed.Skin.Hex);
        Assert.All(((GroupElement)window.Editor.Working.Panels[window.Editor.Working.PanelOrder[0]].Elements[0]).Children,
            c => Assert.Equal("#e53935", ((ShapeElement)c).Style.Fill?.Hex));
    }

    [Fact]
    public async Task Saving_the_comic_sends_what_changes_everywhere_and_a_failure_there_is_said_without_stopping_the_save()
    {
        var kept = _library.KeepCharacter(CharacterDefinition.Create("Alice"));
        var comic = ComicProject.CreateNew();
        var folder = comic.SaveAs(Path.Combine(_root, "comic"), comic.Pages.Select(p => (p.Id, p.Document)).ToList(), characters: [kept]);
        var vm = CanvasLayoutHarness.Open(_library).ViewModel;
        await vm.OpenAsync(folder);
        var alice = Assert.Single(vm.Characters!.Items);
        void Skin(string hex) => vm.Characters!.EditCharacter(alice.Id, "Skin", c => Recolored(c, hex), null);
        Skin("#111111");
        alice.EverywhereCommand.Execute(null);
        Skin("#222222");

        Assert.True(await vm.SaveAsync());

        kept = Assert.Single(_library.Characters());
        Assert.Equal("#222222", kept.Skin.Hex);
        var saved = Assert.Single(ComicProject.Open(folder).Characters);
        Assert.Equal("#222222", saved.Skin.Hex);
        Assert.Equal(kept.MyAssetsVersion, saved.MyAssetsVersion);

        // Another program is holding the file.
        var directory = Assert.Single(Directory.GetDirectories(Path.Combine(_library.RootDirectory, "characters")));
        Skin("#333333");
        var json = Assert.Single(Directory.GetFiles(directory, "character.json"));
        using (new FileStream(json, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.True(await vm.SaveAsync());
        Assert.Equal("#333333", Assert.Single(ComicProject.Open(folder).Characters).Skin.Hex);
        Assert.False(vm.IsBackstageOpen);
        Assert.True(vm.IsMessageProblem);
        Assert.Contains("Couldn't keep Alice in My Assets", vm.Message);
        Assert.False(alice.IsChangingEverywhere);
    }
}

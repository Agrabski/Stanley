using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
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

/// <summary>Sharing files in the window (docs/asset-packs.md §10.3): Share… and Add from file… on File › My Assets, and a .stpack dropped anywhere.</summary>
[Collection("Page Editor Tests")]
public sealed class AssetSharingUiTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("stanley-sharing-ui-").FullName;
    private readonly MyAssetsLibrary _library;
    private readonly AssetPack _crew;

    private string SharedFile => Path.Combine(_folder, "Space Cats crew.stpack");

    private readonly SynchronizationContext? _before = SynchronizationContext.Current;

    public AssetSharingUiTests()
    {
        // What's awaited comes back to this thread, as it does in the app.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        _library = new MyAssetsLibrary(Path.Combine(_folder, "mine"));
        foreach (var name in new[] { "Alice", "Bob" })
            _library.KeepCharacter(Dressed(CharacterDefinition.Create(name)));
        foreach (var name in new[] { "Rocket", "Planet" })
            _library.KeepObjectGroup(new ObjectGroup(ObjectGroupId.New(), name,
                [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 40, 20), name, TextStylePresets.Style(TextStylePreset.Caption))]));
        _library.KeepShape("Star", ShapeLibrary.Instantiate(ShapeLibrary.All[0].Key));
        _crew = _library.NewPack("Space Cats crew", _library.ToShare(
        [
            .. _library.Characters().Select(c => new AssetPackMember(AssetKind.Character, c.Id.Value)),
            .. _library.ObjectGroups().Select(g => new AssetPackMember(AssetKind.ObjectGroup, g.Id.Value)),
            .. _library.Shapes().Select(s => new AssetPackMember(AssetKind.Shape, s.Id.Value))
        ]).Members.ToList(), out _);
    }

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        SynchronizationContext.SetSynchronizationContext(_before);
        Directory.Delete(_folder, recursive: true);
    }

    private static CharacterDefinition Dressed(CharacterDefinition character) =>
        StickerLibrary.StickerLibrary.DefaultFace.Aggregate(character, (c, key) => LookEditing.Wear(c, StickerLibrary.StickerLibrary.Find(key)!.Instantiate()));

    private static T Named<T>(Visual root, string name) where T : Control => root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static void Click(Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var root = TopLevel.GetTopLevel(control)!;
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), root)!.Value;
        root.MouseMove(at);
        root.MouseDown(at, MouseButton.Left);
        root.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Files are read and written off the UI thread.</summary>
    private static void Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++)
        {
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(done());
        Dispatcher.UIThread.RunJobs();
    }

    private void WriteCrew() => AssetSharing.Write(SharedFile, _library.ToShare(_crew.Members, _crew), "1.0");

    /// <summary>A file of the crew, and My Assets then without Bob and Star, and with another Alice.</summary>
    private void WriteCrewAndDrift()
    {
        WriteCrew();
        var alice = _library.Characters().Single(c => c.Name == "Alice");
        _library.RemoveCharacter(_library.Characters().Single(c => c.Name == "Bob").Id);
        _library.RemoveShape(_library.Shapes()[0].Id);
        _library.KeepCharacter(alice with { Body = alice.Body with { Height = alice.Body.Height * 0.6 }, ColorSlots = new(alice.ColorSlots) { ["skin"] = ColorValue.FromHex("#8D5524") } });
    }

    private static void Drop(MainWindow window, Point at, string path)
    {
        var file = window.StorageProvider.TryGetFileFromPathAsync(path);
        Until(() => file.IsCompleted);
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateFile(file.GetAwaiter().GetResult()!));
        window.DragDrop(at, RawDragEventType.DragEnter, data, DragDropEffects.Copy);
        window.DragDrop(at, RawDragEventType.DragOver, data, DragDropEffects.Copy);
        window.DragDrop(at, RawDragEventType.Drop, data, DragDropEffects.Copy);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void Whats_picked_and_a_pack_are_shared_as_a_file(InterfaceLayout layout, bool dark)
    {
        var name = $"share-{layout}{(dark ? "-dark" : "")}".ToLowerInvariant();
        var window = CanvasLayoutHarness.Open(_library, layout);
        window.ViewModel.IsDarkTheme = dark;
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        var backstage = window.BackstageControl;
        var page = window.ViewModel.MyAssetsPage!;
        string? suggested = null;
        page.PickFileToSave = file => Task.FromResult<string?>(Path.Combine(_folder, suggested = file));
        page.ShowInFolder = _ => Task.CompletedTask;

        Click(backstage.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is MyAssetTile { Name: "Alice" }));
        LookTabTests.Snapshot(window, name + "-picked");
        Click(Named<Button>(backstage, "ShareSelectionButton"));
        Until(() => page.CanShowSharedFile);
        Assert.Equal("Alice.stpack", suggested);

        Click(backstage.GetVisualDescendants().OfType<RadioButton>().Single(b => b.DataContext is MyAssetPack));
        Click(Named<Button>(backstage, "SharePackButton"));
        Until(() => File.Exists(SharedFile) && page.CanShowSharedFile);
        Assert.True(Named<Button>(backstage, "ShowSharedFileButton").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, name + "-saved");
        Assert.Equal(5, AssetSharing.Read(SharedFile).Pack!.Members.Count);
        window.Close();
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void A_file_dropped_on_the_page_shows_whats_in_it_and_goes_in_and_on_to_the_comic(InterfaceLayout layout, bool dark)
    {
        var name = $"import-{layout}{(dark ? "-dark" : "")}".ToLowerInvariant();
        WriteCrewAndDrift();
        var window = CanvasLayoutHarness.Open(_library, layout);
        window.ViewModel.IsDarkTheme = dark;
        var page = window.ViewModel.MyAssetsPage!;
        // In the middle of the page, where a picture would go in the panel.
        Drop(window, new Point(window.Bounds.Width / 2, window.Bounds.Height / 2), SharedFile);
        Until(() => page.IsImporting);

        Assert.True(window.ViewModel.IsBackstageOpen && window.ViewModel.IsMyAssetsPage);
        Assert.All(window.Editor.Working.Panels.Values, p => Assert.Empty(p.Elements));
        var view = Named<AssetImportView>(window.BackstageControl, "AssetImportView");
        Assert.False(Named<Control>(window.BackstageControl, "MyAssetsPanel").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, name);
        Assert.Equal("Alice", Assert.Single(page.Import!.Different).Name);
        Assert.Equal(["Bob", "Star"], page.Import.New.Select(i => i.Name));
        Assert.Equal(2, page.Import.Same.Count);

        Click(Named<RadioButton>(view, "ReplaceChoice"));
        Assert.Equal(SharedItemChoice.Replace, page.Import.Different[0].Choice);
        Click(view.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is SharedItem { Name: "Star" }));
        var add = Named<Button>(view, "AddImportButton");
        Assert.Equal("Add 2 to My Assets", add.Content);
        Click(add);

        Assert.False(page.IsImporting);
        Assert.Equal(["Alice", "Bob"], _library.Characters().Select(c => c.Name));
        Assert.Empty(_library.Shapes());
        LookTabTests.Snapshot(window, name + "-added");
        Click(Named<Button>(window.BackstageControl, "AddToComicButton"));
        Assert.False(window.ViewModel.IsBackstageOpen);
        Assert.Equal(["Alice", "Bob"], window.ViewModel.Characters!.Items.Select(i => i.Name));
        Assert.Equal(2, window.Editor.Working.Panels.Values.Sum(p => p.Elements.OfType<GroupElement>().Count()));
        LookTabTests.Snapshot(window, name + "-in-comic");
        window.Workspace.History.Undo();
        Assert.Empty(window.ViewModel.Characters.Items);
        window.Close();
    }

    [Fact]
    public void With_no_comic_open_a_file_can_be_dropped_and_a_bad_one_says_so()
    {
        WriteCrew();
        var window = CanvasLayoutHarness.Open(_library);
        window.ViewModel.CloseDocumentCommand.Execute(null);
        Until(() => !window.ViewModel.HasDocument);
        var page = window.ViewModel.MyAssetsPage!;
        var bad = Path.Combine(_folder, "Free stickers.stpack");
        File.WriteAllText(bad, "MZ");

        Drop(window, new Point(700, 400), bad);
        Until(() => page.Problem != null);
        Assert.False(page.IsImporting);
        Assert.True(Named<TextBlock>(window.BackstageControl, "MyAssetsProblemText").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, "import-refused");

        Drop(window, new Point(700, 400), SharedFile);
        Until(() => page.IsImporting);
        var view = Named<AssetImportView>(window.BackstageControl, "AssetImportView");
        Assert.True(Named<TextBlock>(view, "ImportNothingNewText").IsEffectivelyVisible); // it's all mine
        Assert.False(Named<Button>(view, "AddImportButton").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, "import-nothing-new");
        Click(Named<Button>(view, "CloseImportButton"));
        Assert.False(page.IsImporting);

        // Another way in, for who doesn't drag files.
        page.PickFileToOpen = () => Task.FromResult<string?>(SharedFile);
        Click(Named<Button>(window.BackstageControl, "AddFromFileButton"));
        Until(() => page.IsImporting);
        Assert.False(page.CanAddToComic);
        window.Close();
    }

    /// <summary>A double-click (docs/asset-packs.md §10.4): the file is there before the window is.</summary>
    [Fact]
    public void A_file_Stanley_is_started_with_waits_for_the_window_and_the_users_yes()
    {
        WriteCrewAndDrift();
        var settings = new AppSettings(null) { InterfaceLayout = InterfaceLayout.Canvas };
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null), settings: settings, myAssets: _library));
        var page = window.ViewModel.MyAssetsPage!;

        window.OpenShareFile(SharedFile);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.ViewModel.IsBackstageOpen);

        window.Show();
        Until(() => page.IsImporting);
        Assert.True(window.ViewModel.IsBackstageOpen && window.ViewModel.IsMyAssetsPage);
        Assert.Equal("Add 3 to My Assets", Named<Button>(window.BackstageControl, "AddImportButton").Content);
        Assert.Equal(["Alice"], _library.Characters().Select(c => c.Name)); // nothing yet
        LookTabTests.Snapshot(window, "import-double-clicked");
        window.Close();
    }

    [Fact]
    public void A_file_opened_while_Stanley_runs_is_shown_and_one_thats_gone_says_so()
    {
        WriteCrew();
        var window = CanvasLayoutHarness.Open(_library);
        var page = window.ViewModel.MyAssetsPage!;
        window.WindowState = WindowState.Minimized;

        window.OpenShareFile(Path.Combine(_folder, "Gone.stpack"));
        Until(() => page.Problem != null);
        Assert.StartsWith("Couldn't open Gone.stpack", page.Problem);
        Assert.True(Named<TextBlock>(window.BackstageControl, "MyAssetsProblemText").IsEffectivelyVisible);
        Assert.NotEqual(WindowState.Minimized, window.WindowState);

        // As macOS says it.
        Assert.Equal(SharedFile, AssetSharing.OpenedFile(new FileActivatedEventArgs([Item(_folder), Item(SharedFile)])));
        Assert.Null(AssetSharing.OpenedFile(new FileActivatedEventArgs([Item(_folder)])));
        Assert.Null(AssetSharing.OpenedFile(new ActivatedEventArgs(ActivationKind.Reopen)));
        window.OpenShareFile(SharedFile);
        Until(() => page.IsImporting);
        window.Close();

        IStorageItem Item(string path)
        {
            async Task<IStorageItem?> Find() =>
                Directory.Exists(path) ? await window.StorageProvider.TryGetFolderFromPathAsync(path) : await window.StorageProvider.TryGetFileFromPathAsync(path);
            var item = Find();
            Until(() => item.IsCompleted);
            return item.GetAwaiter().GetResult()!;
        }
    }

    [Fact]
    public void A_picture_still_goes_where_it_is_dropped()
    {
        var window = CanvasLayoutHarness.Open(_library);
        var picture = Path.Combine(_folder, "dot.png");
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        Drop(window, canvas.TranslatePoint(new Point(canvas.Bounds.Width / 2, canvas.Bounds.Height / 2), window)!.Value, picture);
        Until(() => window.Editor.Working.Panels.Values.Any(p => p.Elements.OfType<PictureElement>().Any()));
        Assert.False(window.ViewModel.IsBackstageOpen);
        window.Close();
    }

    [Fact]
    public void A_tiles_and_a_packs_menu_share_them()
    {
        var window = CanvasLayoutHarness.Open(_library);
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        var page = window.ViewModel.MyAssetsPage!;
        var suggested = new List<string>();
        page.PickFileToSave = file =>
        {
            suggested.Add(file);
            return Task.FromResult<string?>(null);
        };
        foreach (var name in new[] { "Alice", "Star" })
            Click(window.BackstageControl.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is MyAssetTile tile && tile.Name == name));

        void Share(string tileName)
        {
            var tile = (Control)window.BackstageControl.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is MyAssetTile t && t.Name == tileName).Parent!;
            tile.ContextMenu!.Open(tile);
            Dispatcher.UIThread.RunJobs();
            Assert.All(tile.ContextMenu.Items.OfType<MenuItem>().TakeLast(2), i => Assert.NotNull(i.Command)); // Rename and Remove
            tile.ContextMenu.Items.OfType<MenuItem>().Single(i => i.Name == "ShareItem").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            tile.ContextMenu.Close();
        }
        Share("Rocket"); // not one of those picked: just it
        Share("Alice");
        var chip = window.BackstageControl.GetVisualDescendants().OfType<RadioButton>().Single(b => b.DataContext is MyAssetPack);
        chip.ContextMenu!.Open(chip);
        Dispatcher.UIThread.RunJobs();
        var share = chip.ContextMenu.Items.OfType<MenuItem>().Single(i => (string?)i.Header == "Share…");
        Assert.All(chip.ContextMenu.Items.OfType<MenuItem>(), i => Assert.NotNull(i.Command));
        Assert.True(share.Command!.CanExecute(share.CommandParameter));
        share.Command.Execute(share.CommandParameter);
        Assert.Equal(["Rocket.stpack", "Alice and 1 more.stpack", "Space Cats crew.stpack"], suggested);
        Assert.False(page.HasNotice); // cancelled each time: nothing to tell
        window.Close();
    }
}

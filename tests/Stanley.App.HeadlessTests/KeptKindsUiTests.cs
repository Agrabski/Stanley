using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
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

namespace Stanley.App.HeadlessTests;

/// <summary>The simpler kinds of My Assets in the window (docs/asset-packs.md §10.5), in both layouts: kept with a click where they are, offered in the gallery for them only once there's one, and shown on File › My Assets.</summary>
[Collection("Page Editor Tests")]
public sealed class KeptKindsUiTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stanley-kinds-ui-" + Guid.NewGuid().ToString("N"));
    private readonly MyAssetsLibrary _library;

    public KeptKindsUiTests() => _library = new MyAssetsLibrary(_folder);

    public void Dispose()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    private const string Logo = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><circle cx="50" cy="50" r="45" fill="#ff9900" stroke="#000" stroke-width="4"/><path d="M50 20 L60 42 L82 42 L64 57 L71 80 L50 66 L29 80 L36 57 L18 42 L40 42 Z" fill="#fff"/></svg>""";

    private static IEnumerable<T> In<T>(Visual root) where T : Control => root.GetVisualDescendants().OfType<T>();

    private static T Named<T>(Visual root, string name) where T : Control => In<T>(root).First(c => c.Name == name && c.IsEffectivelyVisible);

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

    /// <summary>Opens a button's flyout and returns what's in it.</summary>
    private static Control Open(Button button)
    {
        var flyout = (Flyout)button.Flyout!;
        flyout.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        return (Control)flyout.Content!;
    }

    private MainWindow Open(InterfaceLayout layout, bool dark)
    {
        var window = CanvasLayoutHarness.Open(_library, layout);
        window.ViewModel.IsDarkTheme = dark;
        window.Width = 1400;
        window.Height = 900;
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static CharacterEditorViewModel NewCharacter(MainWindow window)
    {
        window.ViewModel.Characters!.NewCharacterCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return window.ViewModel.Characters.Items.Last().Editor;
    }

    private static string Name(InterfaceLayout layout, bool dark) => (layout == InterfaceLayout.Canvas ? "canvas" : "ribbon") + (dark ? "-dark" : "");

    /// <summary>File › My Assets shows it, under a chip that wasn't there before.</summary>
    private static void ShowsOnMyAssets(MainWindow window, string chip, string snapshot)
    {
        window.ViewModel.ShowBackstage(BackstagePage.MyAssets);
        Dispatcher.UIThread.RunJobs();
        Click(Named<RadioButton>(window.BackstageControl, chip));
        Assert.True(Named<RadioButton>(window.BackstageControl, chip).IsChecked);
        Assert.Single(In<ToggleButton>(window.BackstageControl), b => b.DataContext is MyAssetTile && b.IsEffectivelyVisible);
        LookTabTests.Snapshot(window, snapshot);
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void A_sticker_is_kept_from_its_own_settings_and_put_on_someone_else_from_the_gallery(InterfaceLayout layout, bool dark)
    {
        var window = Open(layout, dark);
        var bob = NewCharacter(window);
        bob.WearCommand.Execute(bob.Gallery(StickerSlots.Top).Choices.First(c => c.Library != null));
        Dispatcher.UIThread.RunJobs();
        Assert.DoesNotContain(In<Button>(window), b => b.Name == "KeepStickerButton" && b.IsEffectivelyVisible); // the library's are everywhere anyway
        Assert.True(bob.ImportArt(StickerSlots.Print, "sun.svg", ArtFile.Svg(Logo)));
        Dispatcher.UIThread.RunJobs();
        if (layout == InterfaceLayout.Ribbon)
        {
            var ribbon = In<CharacterEditorRibbon>(window).Single();
            ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("StickerTab");
            Dispatcher.UIThread.RunJobs();
        }
        var keep = Named<Button>(window, "KeepStickerButton");
        LookTabTests.Snapshot(window, "kinds-sticker-keep-" + Name(layout, dark));
        Click(keep);
        Assert.Equal("sun", Assert.Single(_library.Stickers.All()).Sticker.Name);
        Assert.False(keep.IsEffectivelyEnabled);
        LookTabTests.Snapshot(window, "kinds-sticker-kept-" + Name(layout, dark));

        var alice = NewCharacter(window);
        if (layout == InterfaceLayout.Ribbon)
        {
            var ribbon = In<CharacterEditorRibbon>(window).Single();
            ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("LookTab");
            Dispatcher.UIThread.RunJobs();
        }
        DropDownButton Gallery(string slot) => In<DropDownButton>(window).First(b => b.DataContext is SlotGallery g && g.Info.Name == slot && b.IsEffectivelyVisible);
        var tops = Open(Gallery(StickerSlots.Top));
        Assert.False(In<ItemsControl>(tops).Single(c => c.Name == "MyAssetsChoices").IsEffectivelyVisible);
        Gallery(StickerSlots.Top).Flyout!.Hide();
        var prints = Open(Gallery(StickerSlots.Print));
        LookTabTests.Snapshot(window, "kinds-sticker-gallery-" + Name(layout, dark));
        Click(Assert.Single(In<Button>(Named<ItemsControl>(prints, "MyAssetsChoices"))));
        Assert.Equal("sun", alice.SelectedStickerName);

        ShowsOnMyAssets(window, "MyAssetsStickersChip", "kinds-sticker-page-" + Name(layout, dark));
        window.Close();
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void A_pattern_is_kept_in_the_colour_s_dropdown_and_offered_in_everyone_s(InterfaceLayout layout, bool dark)
    {
        const string stars = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><circle cx="5" cy="5" r="3" fill="#ffcc00"/><rect width="2" height="2" fill="#c0392b"/></svg>""";
        var window = Open(layout, dark);
        DropDownButton Dress(CharacterEditorViewModel editor)
        {
            editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.First(c => c.Library != null));
            editor.SelectSticker(null);
            Dispatcher.UIThread.RunJobs();
            if (layout == InterfaceLayout.Ribbon)
            {
                var ribbon = In<CharacterEditorRibbon>(window).Single();
                ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("LookTab");
                Dispatcher.UIThread.RunJobs();
            }
            return In<DropDownButton>(In<ColorSlotDropdown>(window).First(d => d.DataContext is ColorSlotEditor { Slot: StickerSlots.Top } && d.IsEffectivelyVisible)).Single();
        }

        var bob = NewCharacter(window);
        var button = Dress(bob);
        var content = Open(button);
        Assert.DoesNotContain(In<Control>(content), c => c.Name is "KeptPatterns" or "KeptTextures" or "KeepPatternButton" or "KeepTextureButton" && c.IsEffectivelyVisible);
        Assert.True(bob.ImportTile(StickerSlots.Top, "comets.svg", ArtFile.Svg(stars), texture: false));
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "kinds-pattern-keep-" + Name(layout, dark));
        var keep = Named<Button>(content, "KeepPatternButton");
        Click(keep);
        Assert.Equal("Comets", Assert.Single(_library.Patterns.All()).Name);
        Assert.False(keep.IsEffectivelyVisible);
        button.Flyout!.Hide();

        var alice = NewCharacter(window);
        button = Dress(alice);
        content = Open(button);
        LookTabTests.Snapshot(window, "kinds-pattern-gallery-" + Name(layout, dark));
        Click(Assert.Single(In<Button>(Named<ItemsControl>(content, "KeptPatterns"))));
        Assert.Equal("comets.svg", alice.ColorEditors.Single(e => e.Slot == StickerSlots.Top).Fabric!.Pattern!.Tile);
        button.Flyout!.Hide();
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "kinds-pattern-worn-" + Name(layout, dark));

        ShowsOnMyAssets(window, "MyAssetsPatternsChip", "kinds-pattern-page-" + Name(layout, dark));
        window.Close();
    }

    private const string Beach = """
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 100"><rect width="160" height="60" fill="#8fd3f4"/><circle cx="125" cy="22" r="12" fill="#ffd54f"/><rect y="55" width="160" height="20" fill="#2f80c2"/><path d="M0 75 Q50 62 160 78 L160 100 L0 100 Z" fill="#f2d7a0"/></svg>
        """;

    private static DropDownButton BackgroundButton(MainWindow window, InterfaceLayout layout)
    {
        var editor = window.Editor;
        editor.Select(editor.Working.PanelOrder[0]);
        Dispatcher.UIThread.RunJobs();
        if (layout == InterfaceLayout.Ribbon)
        {
            var ribbon = In<PageEditorRibbon>(window).Single();
            ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "PanelTab");
            Dispatcher.UIThread.RunJobs();
        }
        return Named<DropDownButton>(window, "PanelBackgroundButton");
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void A_background_is_kept_from_the_picker_and_offered_there_in_the_next_comic(InterfaceLayout layout, bool dark)
    {
        var window = Open(layout, dark);
        var button = BackgroundButton(window, layout);
        var picker = (BackgroundPicker)Open(button);
        Assert.DoesNotContain(In<Control>(picker), c => c.Name is "KeptBackgrounds" or "KeepBackgroundButton" && c.IsEffectivelyVisible); // nothing new to see
        var panel = window.Editor.Working.PanelOrder[0];
        Assert.True(window.Editor.ImportPicture(new PictureImportRequest(panel, AsBackground: true), "beach.svg", ArtFile.Svg(Beach)));
        Dispatcher.UIThread.RunJobs();
        var keep = Named<Button>(picker, "KeepBackgroundButton");
        LookTabTests.Snapshot(window, "kinds-background-keep-" + Name(layout, dark));
        Click(keep);
        var kept = Assert.Single(_library.Backgrounds.All());
        Assert.False(keep.IsEffectivelyVisible);
        LookTabTests.Snapshot(window, "kinds-background-kept-" + Name(layout, dark));
        button.Flyout!.Hide();
        window.Close();

        window = Open(layout, dark);
        button = BackgroundButton(window, layout);
        picker = (BackgroundPicker)Open(button);
        Click(Assert.Single(In<Button>(Named<WrapPanel>(picker, "KeptBackgrounds"))));
        panel = window.Editor.Working.PanelOrder[0];
        Assert.Equal(kept.Background, window.Editor.Working.Panels[panel].Background);
        Assert.Equal(Beach, window.Editor.PictureSnapshot.Values.Single().Text);
        button.Flyout!.Hide();
        Dispatcher.UIThread.RunJobs();

        // Right-click › Background has them too, with Keep only for one that isn't kept.
        var bounds = window.Editor.PanelBounds(panel);
        List<MenuItem> Menu() => ((IEnumerable<object>)In<PageCanvasControl>(window).Single().ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>().Single(i => i.Header as string is "Background").ItemsSource!).OfType<MenuItem>().ToList();
        Assert.Equal("Background", Menu()[^1].Header);
        window.Editor.SetPanelBackground(panel, new ColorBackground(ColorValue.FromHex("#123456")));
        Menu().Single(i => i.Header as string is "Keep in My Assets").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(2, _library.Backgrounds.All().Count);
        Menu().Single(i => i.Header as string is "Background").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(kept.Background, window.Editor.Working.Panels[panel].Background);

        _library.Backgrounds.Remove(_library.Backgrounds.All()[^1].Id);
        ShowsOnMyAssets(window, "MyAssetsBackgroundsChip", "kinds-background-page-" + Name(layout, dark));
        window.Close();
    }

    private static PanelId Posing(MainWindow window, InterfaceLayout layout)
    {
        var character = window.ViewModel.Characters!.CreateCharacter();
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        editor.InsertCharacter(character.Id, panel);
        Dispatcher.UIThread.RunJobs();
        if (layout == InterfaceLayout.Ribbon)
        {
            var ribbon = In<PageEditorRibbon>(window).Single();
            ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "CharacterTab");
            Dispatcher.UIThread.RunJobs();
        }
        return panel;
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas, false)]
    [InlineData(InterfaceLayout.Canvas, true)]
    [InlineData(InterfaceLayout.Ribbon, false)]
    public void A_pose_is_kept_by_the_ready_made_ones_and_offered_there_to_everyone(InterfaceLayout layout, bool dark)
    {
        var name = layout == InterfaceLayout.Canvas ? "PoseGalleryButton" : "KeptPosesButton";
        var window = Open(layout, dark);
        var panel = Posing(window, layout);
        var editor = window.Editor;
        editor.ApplyPosePreset(panel, 0, PosePresets.Get(PosePreset.Run));
        Dispatcher.UIThread.RunJobs();
        if (layout == InterfaceLayout.Ribbon)
            Assert.DoesNotContain(In<Button>(window), b => b.Name == name && b.IsEffectivelyVisible); // nothing new to see
        else
        {
            var gallery = Named<DropDownButton>(window, name);
            Assert.DoesNotContain(In<Control>(Open(gallery)), c => c is KeptPosesPart && c.IsEffectivelyVisible);
            gallery.Flyout!.Hide();
        }

        editor.TurnHead(panel, 0, HeadDirection.Left);
        Dispatcher.UIThread.RunJobs();
        var button = Named<DropDownButton>(window, name);
        var content = Open(button);
        var keep = Named<Button>(content, "KeepPoseButton");
        LookTabTests.Snapshot(window, "kinds-pose-keep-" + Name(layout, dark));
        Click(keep);
        var kept = Assert.Single(_library.Poses.All());
        Assert.NotNull(kept.Data.HeadView);
        Assert.False(keep.IsEffectivelyVisible);
        button.Flyout!.Hide();
        window.Close();

        window = Open(layout, dark);
        panel = Posing(window, layout);
        editor = window.Editor;
        button = Named<DropDownButton>(window, name);
        content = Open(button);
        LookTabTests.Snapshot(window, "kinds-pose-gallery-" + Name(layout, dark));
        Click(Assert.Single(In<Button>(Named<ItemsControl>(content, "KeptPoses"))));
        Assert.False(button.Flyout!.IsOpen); // like a ready-made one
        var posed = editor.Working.Panels[panel].CharacterInstances[0];
        Assert.Equal((kept.Data.ViewAngle, kept.Data.HeadView), (posed.Pose.ViewAngle, posed.Pose.HeadView));
        LookTabTests.Snapshot(window, "kinds-pose-taken-" + Name(layout, dark));

        // Right-click › Pose has them too, with Keep only for one that isn't kept.
        var bounds = editor.CharacterBounds(posed);
        List<MenuItem> Menu() => ((IEnumerable<object>)In<PageCanvasControl>(window).Single().ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>().Single(i => i.Header as string is "Pose").ItemsSource!).OfType<MenuItem>().ToList();
        Assert.Equal(kept.Name, Menu()[^1].Header);
        editor.TurnHead(panel, 0, HeadDirection.Right);
        Menu().Single(i => i.Header as string is "Keep in My Assets").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(2, _library.Poses.All().Count);
        Menu().Single(i => i.Header as string == kept.Name).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(kept.Data.HeadView, editor.Working.Panels[panel].CharacterInstances[0].Pose.HeadView);

        _library.Poses.Remove(_library.Poses.All().Single(p => p.Id != kept.Id).Id);
        ShowsOnMyAssets(window, "MyAssetsPosesChip", "kinds-pose-page-" + Name(layout, dark));
        window.Close();
    }
}

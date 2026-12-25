using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.Localization;
using Stanley.ProjectModel.Characters;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The character editor and the Characters pane in Polish (docs/localisation.md), in both layouts. With
/// <c>STANLEY_SNAPSHOTS</c> naming a folder, pictures of each are saved there to look the layout over.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class CharacterLocalisationUiTests
{
    private static IEnumerable<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "");

    private static void Snapshot(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("STANLEY_SNAPSHOTS") is not { Length: > 0 } folder)
            return;
        Dispatcher.UIThread.RunJobs();
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static CharacterEditorViewModel NewCharacter(MainWindow window, bool fromShapes = false)
    {
        var characters = window.ViewModel.Characters!;
        (fromShapes ? characters.NewShapeCharacterCommand : characters.NewCharacterCommand).Execute(null);
        Dispatcher.UIThread.RunJobs();
        return characters.Items.Last().Editor;
    }

    [Fact]
    public void The_canvas_layouts_character_inspector_reads_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open();
        var editor = NewCharacter(window);
        var inspector = CanvasLayoutHarness.CharacterInspector(window);

        var texts = Texts(inspector).ToList();
        Assert.Contains("Ciało", texts);
        Assert.Contains("Typ sylwetki", texts);
        Assert.Contains("Wygląd", texts);
        Assert.DoesNotContain("Body", texts);
        Assert.DoesNotContain("Look", texts);
        Assert.Equal("Postać 1", editor.Working.Name); // a new character is named in the UI's language, and that's then the user's
        Assert.Equal("Postacie", window.ViewModel.Characters!.Title);
        Assert.StartsWith("Wybierz typ sylwetki", editor.Hint);
        Assert.Contains("w sekcji Wygląd", editor.Hint);
        Assert.Equal("Brak", editor.Gallery(StickerSlots.Headwear).Current);
        Assert.Equal("W tej kategorii nic nie jest założone", editor.Gallery(StickerSlots.Headwear).Choices[0].Tip);
        Snapshot(window, "pl-canvas-character");

        // Something worn, so the Sticker section shows.
        var gallery = editor.Gallery(StickerSlots.Top);
        editor.WearCommand.Execute(gallery.Choices[1]);
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Naklejka", Texts(inspector));
        inspector.GetVisualDescendants().OfType<TextBlock>().Last(t => t.IsEffectivelyVisible && t.Text == "Noszenie").BringIntoView();
        Snapshot(window, "pl-canvas-character-sticker");
        window.Close();
    }

    [Fact]
    public void The_canvas_layouts_inspector_for_a_character_built_from_shapes_reads_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open();
        var editor = NewCharacter(window, fromShapes: true);
        var inspector = CanvasLayoutHarness.CharacterInspector(window);

        Assert.Contains("Kształty", Texts(inspector));
        Snapshot(window, "pl-canvas-shapes");

        editor.SelectModule(ModulePart.Head);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Głowa", editor.SelectedModuleName);
        Assert.Contains("Głowa", Texts(inspector));
        Assert.StartsWith("Głowa: wybierz inny kształt w sekcji Głowa", editor.Hint);
        Snapshot(window, "pl-canvas-shapes-head");

        editor.SelectModule(ModulePart.Arms);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Ręce", editor.SelectedModuleName);
        Assert.Equal("Dłoń", editor.LimbEndName);
        Snapshot(window, "pl-canvas-shapes-arms");
        window.Close();
    }

    [Fact]
    public void The_ribbons_character_tabs_read_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);
        var editor = NewCharacter(window);
        var ribbon = window.GetVisualDescendants().OfType<CharacterEditorRibbon>().Single();
        var tabs = ribbon.GetVisualDescendants().OfType<TabControl>().First();

        var texts = Texts(ribbon).ToList();
        Assert.Contains("Ciało", texts);
        Assert.Contains("Wygląd", texts);
        Assert.Contains("Proporcje", texts);
        Assert.DoesNotContain("Body", texts);
        Assert.Contains("na karcie Wygląd", editor.Hint);
        Snapshot(window, "pl-ribbon-character-body");

        tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(t => t.Name == "LookTab");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Włosy", Texts(ribbon));
        Snapshot(window, "pl-ribbon-character-look");

        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices[1]);
        Dispatcher.UIThread.RunJobs();
        tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(t => t.Name == "StickerTab");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Krój", Texts(ribbon));
        Snapshot(window, "pl-ribbon-character-sticker");

        var shapes = NewCharacter(window, fromShapes: true);
        Dispatcher.UIThread.RunJobs();
        Snapshot(window, "pl-ribbon-shapes");
        shapes.SelectModule(ModulePart.Arms);
        Dispatcher.UIThread.RunJobs();
        var shapesRibbon = window.GetVisualDescendants().OfType<CharacterEditorRibbon>().Last(r => r.IsEffectivelyVisible);
        var shapeTabs = shapesRibbon.GetVisualDescendants().OfType<TabControl>().First();
        shapeTabs.SelectedItem = shapeTabs.Items.OfType<TabItem>().Single(t => t.Name == "ModuleTab");
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Ręce", Texts(shapesRibbon));
        Snapshot(window, "pl-ribbon-shapes-arms");
        window.Close();
    }
}

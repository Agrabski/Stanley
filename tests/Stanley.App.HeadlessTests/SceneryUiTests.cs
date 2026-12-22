using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>Generated scenery (docs/generators.md) in the window: Insert ▾ › Scenery and the inspector's section in the canvas layout, and the ribbon's gallery and tab.</summary>
[Collection("Page Editor Tests")]
public class SceneryUiTests
{
    private static T Named<T>(Control scope, string name) where T : Control =>
        scope.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Click(MainWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button Tile(Control tiles, Func<GeneratorRecipe, bool> which) =>
        tiles.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is GeneratorChoice choice && which(choice.Recipe));

    private static Control OpenInsertScenery(MainWindow window)
    {
        var toolbar = CanvasLayoutHarness.PageToolbar(window);
        var insert = Named<Button>(toolbar, "InsertButton");
        insert.Flyout!.ShowAt(insert);
        Dispatcher.UIThread.RunJobs();
        var content = (Control)((Flyout)insert.Flyout).Content!;
        Named<RadioButton>(content, "InsertSceneryPage").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        return content;
    }

    [Fact]
    public void A_plant_picked_from_Insert_lands_in_the_panel_and_the_inspector_changes_it_in_place()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        editor.Select(panel);
        GroupElement Group() => (GroupElement)editor.Working.Panels[panel].Elements[0];
        PlantRecipe Recipe() => (PlantRecipe)Group().Recipe!;

        var content = OpenInsertScenery(window);
        LookTabTests.Snapshot(window, "scenery-gallery");
        Click(window, Tile(Named<SceneryGallery>(content, "InsertSceneryGallery"), r => r is PlantRecipe { Kind: PlantKind.Tree }));
        Assert.False(CanvasLayoutHarness.PageToolbar(window).InsertFlyout.IsOpen);
        Assert.Equal(PlantKind.Tree, Recipe().Kind);
        Assert.Equal("Tree", CanvasLayoutHarness.PageInspector(window).Title);

        var section = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<ScenerySection>().Single();
        Assert.True(section.IsVisible);
        LookTabTests.Snapshot(window, "scenery-inspector");

        var before = Recipe();
        Click(window, Named<Button>(section, "ShuffleSceneryButton"));
        Assert.Equal(before with { Seed = before.Seed + 1 }, Recipe());

        Named<Slider>(section, "PlantFullnessSlider").Value = 80;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.8, Recipe().Fullness);

        Click(window, Named<DropDownButton>(section, "SceneryKindButton"));
        var kinds = (Control)((Flyout)Named<DropDownButton>(section, "SceneryKindButton").Flyout!).Content!;
        Click(window, Tile(kinds, r => r is PlantRecipe { Kind: PlantKind.Pine }));
        Assert.Equal(PlantKind.Pine, Recipe().Kind);
        Assert.Equal(0.8, Recipe().Fullness);
        Assert.False(((Flyout)Named<DropDownButton>(section, "SceneryKindButton").Flyout!).IsOpen);

        Click(window, Named<RadioButton>(section, "SceneryInFrontButton"));
        Assert.Equal(ElementLayer.Foreground, Group().Layer);

        Click(window, Named<Button>(section, "SceneryUngroupButton"));
        Assert.All(editor.Working.Panels[panel].Elements, e => Assert.IsType<ShapeElement>(e));
        Assert.False(section.IsVisible);
    }

    [Fact]
    public void A_buildings_sliders_follow_whichever_is_selected_without_changing_any()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        BuildingRecipe[] recipes = [new(BuildingKind.Skyscraper, 1, 20, 7, BuildingRoof.Flat), new(BuildingKind.Cottage, 2, 1, 3, BuildingRoof.Gable), new(BuildingKind.Apartments, 3, 6, 4, BuildingRoof.Mansard)];
        foreach (var recipe in recipes)
            editor.InsertGenerated(new GeneratorChoice(recipe));
        Dispatcher.UIThread.RunJobs();
        var section = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<ScenerySection>().Single();

        foreach (var i in new[] { 0, 1, 2, 1, 0, 2 })
        {
            editor.SelectElement(panel, i);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((recipes[i].Floors, recipes[i].Bays), (Named<Slider>(section, "BuildingFloorsSlider").Value, Named<Slider>(section, "BuildingBaysSlider").Value));
            Assert.Equal(recipes, editor.Working.Panels[panel].Elements.Select(e => ((GroupElement)e).Recipe));
        }
        LookTabTests.Snapshot(window, "building-inspector");

        Named<Slider>(section, "BuildingFloorsSlider").Value = 4;
        Click(window, Named<DropDownButton>(section, "BuildingRoofButton"));
        LookTabTests.Snapshot(window, "building-roofs");
        var flyout = (Flyout)Named<DropDownButton>(section, "BuildingRoofButton").Flyout!;
        Click(window, Tile((Control)flyout.Content!, r => r is BuildingRecipe { Roof: BuildingRoof.Hipped }));
        Assert.False(flyout.IsOpen);
        Assert.Equal(recipes[2] with { Floors = 4, Roof = BuildingRoof.Hipped }, editor.SelectedRecipe);
    }

    [Fact]
    public void A_drag_of_a_scenery_slider_is_one_undo_step()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        editor.InsertGenerated(editor.PlantChoices[0]);
        Dispatcher.UIThread.RunJobs();
        var before = editor.Working.Panels[panel].Elements[0];
        var slider = CanvasLayoutHarness.Find<Slider>(window, "PlantFullnessSlider")!;

        var at = slider.TranslatePoint(new Point(slider.Bounds.Width / 2, slider.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        for (var i = 1; i <= 5; i++)
            window.MouseMove(at + new Vector(i * 6, 0));
        window.MouseUp(at + new Vector(30, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(((PlantRecipe)((GroupElement)editor.Working.Panels[panel].Elements[0]).Recipe!).Fullness > 0.55);

        window.ViewModel.Workspace.History.Undo();
        Assert.Equal(before, editor.Working.Panels[panel].Elements[0]);
    }

    [Fact]
    public void The_ribbon_has_the_gallery_and_a_Scenery_tab()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var editor = window.Editor;
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var button = ribbon.FindControl<DropDownButton>("InsertSceneryButton")!;
        button.Flyout!.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        Click(window, Tile((Control)((Flyout)button.Flyout).Content!, r => r is PlantRecipe { Kind: PlantKind.Palm }));
        Assert.False(button.Flyout.IsOpen);

        var tab = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "SceneryTab");
        Assert.True(tab.IsVisible);
        ribbon.TabControl.SelectedItem = tab;
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "scenery-ribbon");
        editor.InsertGenerated(editor.BuildingChoices[0]);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "building-ribbon");
        var seed = editor.SelectedRecipe!.Seed;
        Click(window, ribbon.FindControl<Button>("ShuffleSceneryButton")!);
        Assert.Equal(seed + 1, editor.SelectedRecipe!.Seed);

        editor.ClearSelection();
        Dispatcher.UIThread.RunJobs();
        Assert.False(tab.IsVisible);
        Assert.NotSame(tab, ribbon.TabControl.SelectedItem);
    }
}

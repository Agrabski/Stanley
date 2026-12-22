using Stanley.EditorFramework;
using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Insert › Scenery and the settings of what it put on the page, through the page editor's view model.</summary>
public class GeneratedSceneryTests
{
    private static readonly Rect2D PanelBounds = new(10, 10, 120, 100);

    private static (PageEditorViewModel Editor, EditorHistory History, PanelId Panel) NewEditor()
    {
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(PanelBounds), null, [], []);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        return (new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), document), history, panelId);
    }

    private static GeneratorChoice Plant(PageEditorViewModel editor, PlantKind kind) => editor.PlantChoices.Single(c => ((PlantRecipe)c.Recipe).Kind == kind);

    [Fact]
    public void A_tile_puts_exactly_what_it_shows_in_the_panel_then_moves_on_to_another()
    {
        var (editor, history, panel) = NewEditor();
        var tile = Plant(editor, PlantKind.Tree);

        editor.InsertGeneratedCommand.Execute(tile);

        var group = Assert.IsType<GroupElement>(Assert.Single(editor.Working.Panels[panel].Elements));
        Assert.Equal(tile.Recipe, group.Recipe);
        Assert.Equal(tile.Preview.Children.Count, group.Children.Count);
        Assert.True(editor.IsGeneratedContext);
        Assert.True(editor.IsPlantContext);
        Assert.Equal("Tree", editor.GeneratorName);
        Assert.NotEqual(tile.Recipe, Plant(editor, PlantKind.Tree).Recipe);

        history.Undo();
        Assert.Empty(editor.Working.Panels[panel].Elements);
        Assert.False(editor.IsGeneratedContext);
    }

    [Fact]
    public void Shuffle_and_the_settings_draw_it_again_in_place_an_undo_step_each()
    {
        var (editor, history, panel) = NewEditor();
        editor.InsertGenerated(Plant(editor, PlantKind.Tree));
        GroupElement Group() => (GroupElement)editor.Working.Panels[panel].Elements[0];
        var first = Group();

        editor.ShuffleGeneratedCommand.Execute(null);
        Assert.Equal(first.Id, Group().Id);
        Assert.Equal(first.Recipe! with { Seed = first.Recipe.Seed + 1 }, Group().Recipe);
        history.Undo();
        Assert.Equal(first, Group());

        ((IDragGesture)editor).BeginDrag();
        foreach (var fullness in new[] { 60, 70.4, 90 })
            editor.PlantFullness = fullness;
        ((IDragGesture)editor).EndDrag();
        Assert.Equal(0.9, ((PlantRecipe)Group().Recipe!).Fullness);
        history.Undo();
        Assert.Equal(first, Group());

        var red = DrawingPalette.StandardColors.Single(c => c.Name == "Red");
        editor.SetGeneratorColorCommand.Execute(red);
        Assert.Equal(red.Color, editor.GeneratorColor);
        editor.SetGeneratorColorCommand.Execute(DrawingPalette.None);
        Assert.Equal(first.Recipe, Group().Recipe);
    }

    [Fact]
    public void Another_kind_keeps_a_colour_only_where_it_means_the_same()
    {
        var (editor, _, _) = NewEditor();
        editor.InsertGenerated(Plant(editor, PlantKind.Tree));
        var red = DrawingPalette.StandardColors.Single(c => c.Name == "Red");
        editor.SetGeneratorColorCommand.Execute(red);
        GeneratorChoice As(PlantKind kind) => editor.GeneratorKindChoices.Single(c => ((PlantRecipe)c.Recipe).Kind == kind);

        Assert.Null(As(PlantKind.Flowers).Recipe.Color);
        editor.SetGeneratorKindCommand.Execute(As(PlantKind.Bush));

        Assert.Equal("Bush", editor.GeneratorName);
        Assert.Equal(red.Color, editor.GeneratorColor);
    }

    [Fact]
    public void A_buildings_floors_width_roof_walls_and_windows_change_in_place_and_undo()
    {
        var (editor, history, panel) = NewEditor();
        var tile = new GeneratorChoice(new BuildingRecipe(BuildingKind.TownHouse, 7, 2, 2, BuildingRoof.Gable));
        editor.InsertGeneratedCommand.Execute(tile);
        BuildingRecipe Recipe() => (BuildingRecipe)((GroupElement)editor.Working.Panels[panel].Elements[0]).Recipe!;
        Assert.Equal(tile.Recipe, Recipe());
        Assert.Equal((true, false, "Town house"), (editor.IsBuildingContext, editor.IsPlantContext, editor.GeneratorName));

        editor.BuildingFloors = 5;
        editor.BuildingBays = 99;
        Assert.Equal((5, 4), (Recipe().Floors, Recipe().Bays));
        editor.SetBuildingPartCommand.Execute(editor.BuildingRoofChoices.Single(c => c.Name == "Stepped"));
        editor.SetBuildingPartCommand.Execute(editor.BuildingWallChoices.Single(c => c.Name == "Timber"));
        editor.SetBuildingPartCommand.Execute(editor.BuildingWindowChoices.Single(c => c.Name == "Arched"));
        Assert.Equal((BuildingRoof.Stepped, BuildingWalls.Timber, BuildingWindows.Arched), (Recipe().Roof, Recipe().Walls, Recipe().Windows));
        Assert.False(editor.HasGeneratorAccent);

        history.Undo();
        history.Undo();
        Assert.Equal((BuildingRoof.Stepped, ((BuildingRecipe)tile.Recipe).Walls), (Recipe().Roof, Recipe().Walls));
    }

    [Fact]
    public void Another_kind_of_building_keeps_what_it_can_have_and_stays_in_the_panel()
    {
        var (editor, _, panel) = NewEditor();
        editor.InsertGenerated(new GeneratorChoice(new BuildingRecipe(BuildingKind.Shop, 4, 3, 4, BuildingRoof.Gable, BuildingWalls.Brick, BuildingWindows.Arched)));
        BuildingRecipe As(BuildingKind kind) => editor.GeneratorKindChoices.Select(c => (BuildingRecipe)c.Recipe).Single(r => r.Kind == kind);

        Assert.Equal(((BuildingRecipe)editor.SelectedRecipe!) with { Kind = BuildingKind.TownHouse }, As(BuildingKind.TownHouse));
        Assert.InRange(As(BuildingKind.Skyscraper).Floors, 16, 26);
        editor.SetGeneratorKindCommand.Execute(new GeneratorChoice(As(BuildingKind.Skyscraper)));

        Assert.False(editor.HasBuildingWalls);
        Assert.Equal((8, 40), (editor.MinBuildingFloors, editor.MaxBuildingFloors));
        Assert.True(PanelElements.Bounds(editor.Working.Panels[panel].Elements[0]).Top >= PanelBounds.Top);
    }

    [Fact]
    public void Taken_apart_it_is_plain_shapes_with_nothing_left_to_shuffle()
    {
        var (editor, _, panel) = NewEditor();
        editor.InsertGenerated(Plant(editor, PlantKind.Cactus));
        Assert.Equal("Cactus", LayerLabels.ElementName(editor.SelectedElement!));

        editor.UngroupSelectionCommand.Execute(null);

        Assert.All(editor.Working.Panels[panel].Elements, e => Assert.IsType<ShapeElement>(e));
        Assert.False(editor.IsGeneratedContext);
        Assert.False(editor.ShuffleGeneratedCommand.CanExecute(null));
    }
}

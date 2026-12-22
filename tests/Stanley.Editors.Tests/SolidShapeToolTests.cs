using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>3D shapes through the page editor's view model: drawing one, seeing it from elsewhere, colouring it, taking it apart (docs/solid-shapes.md).</summary>
public class SolidShapeToolTests
{
    private static (PageEditorViewModel Editor, EditorHistory History, PanelId Panel) NewEditor()
    {
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(new Rect2D(10, 10, 120, 100)), null, [], []);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        return (new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), document), history, panelId);
    }

    private static SolidElement Draw(PageEditorViewModel editor, PanelId panel, SolidKind kind)
    {
        editor.UseSolidToolCommand.Execute(kind);
        editor.BeginDrawShape(panel);
        editor.UpdateDrawShape(new Point2D(20, 20), new Point2D(50, 45));
        return (SolidElement)editor.Working.Panels[panel].Elements[editor.CommitDrawShape()];
    }

    private static SolidElement Selected(PageEditorViewModel editor) => Assert.IsType<SolidElement>(editor.SelectedElement);

    [Fact]
    public void The_tool_drags_out_a_solid_in_one_undo_step_and_hands_back_with_it_selected()
    {
        var (editor, history, panel) = NewEditor();

        var solid = Draw(editor, panel, SolidKind.Pyramid);

        Assert.Equal((SolidKind.Pyramid, SolidView.AboveRight, new Rect2D(20, 20, 30, 25)), (solid.Shape, solid.View, solid.Bounds));
        Assert.Equal(PageEditorTool.Select, editor.Tool);
        Assert.True(editor.HasSelectedSolid);
        Assert.True(editor.IsShapeContext); // its colours are where any shape's are
        Assert.False(editor.CanEditPoints);
        Assert.True(editor.CanRotate);
        Assert.Equal("Pyramid", editor.SolidKindName);
        history.Undo();
        Assert.Empty(editor.Working.Panels[panel].Elements);
    }

    [Fact]
    public void Kind_and_angle_change_the_selected_one_a_step_each_and_the_next_one_drawn()
    {
        var (editor, history, panel) = NewEditor();
        Draw(editor, panel, SolidKind.Box);
        var changed = new List<string?>();
        editor.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        editor.SetSolidViewCommand.Execute(SolidView.BelowLeft);
        editor.SetSolidViewCommand.Execute(SolidView.BelowLeft); // nothing to do, nothing to undo
        Assert.Equal(SolidView.BelowLeft, Selected(editor).View);
        Assert.Contains(nameof(editor.SolidViewChoices), changed);
        Assert.Equal(SolidView.BelowLeft, editor.SolidViewChoices.Single(c => c.IsCurrent).View);

        // A round one has three angles, and remembers the one it was given for when it's a box again.
        editor.SetSolidKindCommand.Execute(SolidKind.Cylinder);
        Assert.Equal([SolidView.Above, SolidView.Front, SolidView.Below], editor.SolidViewChoices.Select(c => c.View));
        Assert.Equal(SolidView.Below, editor.CurrentSolidView);
        editor.SetSolidKindCommand.Execute(SolidKind.Box);
        Assert.Equal(SolidView.BelowLeft, editor.CurrentSolidView);

        Assert.Equal(SolidView.BelowLeft, Draw(editor, panel, SolidKind.Prism).View);

        history.Undo(); // the prism
        history.Undo(); // box again
        history.Undo(); // cylinder
        history.Undo(); // the angle
        Assert.Equal(SolidView.AboveRight, Assert.IsType<SolidElement>(Assert.Single(editor.Working.Panels[panel].Elements)).View);
    }

    [Fact]
    public void Fill_and_outline_are_the_shape_ones()
    {
        var (editor, _, panel) = NewEditor();
        Draw(editor, panel, SolidKind.Box);

        editor.SetFillColorCommand.Execute(DrawingPalette.StandardColors.Single(c => c.Name == "Green"));
        editor.SetStrokeColorCommand.Execute(DrawingPalette.None);

        Assert.Equal(ColorValue.FromHex("#00b050"), Selected(editor).Style.Fill);
        Assert.Null(Selected(editor).Style.Stroke);
        Assert.Equal(Selected(editor).Style, editor.CurrentShapeStyle);
    }

    [Fact]
    public void Converted_to_shapes_and_ungrouped_its_points_can_be_edited()
    {
        var (editor, history, panel) = NewEditor();
        var solid = Draw(editor, panel, SolidKind.Box);

        editor.ConvertSolidCommand.Execute(null);
        Assert.IsType<GroupElement>(editor.SelectedElement);
        Assert.False(editor.ConvertSolidCommand.CanExecute(null));

        editor.UngroupSelectionCommand.Execute(null);
        editor.SelectElement(panel, 0);
        Assert.True(editor.CanEditPoints);

        history.Undo();
        history.Undo();
        Assert.Equal(solid, Assert.Single(editor.Working.Panels[panel].Elements));
    }

    [Fact]
    public void The_Layers_pane_names_it_by_kind()
    {
        var (editor, _, panel) = NewEditor();
        var solid = Draw(editor, panel, SolidKind.Cone);

        Assert.Equal(("Cone", "SolidIcon"), (LayerLabels.ElementName(solid), LayerLabels.ElementIcon(solid)));
    }
}

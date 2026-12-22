using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Panels that aren't rectangles (docs/panel-shapes.md) at the view-model level: slanted splits and their drag, the shape gallery, Edit Outline, and what locking, re-tiling, copying and undo do with them.</summary>
public class PanelShapesViewModelTests
{
    private static readonly Rect2D PageBounds = new(0, 0, 210, 297);
    private static readonly Rect2D Bounds = new(10, 10, 190, 120);

    private static (EditorHistory History, PageEditorViewModel ViewModel, PanelId PanelId) NewEditor()
    {
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(Bounds), Background: null, CharacterInstances: [], Bubbles: []);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        return (history, new PageEditorViewModel(history, PageBounds, document), panelId);
    }

    private static PanelShapeChoice Choice(PageEditorViewModel vm, PanelKind kind) => vm.PanelShapeChoices.Single(c => c.Kind == kind);

    // ---------------------------------------------------------------- slanted split

    [Fact]
    public void A_slanted_split_makes_two_halves_in_one_undo_step_and_keeps_the_first_selected()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);

        vm.SplitSlantedColumnsCommand.Execute(null);

        Assert.Equal(2, vm.Working.PanelOrder.Count);
        Assert.Equal(panelId, vm.Working.PanelOrder[0]);
        Assert.Equal(panelId, vm.SelectedPanelId);
        Assert.All(vm.Working.Panels.Values, p => Assert.Equal(PanelKind.Slanted, p.Kind));
        var slant = Assert.Single(vm.SelectedPanelSlants);
        Assert.Equal(vm.Grid.GutterMm, slant.Gap, 9);

        history.Undo();
        Assert.Single(vm.Working.PanelOrder);
        Assert.Equal(PanelKind.Rectangle, vm.Working.Panels[panelId].Kind);
        Assert.Empty(vm.SelectedPanelSlants);
    }

    [Fact]
    public void Dragging_a_slants_end_is_one_undo_step_and_cancelling_puts_it_back()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitSlantedColumnsCommand.Execute(null);
        var slant = vm.SelectedPanelSlants[0];

        vm.BeginDragSlant(slant);
        vm.UpdateDragSlant(slant, SlantGrip.Start, 30, snapTolerance: 0);
        vm.UpdateDragSlant(slant, SlantGrip.Start, 20, snapTolerance: 0);
        vm.EndGesture(commit: true);

        var dragged = vm.SelectedPanelSlants[0];
        Assert.Equal(slant.Start + 20, dragged.Start, 9);
        Assert.Equal(slant.End, dragged.End, 9);
        Assert.Equal(slant.Gap, dragged.Gap, 9);

        vm.BeginDragSlant(dragged);
        vm.UpdateDragSlant(dragged, SlantGrip.Whole, -10, snapTolerance: 0);
        vm.EndGesture(commit: false);
        Assert.Equal(dragged.Start, vm.SelectedPanelSlants[0].Start, 9);

        history.Undo();
        Assert.Equal(slant.Start, vm.SelectedPanelSlants[0].Start, 9);
    }

    [Fact]
    public void Dragging_the_whole_slant_moves_both_ends()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitSlantedRowsCommand.Execute(null);
        var slant = vm.SelectedPanelSlants[0];
        Assert.Equal(BoundaryOrientation.Horizontal, slant.Orientation);

        vm.BeginDragSlant(slant);
        vm.UpdateDragSlant(slant, SlantGrip.Whole, 12, snapTolerance: 0);
        vm.EndGesture(commit: true);

        Assert.Equal(slant.Start + 12, vm.SelectedPanelSlants[0].Start, 9);
        Assert.Equal(slant.End + 12, vm.SelectedPanelSlants[0].End, 9);
    }

    [Fact]
    public void An_end_dragged_nearly_level_with_the_other_snaps_straight()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitSlantedColumnsCommand.Execute(null);
        var slant = vm.SelectedPanelSlants[0];

        vm.BeginDragSlant(slant);
        vm.UpdateDragSlant(slant, SlantGrip.Start, slant.End - slant.Start + 1.5, snapTolerance: 2);
        Assert.Single(vm.ActiveGuides);
        vm.EndGesture(commit: true);

        Assert.Equal(vm.SelectedPanelSlants[0].End, vm.SelectedPanelSlants[0].Start, 9);
    }

    [Fact]
    public void A_drag_that_would_cut_a_side_to_nothing_stops_at_the_last_place_that_worked()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitSlantedColumnsCommand.Execute(null);
        var slant = vm.SelectedPanelSlants[0];

        vm.BeginDragSlant(slant);
        vm.UpdateDragSlant(slant, SlantGrip.Start, 40, snapTolerance: 0);
        vm.UpdateDragSlant(slant, SlantGrip.Start, 500, snapTolerance: 0);
        vm.EndGesture(commit: true);

        Assert.Equal(slant.Start + 40, vm.SelectedPanelSlants[0].Start, 9);
    }

    [Fact]
    public void Only_a_rectangle_offers_the_slanted_split_and_the_tooltip_says_why()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        Assert.True(vm.SplitSlantedColumnsCommand.CanExecute(null));
        Assert.Contains("slanted line", vm.SplitSlantedColumnsTip, StringComparison.Ordinal);

        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Ellipse));
        Assert.False(vm.SplitSlantedColumnsCommand.CanExecute(null));
        Assert.Contains("rectangle first", vm.SplitSlantedRowsTip, StringComparison.Ordinal);
        Assert.True(vm.SplitColumnsCommand.CanExecute(null)); // an ellipse still splits straight, into two ellipses

        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Rectangle));
        vm.SplitSlantedColumnsCommand.Execute(null);
        Assert.False(vm.SplitColumnsCommand.CanExecute(null));
        Assert.False(vm.SplitSlantedColumnsCommand.CanExecute(null));
        Assert.Contains("rectangle first", vm.SplitColumnsTip, StringComparison.Ordinal);
    }

    // ---------------------------------------------------------------- the gallery

    [Fact]
    public void The_gallery_gives_the_selected_panel_a_shape_and_ticks_it()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);
        Assert.True(Choice(vm, PanelKind.Rectangle).IsCurrent);
        Assert.Equal("Rectangle", vm.PanelShapeName);

        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Ellipse));

        Assert.Equal(PanelKind.Ellipse, vm.Working.Panels[panelId].Kind);
        Assert.Equal(Bounds, vm.PanelBounds(panelId));
        Assert.True(Choice(vm, PanelKind.Ellipse).IsCurrent);
        Assert.False(Choice(vm, PanelKind.Rectangle).IsCurrent);
        Assert.Equal("Ellipse", vm.PanelShapeName);

        history.Undo();
        Assert.Equal(PanelKind.Rectangle, vm.Working.Panels[panelId].Kind);
        Assert.True(Choice(vm, PanelKind.Rectangle).IsCurrent);
    }

    [Fact]
    public void Picking_the_shape_it_already_has_leaves_nothing_to_undo()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);

        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Rectangle));

        Assert.False(history.CanUndo);
    }

    [Fact]
    public void A_shaped_panel_keeps_its_shape_when_resized_moved_and_re_tiled()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Hexagon));

        vm.BeginResizePanel(panelId);
        vm.UpdateResizePanel(panelId, new Rect2D(10, 10, 120, 90));
        vm.EndGesture(commit: true);
        Assert.Equivalent(PanelShapes.Hexagon(new Rect2D(10, 10, 120, 90)), vm.Working.Panels[panelId].Shape, strict: true);

        vm.ApplyLayoutPreset(PanelLayoutPresets.All.First(p => p.ColumnsPerRow.Count == 2));
        var retiled = vm.Working.Panels[panelId];
        Assert.Equal(PanelKind.Hexagon, retiled.Kind);
        Assert.Equivalent(PanelShapes.Hexagon(vm.PanelBounds(panelId)), retiled.Shape, strict: true);
    }

    [Fact]
    public void A_re_tile_straightens_slanted_halves_into_their_cells()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitSlantedColumnsCommand.Execute(null);

        vm.ApplyLayoutPreset(PanelLayoutPresets.All.First(p => p.ColumnsPerRow.SequenceEqual([1, 1])));

        Assert.Equal(2, vm.Working.PanelOrder.Count);
        Assert.All(vm.Working.Panels.Values, p =>
        {
            Assert.Equal(PanelKind.Rectangle, p.Kind);
            Assert.Equivalent(PanelShapes.Rectangle(AnchorRing.BoundingBox(p.Shape.Anchors)), p.Shape, strict: true);
        });
    }

    [Fact]
    public void A_locked_layout_allows_none_of_it()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsLayoutLocked = true;
        var before = vm.Working;

        Assert.False(vm.SplitSlantedColumnsCommand.CanExecute(null));
        Assert.False(vm.SetPanelShapeCommand.CanExecute(Choice(vm, PanelKind.Ellipse)));
        Assert.False(vm.CanSetPanelShape);
        Assert.False(vm.CanEditOutline);
        Assert.Contains("locked", vm.EditOutlineTip, StringComparison.Ordinal);
        vm.SplitPanelSlanted(panelId, BoundaryOrientation.Vertical);
        vm.SetPanelShape(panelId, PanelKind.Ellipse);
        vm.IsEditingOutline = true;

        Assert.Same(before, vm.Working);
        Assert.False(vm.IsEditingOutline);
    }

    [Fact]
    public void A_thought_cloud_is_offered_neither_a_shape_nor_its_outline()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.InsertThoughtCloud();

        Assert.True(vm.IsSelectedPanelCloud);
        Assert.False(vm.CanSetPanelShape);
        Assert.False(vm.CanEditOutline);
        Assert.False(vm.SplitSlantedColumnsCommand.CanExecute(null));
    }

    [Fact]
    public void Copying_and_pasting_a_shaped_panel_keeps_its_shape()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.BeginResizePanel(panelId);
        vm.UpdateResizePanel(panelId, new Rect2D(10, 10, 90, 60));
        vm.EndGesture(commit: true);
        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Burst));

        Assert.True(vm.Copy());
        Assert.True(vm.Paste());

        var pastedId = vm.SelectedPanelId!.Value;
        Assert.NotEqual(panelId, pastedId);
        Assert.Equal(PanelKind.Burst, vm.Working.Panels[pastedId].Kind);
        Assert.Equivalent(PanelShapes.Burst(vm.PanelBounds(pastedId)), vm.Working.Panels[pastedId].Shape, strict: true);
    }

    // ---------------------------------------------------------------- Edit Outline

    [Fact]
    public void Edit_outline_shows_the_panels_outline_as_the_points_being_edited()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        Assert.True(vm.CanEditOutline);

        vm.IsEditingOutline = true;

        Assert.True(vm.IsEditingOutline);
        Assert.True(vm.IsEditingPoints);
        Assert.Equal(vm.Working.Panels[panelId].Shape.Anchors, vm.PointShape!.Anchors);
        Assert.True(vm.PointShape.Closed);
        Assert.False(vm.CanCloseShape);
        Assert.False(vm.CanOpenShape);

        vm.IsEditingPoints = false; // Esc and Enter end it this way
        Assert.False(vm.IsEditingOutline);
    }

    [Fact]
    public void Dragging_a_point_of_the_outline_reshapes_the_panel_in_one_undo_step()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        vm.BeginMovePoint(panelId, -1, 1);
        vm.UpdateMovePoint(panelId, -1, 1, new Point2D(150, 40));
        vm.UpdateMovePoint(panelId, -1, 1, new Point2D(160, 30));
        vm.EndGesture(commit: true);

        var panel = vm.Working.Panels[panelId];
        Assert.Equal(PanelKind.Custom, panel.Kind);
        Assert.Equal(new Point2D(160, 30), panel.Shape.Anchors[1].Point);
        Assert.Equal(1, vm.SelectedPointIndex);
        Assert.True(vm.IsEditingOutline);
        Assert.Equal("Your own outline", vm.PanelShapeName);

        history.Undo();
        Assert.Equal(PanelKind.Rectangle, vm.Working.Panels[panelId].Kind);
        Assert.Equivalent(PanelShapes.Rectangle(Bounds), vm.Working.Panels[panelId].Shape, strict: true);
        Assert.True(vm.IsEditingOutline); // still the same panel, still selected
    }

    [Fact]
    public void A_point_cant_be_dragged_off_the_page()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        vm.BeginMovePoint(panelId, -1, 0);
        vm.UpdateMovePoint(panelId, -1, 0, new Point2D(5, 5));
        vm.UpdateMovePoint(panelId, -1, 0, new Point2D(-40, 5));
        vm.EndGesture(commit: true);

        Assert.Equal(new Point2D(5, 5), vm.Working.Panels[panelId].Shape.Anchors[0].Point);
    }

    [Fact]
    public void Pressing_the_outline_adds_a_point_which_the_drag_pulls_out()
    {
        var (history, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        var added = vm.BeginInsertPoint(panelId, -1, segment: 0, t: 0.5);
        Assert.Equal(1, added);
        vm.UpdateMovePoint(panelId, -1, added, new Point2D(105, 2));
        vm.EndGesture(commit: true);

        var panel = vm.Working.Panels[panelId];
        Assert.Equal(5, panel.Shape.Anchors.Count);
        Assert.Equal(new Point2D(105, 2), panel.Shape.Anchors[1].Point);
        Assert.Equal(PanelKind.Custom, panel.Kind);

        history.Undo();
        Assert.Equal(4, vm.Working.Panels[panelId].Shape.Anchors.Count);
        Assert.False(history.CanUndo);
    }

    [Fact]
    public void A_point_added_and_let_go_without_moving_is_one_more_point_on_the_same_outline()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        vm.BeginInsertPoint(panelId, -1, segment: 1, t: 0.25);
        vm.EndGesture(commit: true);

        var panel = vm.Working.Panels[panelId];
        Assert.Equal(5, panel.Shape.Anchors.Count);
        Assert.Equal(Bounds, vm.PanelBounds(panelId));
        Assert.Equal(new Point2D(200, 40), panel.Shape.Anchors[2].Point);
    }

    [Fact]
    public void A_point_is_made_smooth_deleted_and_nudged_like_a_shapes()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;
        vm.SelectPoint(2);
        Assert.True(vm.IsSelectedPointCorner);

        vm.IsSelectedPointSmooth = true;
        Assert.Equal(AnchorHandleKind.Smooth, vm.Working.Panels[panelId].Shape.Anchors[2].HandleKind);
        Assert.NotEqual(vm.Working.Panels[panelId].Shape.Anchors[2].Point, vm.Working.Panels[panelId].Shape.Anchors[2].OutHandle);

        vm.SelectPoint(0);
        vm.NudgeSelectedPoint(3, 4);
        Assert.Equal(new Point2D(13, 14), vm.Working.Panels[panelId].Shape.Anchors[0].Point);

        Assert.True(vm.DeletePointCommand.CanExecute(null));
        vm.DeletePointCommand.Execute(null);
        Assert.Equal(3, vm.Working.Panels[panelId].Shape.Anchors.Count);
        Assert.False(vm.HasSelectedPoint);

        vm.SelectPoint(0);
        Assert.False(vm.DeletePointCommand.CanExecute(null)); // a panel keeps at least three corners
    }

    [Fact]
    public void Selecting_something_else_ends_outline_editing_and_coming_back_doesnt_resume_it()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.SplitColumnsCommand.Execute(null);
        var other = vm.Working.PanelOrder[1];
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        vm.Select(other);
        Assert.False(vm.IsEditingOutline);
        Assert.False(vm.IsEditingPoints);

        vm.Select(panelId);
        Assert.False(vm.IsEditingOutline);
    }

    [Fact]
    public void Another_tool_ends_outline_editing()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;

        vm.Tool = PageEditorTool.Bubble;

        Assert.False(vm.IsEditingOutline);
    }

    [Fact]
    public void A_hand_edited_panel_is_resized_by_stretching_and_can_go_back_to_a_rectangle()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;
        vm.BeginMovePoint(panelId, -1, 1);
        vm.UpdateMovePoint(panelId, -1, 1, new Point2D(150, 10));
        vm.EndGesture(commit: true);
        Assert.False(vm.SplitColumnsCommand.CanExecute(null));

        vm.BeginResizePanel(panelId);
        vm.UpdateResizePanel(panelId, new Rect2D(10, 10, 95, 120));
        vm.EndGesture(commit: true);
        Assert.Equal(PanelKind.Custom, vm.Working.Panels[panelId].Kind);
        Assert.Equal(new Point2D(80, 10), vm.Working.Panels[panelId].Shape.Anchors[1].Point);

        vm.SetPanelShapeCommand.Execute(Choice(vm, PanelKind.Rectangle));
        Assert.Equal(PanelKind.Rectangle, vm.Working.Panels[panelId].Kind);
        Assert.Equivalent(PanelShapes.Rectangle(new Rect2D(10, 10, 95, 120)), vm.Working.Panels[panelId].Shape, strict: true);
        Assert.True(vm.SplitColumnsCommand.CanExecute(null));
    }

    [Fact]
    public void Editing_a_shapes_points_still_works_as_it_did()
    {
        var (_, vm, panelId) = NewEditor();
        vm.Select(panelId);
        vm.IsEditingOutline = true;
        var index = vm.AddFreeformShape(panelId, AnchorRing.Rectangle(new Rect2D(30, 30, 40, 40)), closed: true);

        Assert.False(vm.IsEditingOutline); // the shape is selected now, not the panel
        vm.IsEditingPoints = true;
        vm.BeginMovePoint(panelId, index, 0);
        vm.UpdateMovePoint(panelId, index, 0, new Point2D(25, 25));
        vm.EndGesture(commit: true);

        Assert.Equal(new Point2D(25, 25), ((ShapeElement)vm.Working.Panels[panelId].Elements[index]).Anchors[0].Point);
        Assert.Equal(PanelKind.Rectangle, vm.Working.Panels[panelId].Kind);
    }
}

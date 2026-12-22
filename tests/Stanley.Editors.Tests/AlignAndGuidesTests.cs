using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Arrange › Align and Distribute on a selection, and the smart guides a drag comes into line with (docs/align-and-guides.md).</summary>
public class AlignAndGuidesTests
{
    private static readonly Rect2D PanelBox = new(10, 10, 190, 190);

    private static (EditorHistory History, PageEditorViewModel ViewModel, PanelId PanelId) NewEditor()
    {
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(PanelBox), Background: null, CharacterInstances: [], Bubbles: []);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        return (history, new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), document), panelId);
    }

    private static int DrawBox(PageEditorViewModel vm, PanelId panelId, Rect2D box)
    {
        vm.Tool = PageEditorTool.Rectangle;
        vm.BeginDrawShape(panelId);
        vm.UpdateDrawShape(new Point2D(box.Left, box.Top), new Point2D(box.Right, box.Bottom));
        return vm.CommitDrawShape();
    }

    private static Rect2D BubbleBox(PageEditorViewModel vm, PanelId panelId, int index) =>
        AnchorRing.BoundingBox(vm.Working.Panels[panelId].Bubbles[index].Shape.Anchors);

    private static Rect2D CharacterBox(PageEditorViewModel vm, PanelId panelId, int index) =>
        vm.CharacterFrame(vm.Working.Panels[panelId].CharacterInstances[index]).Bounds;

    private static Rect2D ElementBox(PageEditorViewModel vm, PanelId panelId, int index) =>
        PanelElements.VisualBounds(vm.Working.Panels[panelId].Elements[index]);

    [Fact]
    public void Align_left_lines_up_a_bubble_a_character_and_a_shape_in_one_undo_step()
    {
        var (history, vm, panelId) = NewEditor();
        var bubble = vm.CreateBubble(panelId, new Point2D(120, 40));
        var character = vm.InsertCharacter(CharacterId.New(), panelId);
        var shape = DrawBox(vm, panelId, new Rect2D(30, 150, 40, 20));
        vm.ToggleSelect(panelId, bubbleIndex: bubble);
        vm.ToggleSelect(panelId, characterIndex: character);
        var before = vm.Working;
        var left = new[] { BubbleBox(vm, panelId, bubble).Left, CharacterBox(vm, panelId, character).Left, ElementBox(vm, panelId, shape).Left }.Min();

        Assert.True(vm.AlignLeftCommand.CanExecute(null));
        vm.AlignLeftCommand.Execute(null);

        Assert.Equal(left, BubbleBox(vm, panelId, bubble).Left, 6);
        Assert.Equal(left, CharacterBox(vm, panelId, character).Left, 6);
        Assert.Equal(left, ElementBox(vm, panelId, shape).Left, 6);
        Assert.Equal(3, vm.SelectionCount); // still selected, ready for the next one
        Assert.False(vm.AlignLeftCommand.CanExecute(null)); // nothing more to do

        history.Undo();
        Assert.Equal(before, vm.Working);
    }

    [Fact]
    public void One_thing_alone_lines_up_with_its_panel()
    {
        var (_, vm, panelId) = NewEditor();
        var shape = DrawBox(vm, panelId, new Rect2D(30, 150, 40, 20));

        vm.AlignCentreCommand.Execute(null);
        vm.AlignMiddleCommand.Execute(null);

        var box = ElementBox(vm, panelId, shape);
        Assert.Equal(PanelBox.MidX, box.MidX, 6);
        Assert.Equal(PanelBox.MidY, box.MidY, 6);
        Assert.False(vm.AlignCentreCommand.CanExecute(null));
        Assert.True(vm.AlignRightCommand.CanExecute(null));

        vm.AlignRightCommand.Execute(null);
        vm.AlignBottomCommand.Execute(null);
        box = ElementBox(vm, panelId, shape);
        Assert.Equal(PanelBox.Right, box.Right, 6);
        Assert.Equal(PanelBox.Bottom, box.Bottom, 6);
    }

    [Fact]
    public void A_turned_shape_lines_up_by_the_box_it_is_seen_in()
    {
        var (_, vm, panelId) = NewEditor();
        var shape = DrawBox(vm, panelId, new Rect2D(60, 60, 60, 10));
        vm.SelectedRotation = 90; // now 10 wide and 60 tall as seen

        vm.AlignLeftCommand.Execute(null);
        vm.AlignTopCommand.Execute(null);

        var seen = ElementBox(vm, panelId, shape);
        Assert.Equal(PanelBox.Left, seen.Left, 6);
        Assert.Equal(PanelBox.Top, seen.Top, 6);
        Assert.Equal(90, vm.Working.Panels[panelId].Elements[shape].Rotation);
    }

    [Fact]
    public void Nothing_to_line_up_leaves_the_buttons_off()
    {
        var (_, vm, panelId) = NewEditor();

        Assert.False(vm.CanAlign);
        Assert.False(vm.AlignLeftCommand.CanExecute(null));

        vm.Select(panelId); // a panel isn't lined up with anything
        Assert.False(vm.CanAlign);
        Assert.False(vm.AlignMiddleCommand.CanExecute(null));

        DrawBox(vm, panelId, new Rect2D(30, 30, 20, 20));
        Assert.True(vm.CanAlign);
        Assert.False(vm.CanDistribute);
        Assert.False(vm.DistributeHorizontallyCommand.CanExecute(null));
    }

    [Fact]
    public void Distribute_spaces_three_shapes_evenly_between_the_outermost_two()
    {
        var (history, vm, panelId) = NewEditor();
        var a = DrawBox(vm, panelId, new Rect2D(20, 20, 20, 20));
        var b = DrawBox(vm, panelId, new Rect2D(45, 50, 20, 20));
        var c = DrawBox(vm, panelId, new Rect2D(140, 100, 20, 20));
        Assert.False(vm.CanDistribute);
        vm.ToggleSelect(panelId, elementIndex: a);
        vm.ToggleSelect(panelId, elementIndex: b);
        var (first, last) = (ElementBox(vm, panelId, a), ElementBox(vm, panelId, c));
        var before = vm.Working;

        Assert.True(vm.CanDistribute);
        vm.DistributeHorizontallyCommand.Execute(null);

        var middle = ElementBox(vm, panelId, b);
        Assert.Equal(first, ElementBox(vm, panelId, a));
        Assert.Equal(last, ElementBox(vm, panelId, c));
        Assert.Equal(middle.Left - first.Right, last.Left - middle.Right, 6);
        Assert.False(vm.DistributeHorizontallyCommand.CanExecute(null));
        Assert.True(vm.DistributeVerticallyCommand.CanExecute(null));

        history.Undo();
        Assert.Equal(before, vm.Working);
    }

    [Fact]
    public void Lining_several_things_up_takes_a_bubbles_tail_along_but_a_bubble_alone_keeps_pointing_where_it_did()
    {
        var (_, vm, panelId) = NewEditor();
        var bubble = vm.CreateBubble(panelId, new Point2D(120, 60));
        vm.AddBubbleTail(panelId, bubble, new Point2D(120, 110));
        var shape = DrawBox(vm, panelId, new Rect2D(30, 150, 40, 20));
        vm.ToggleSelect(panelId, bubbleIndex: bubble);
        var boxBefore = BubbleBox(vm, panelId, bubble);
        var tipBefore = vm.Working.Panels[panelId].Bubbles[bubble].Tails[0].Target;

        vm.AlignLeftCommand.Execute(null);

        var by = BubbleBox(vm, panelId, bubble).Left - boxBefore.Left;
        Assert.Equal(ElementBox(vm, panelId, shape).Left, BubbleBox(vm, panelId, bubble).Left, 6);
        var tip = vm.Working.Panels[panelId].Bubbles[bubble].Tails[0].Target;
        Assert.Equal(tipBefore.X + by, tip.X, 6);
        Assert.Equal(tipBefore.Y, tip.Y, 6);

        vm.Select(panelId, bubble);
        vm.AlignRightCommand.Execute(null);

        Assert.Equal(PanelBox.Right, BubbleBox(vm, panelId, bubble).Right, 6);
        Assert.Equal(tip, vm.Working.Panels[panelId].Bubbles[bubble].Tails[0].Target);
    }

    [Fact]
    public void Things_tied_into_a_group_line_up_as_one()
    {
        var (_, vm, panelId) = NewEditor();
        var bubble = vm.CreateBubble(panelId, new Point2D(120, 60));
        var shape = DrawBox(vm, panelId, new Rect2D(30, 150, 40, 20));
        vm.ToggleSelect(panelId, bubbleIndex: bubble);
        vm.GroupSelectionCommand.Execute(null); // a bubble can't go inside a group, so the two are tied
        var apart = BubbleBox(vm, panelId, bubble).Left - ElementBox(vm, panelId, shape).Left;

        Assert.False(vm.CanDistribute);
        vm.AlignRightCommand.Execute(null); // one unit: against the panel

        Assert.Equal(PanelBox.Right, BubbleBox(vm, panelId, bubble).Right, 6);
        Assert.Equal(apart, BubbleBox(vm, panelId, bubble).Left - ElementBox(vm, panelId, shape).Left, 6);
    }

    [Fact]
    public void A_shortcut_id_finds_its_command()
    {
        var (_, vm, _) = NewEditor();

        Assert.Same(vm.AlignLeftCommand, vm.ArrangeCommandFor("AlignLeft"));
        Assert.Same(vm.DistributeVerticallyCommand, vm.ArrangeCommandFor("DistributeVertically"));
        Assert.Null(vm.ArrangeCommandFor("Copy"));
        Assert.All(KeyboardShortcuts.Current.All.Where(s => s.Group == "Arrange"), s => Assert.NotNull(vm.ArrangeCommandFor(s.Id)));
    }

    // ---------------------------------------------------------------- smart guides

    [Fact]
    public void A_dragged_shape_snaps_into_line_with_another_and_shows_the_guide_until_the_drag_ends()
    {
        var (_, vm, panelId) = NewEditor();
        var other = DrawBox(vm, panelId, new Rect2D(100, 120, 40, 20));
        var dragged = DrawBox(vm, panelId, new Rect2D(40, 40, 30, 20));
        var target = ElementBox(vm, panelId, other);
        var start = ElementBox(vm, panelId, dragged);

        vm.BeginMoveElement(panelId, dragged);
        var raw = target.Left - start.Left + 1.2; // 1.2mm short of lining the left edges up
        var (dx, dy) = vm.SnapToGuides(panelId, raw, 7, tolerance: 2);
        vm.UpdateMoveElement(panelId, dragged, dx, dy);

        Assert.Equal(target.Left, ElementBox(vm, panelId, dragged).Left, 6);
        Assert.Equal(7, dy);
        var guide = Assert.Single(vm.ActiveAlignGuides);
        Assert.True(guide.IsVertical);
        Assert.Equal(target.Left, guide.From.X, 6);

        // Further on, nothing is near: the drag is the pointer's again and the line goes.
        (dx, dy) = vm.SnapToGuides(panelId, raw + 13, 7, tolerance: 2);
        Assert.Equal(raw + 13, dx);
        Assert.Empty(vm.ActiveAlignGuides);

        vm.SnapToGuides(panelId, raw, 7, tolerance: 2);
        Assert.NotEmpty(vm.ActiveAlignGuides);
        vm.EndGesture(commit: true);
        Assert.Empty(vm.ActiveAlignGuides);
    }

    [Fact]
    public void A_dragged_shape_snaps_to_the_middle_of_its_panel()
    {
        var (_, vm, panelId) = NewEditor();
        var dragged = DrawBox(vm, panelId, new Rect2D(40, 40, 30, 20));
        var start = ElementBox(vm, panelId, dragged);

        vm.BeginMoveElement(panelId, dragged);
        var (dx, dy) = vm.SnapToGuides(panelId, PanelBox.MidX - start.MidX - 1, PanelBox.MidY - start.MidY + 1.5, tolerance: 2);
        vm.UpdateMoveElement(panelId, dragged, dx, dy);
        vm.EndGesture(commit: true);

        var box = ElementBox(vm, panelId, dragged);
        Assert.Equal(PanelBox.MidX, box.MidX, 6);
        Assert.Equal(PanelBox.MidY, box.MidY, 6);
    }

    [Fact]
    public void Snap_off_or_Alt_held_leaves_the_drag_alone()
    {
        var (_, vm, panelId) = NewEditor();
        var other = DrawBox(vm, panelId, new Rect2D(100, 120, 40, 20));
        var dragged = DrawBox(vm, panelId, new Rect2D(40, 40, 30, 20));
        var raw = ElementBox(vm, panelId, other).Left - ElementBox(vm, panelId, dragged).Left + 1.2;
        vm.BeginMoveElement(panelId, dragged);

        Assert.Equal((raw, 7), vm.SnapToGuides(panelId, raw, 7, tolerance: 0)); // Alt: the canvas passes no tolerance
        Assert.Empty(vm.ActiveAlignGuides);

        vm.SnapEnabled = false;
        Assert.Equal((raw, 7), vm.SnapToGuides(panelId, raw, 7, tolerance: 2));
        Assert.Empty(vm.ActiveAlignGuides);
        vm.EndGesture(commit: false);
    }

    [Fact]
    public void A_multi_selection_snaps_by_the_box_around_it_and_not_to_its_own_members()
    {
        var (_, vm, panelId) = NewEditor();
        var other = DrawBox(vm, panelId, new Rect2D(120, 150, 40, 20));
        var a = DrawBox(vm, panelId, new Rect2D(30, 30, 20, 20));
        var b = DrawBox(vm, panelId, new Rect2D(60, 60, 20, 20));
        vm.ToggleSelect(panelId, elementIndex: a);
        var around = Rect2D.Union([ElementBox(vm, panelId, a), ElementBox(vm, panelId, b)]);
        var target = ElementBox(vm, panelId, other);

        vm.BeginMoveSelection(panelId);
        Assert.Equal((0.5, 0.5), vm.SnapToGuides(panelId, 0.5, 0.5, tolerance: 2)); // its own boxes are no target
        var (dx, dy) = vm.SnapToGuides(panelId, target.Left - around.Right - 1, 20, tolerance: 2);
        vm.UpdateMoveSelection(panelId, dx, dy);
        vm.EndGesture(commit: true);

        Assert.Equal(target.Left, ElementBox(vm, panelId, b).Right, 6); // side by side with the other shape
    }

    [Fact]
    public void A_dragged_character_snaps_sideways_to_the_middle_of_its_panel()
    {
        var (_, vm, panelId) = NewEditor();
        var character = vm.InsertCharacter(CharacterId.New(), panelId);
        var start = CharacterBox(vm, panelId, character);

        vm.BeginMoveCharacter(panelId, character);
        vm.UpdateMoveCharacter(panelId, character, PanelBox.MidX - start.MidX + 1, 0, snapTolerance: 2);

        Assert.Equal(PanelBox.MidX, CharacterBox(vm, panelId, character).MidX, 6);
        Assert.Contains(vm.ActiveAlignGuides, g => g.IsVertical);
        vm.EndGesture(commit: true);
        Assert.Empty(vm.ActiveAlignGuides);
    }
}

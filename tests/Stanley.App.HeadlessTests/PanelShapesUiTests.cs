using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Panels that aren't rectangles (docs/panel-shapes.md) through the real window, in both layouts:
/// a slanted split and its dots, the shape gallery, Edit Outline by a double-click on the border,
/// and picking a shaped panel by its outline rather than its box.
/// </summary>
[Collection("Page Editor Tests")]
public class PanelShapesUiTests
{
    private static (MainWindow Window, PageCanvasControl Canvas, PanelId Panel, Rect2D Bounds) Open(bool canvasLayout = false)
    {
        MainWindow window;
        if (canvasLayout)
        {
            window = CanvasLayoutHarness.Open();
        }
        else
        {
            window = new MainWindow();
            window.Show();
        }
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var panelId = window.Editor.Working.PanelOrder[0];
        return (window, canvas, panelId, window.Editor.PanelBounds(panelId));
    }

    private static Point At(MainWindow window, PageCanvasControl canvas, Point2D p) =>
        canvas.TranslatePoint(canvas.PageToControl(p), window)!.Value;

    private static Point At(MainWindow window, PageCanvasControl canvas, double x, double y) => At(window, canvas, new Point2D(x, y));

    private static void Click(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Drag(MainWindow window, Point from, Point to)
    {
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        window.MouseMove(to);
        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static PageEditorRibbon PanelTab(MainWindow window)
    {
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "PanelTab");
        Dispatcher.UIThread.RunJobs();
        return ribbon;
    }

    private static T Named<T>(Control scope, string name) where T : Control =>
        scope.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Execute(Button button)
    {
        Assert.True(button.Command!.CanExecute(button.CommandParameter), $"{button.Name} can't do anything now");
        button.Command.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void The_Panel_tab_splits_along_a_slant_and_the_slants_dot_drags_both_halves()
    {
        var (window, canvas, panelId, bounds) = Open();
        var editor = window.Editor;
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        var ribbon = PanelTab(window);

        Execute(Named<Button>(ribbon, "SplitSlantedColumnsButton"));

        Assert.Equal(2, editor.Working.PanelOrder.Count);
        var slant = Assert.Single(editor.SelectedPanelSlants);
        // Having split it, the buttons that can't split a slanted half are off - and say why.
        Assert.False(Named<Button>(ribbon, "SplitSlantedColumnsButton").IsEffectivelyEnabled);
        Assert.False(Named<Button>(ribbon, "SplitColumnsButton").IsEffectivelyEnabled);
        Assert.Contains("rectangle first", ToolTip.GetTip(Named<Button>(ribbon, "SplitColumnsButton")) as string);

        // The dot at the slant's top end is a hand to drag; the slanted gutter itself drags sideways.
        window.MouseMove(At(window, canvas, slant.StartPoint));
        Assert.Equal(StandardCursorType.Hand, canvas.CursorType);
        window.MouseMove(At(window, canvas, (slant.Start + slant.End) / 2, bounds.MidY));
        Assert.Equal(StandardCursorType.SizeWestEast, canvas.CursorType);

        var from = At(window, canvas, slant.StartPoint);
        Drag(window, from, new Point(from.X - 60, from.Y));

        var leaned = Assert.Single(editor.SelectedPanelSlants);
        Assert.True(leaned.Start < slant.Start - 5, $"the top end should have followed the pointer left, but went from {slant.Start} to {leaned.Start}");
        Assert.Equal(slant.End, leaned.End, 6);
        Assert.Equal(slant.Gap, leaned.Gap, 6);
        Assert.Equal(bounds.Top, leaned.From, 6); // it slid along the top edge, never off it

        window.History.Undo();
        Assert.Equal(slant.Start, Assert.Single(editor.SelectedPanelSlants).Start, 6);
    }

    [Fact]
    public void A_click_picks_the_slanted_half_it_lands_in_not_the_one_whose_box_it_is_in()
    {
        var (window, canvas, panelId, bounds) = Open();
        var editor = window.Editor;
        editor.SplitPanelSlanted(panelId, BoundaryOrientation.Vertical);
        var second = editor.Working.PanelOrder[1];
        editor.Select(panelId);
        var slant = editor.SelectedPanelSlants[0];
        editor.ClearSelection();
        Dispatcher.UIThread.RunJobs();

        // The slant leans right at the top: just left of its bottom end at the top of the panels is
        // well inside the first half - and inside the second half's box too.
        var inFirst = new Point2D((slant.Start + slant.End) / 2, bounds.Top + bounds.Height * 0.1);
        Assert.True(inFirst.X > editor.PanelBounds(second).Left, "the point should be inside the second half's box for this to test anything");
        Click(window, At(window, canvas, inFirst));
        Assert.Equal(panelId, editor.SelectedPanelId);

        var inSecond = new Point2D((slant.Start + slant.End) / 2, bounds.Bottom - bounds.Height * 0.1);
        Click(window, At(window, canvas, inSecond));
        Assert.Equal(second, editor.SelectedPanelId);
    }

    [Fact]
    public void The_Panel_tabs_Shape_gallery_makes_the_panel_an_ellipse_and_its_corner_is_no_longer_in_it()
    {
        var (window, canvas, panelId, bounds) = Open();
        var editor = window.Editor;
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        var ribbon = PanelTab(window);
        var shape = Named<DropDownButton>(ribbon, "PanelShapeButton");
        Assert.True(shape.IsEffectivelyEnabled);

        shape.Flyout!.ShowAt(shape);
        Dispatcher.UIThread.RunJobs();
        var picker = ((Flyout)shape.Flyout).Content as PanelShapePicker;
        Assert.NotNull(picker);
        var buttons = picker.GetVisualDescendants().OfType<RadioButton>().ToList();
        Assert.Equal(PanelShapeEditing.Gallery.Count, buttons.Count);
        Assert.True(buttons[0].IsChecked); // Rectangle, what it is now
        var ellipse = buttons.Single(b => b.CommandParameter is PanelShapeChoice { Kind: PanelKind.Ellipse });
        ellipse.Command!.Execute(ellipse.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        shape.Flyout.Hide();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(PanelKind.Ellipse, editor.Working.Panels[panelId].Kind);
        Assert.Equal(bounds, editor.PanelBounds(panelId));

        // The middle of the ellipse is the panel; the corner of its box is bare page.
        editor.ClearSelection();
        Click(window, At(window, canvas, bounds.Left + bounds.Width * 0.04, bounds.Top + bounds.Height * 0.04));
        Assert.Null(editor.SelectedPanelId);
        Click(window, At(window, canvas, bounds.MidX, bounds.MidY));
        Assert.Equal(panelId, editor.SelectedPanelId);
    }

    [Fact]
    public void Double_clicking_a_panels_border_edits_its_outline_and_dragging_a_corner_reshapes_it()
    {
        var (window, canvas, panelId, bounds) = Open();
        var editor = window.Editor;
        // Smaller than the page's live area, so its corners can be pulled out.
        editor.BeginResizePanel(panelId);
        editor.UpdateResizePanel(panelId, new Rect2D(bounds.Left + 30, bounds.Top + 30, bounds.Width - 60, bounds.Height - 60));
        editor.EndGesture(commit: true);
        bounds = editor.PanelBounds(panelId);
        Dispatcher.UIThread.RunJobs();

        window.DoubleClick(At(window, canvas, bounds.MidX, bounds.Top));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(panelId, editor.SelectedPanelId);
        Assert.True(editor.IsEditingOutline);
        Assert.Contains("Editing points", editor.Hint);

        var corner = At(window, canvas, bounds.Right, bounds.Bottom);
        Drag(window, corner, new Point(corner.X - 40, corner.Y - 30));

        var panel = editor.Working.Panels[panelId];
        Assert.Equal(PanelKind.Custom, panel.Kind);
        Assert.Equal(4, panel.Shape.Anchors.Count);
        Assert.True(panel.Shape.Anchors[2].Point.X < bounds.Right - 3 && panel.Shape.Anchors[2].Point.Y < bounds.Bottom - 3,
            $"the corner should have followed the pointer in, but is at {panel.Shape.Anchors[2].Point}");
        Assert.Equal(new Point2D(bounds.Left, bounds.Top), panel.Shape.Anchors[0].Point);

        // Pressing the outline pulls a new point out of it.
        var left = At(window, canvas, bounds.Left, bounds.MidY);
        Drag(window, left, new Point(left.X - 25, left.Y));
        Assert.Equal(5, editor.Working.Panels[panelId].Shape.Anchors.Count);

        // Delete takes the selected point away, never the panel; Esc is done.
        canvas.Focus();
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(4, editor.Working.Panels[panelId].Shape.Anchors.Count);
        Assert.Single(editor.Working.PanelOrder);
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(editor.IsEditingOutline);
        Assert.Equal(panelId, editor.SelectedPanelId);
    }

    [Fact]
    public void The_Panel_tabs_Edit_Outline_button_follows_the_mode_and_its_point_buttons_the_selected_point()
    {
        var (window, _, panelId, _) = Open();
        var editor = window.Editor;
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        var ribbon = PanelTab(window);
        var edit = Named<ToggleButton>(ribbon, "EditOutlineButton");
        var corner = Named<RadioButton>(ribbon, "OutlineCornerPointButton");
        Assert.False(corner.IsEffectivelyVisible);

        edit.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsEditingOutline);
        Assert.True(corner.IsEffectivelyVisible);
        Assert.False(corner.IsEnabled);

        editor.SelectPoint(1);
        Dispatcher.UIThread.RunJobs();
        Assert.True(corner.IsChecked);
        Named<RadioButton>(ribbon, "OutlineSmoothPointButton").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(AnchorHandleKind.Smooth, editor.Working.Panels[panelId].Shape.Anchors[1].HandleKind);

        editor.IsLayoutLocked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(editor.IsEditingOutline);
        Assert.False(edit.IsChecked);
        Assert.False(edit.IsEnabled);
    }

    [Fact]
    public void The_right_click_menu_offers_the_slanted_splits_the_shapes_and_the_outline()
    {
        var (window, canvas, panelId, bounds) = Open();
        var editor = window.Editor;

        var items = canvas.ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>().ToList();
        var shape = items.Single(i => i.Header as string == "Shape");
        var shapes = ((IEnumerable<MenuItem>)shape.ItemsSource!).ToList();
        Assert.Equal(PanelShapeEditing.Gallery.Select(PanelShapeEditing.Name), shapes.Select(s => s.Header as string));
        Assert.True(shapes[0].IsChecked);
        Assert.Contains(items, i => i.Header as string == "Edit outline" && i.IsEnabled);

        shapes.Single(s => s.Header as string == "Burst").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(PanelKind.Burst, editor.Working.Panels[panelId].Kind);

        // A burst isn't a rectangle: the slanted splits are greyed out, the straight ones still there.
        items = canvas.ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>().ToList();
        Assert.False(items.Single(i => i.Header as string == "Split side by side, slanted").IsEnabled);
        Assert.True(items.Single(i => i.Header as string == "Split side by side").IsEnabled);

        editor.SetPanelShape(panelId, PanelKind.Rectangle);
        items = canvas.ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>().ToList();
        items.Single(i => i.Header as string == "Split top and bottom, slanted").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Equal(2, editor.Working.PanelOrder.Count);
        Assert.All(editor.Working.Panels.Values, p => Assert.Equal(PanelKind.Slanted, p.Kind));
    }

    [Fact]
    public void The_canvas_layouts_Panel_section_reaches_all_of_it()
    {
        var (window, _, panelId, _) = Open(canvasLayout: true);
        var editor = window.Editor;
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        var section = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<PanelSection>().Single();

        // The gallery is in line: six shapes, the rectangle pressed in.
        var buttons = Named<PanelShapePicker>(section, "PanelShapes").GetVisualDescendants().OfType<RadioButton>().ToList();
        Assert.Equal(PanelShapeEditing.Gallery.Count, buttons.Count);
        Assert.True(buttons[0].IsChecked);
        var rounded = buttons.Single(b => b.CommandParameter is PanelShapeChoice { Kind: PanelKind.Rounded });
        rounded.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var middle = rounded.TranslatePoint(new Point(rounded.Bounds.Width / 2, rounded.Bounds.Height / 2), window)!.Value;
        Click(window, middle);
        Assert.Equal(PanelKind.Rounded, editor.Working.Panels[panelId].Kind);
        buttons = Named<PanelShapePicker>(section, "PanelShapes").GetVisualDescendants().OfType<RadioButton>().ToList();
        Assert.True(buttons.Single(b => b.CommandParameter is PanelShapeChoice { Kind: PanelKind.Rounded }).IsChecked);

        // Edit Outline and its point buttons.
        var edit = Named<ToggleButton>(section, "EditOutlineButton");
        edit.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.True(editor.IsEditingOutline);
        Assert.True(Named<Grid>(section, "OutlinePointTools").IsVisible);
        editor.SelectPoint(0);
        Dispatcher.UIThread.RunJobs();
        Execute(Named<Button>(section, "OutlineDeletePointButton"));
        Assert.Equal(7, editor.Working.Panels[panelId].Shape.Anchors.Count);
        Assert.Equal(PanelKind.Custom, editor.Working.Panels[panelId].Kind);
        edit.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.False(editor.IsEditingOutline);

        // A hand-edited outline can't be split - the buttons are off and say what to do - until Rectangle brings it back.
        Assert.False(Named<Button>(section, "SplitSlantedRowsButton").IsEffectivelyEnabled);
        Assert.Contains("rectangle first", ToolTip.GetTip(Named<Button>(section, "SplitSlantedRowsButton")) as string);
        editor.SetPanelShape(panelId, PanelKind.Rectangle);
        Dispatcher.UIThread.RunJobs();
        Execute(Named<Button>(section, "SplitSlantedRowsButton"));
        Assert.Equal(2, editor.Working.PanelOrder.Count);
        Assert.Single(editor.SelectedPanelSlants);
    }
}

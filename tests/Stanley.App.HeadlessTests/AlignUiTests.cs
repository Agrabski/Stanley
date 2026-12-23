using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Align, distribute and smart guides through the window (docs/align-and-guides.md): the
/// inspector's rows, Home › Arrange › Align, the right-click menu, the shortcuts, and a real
/// pointer drag coming into line. What they do to the page is in Stanley.Editors.Tests'
/// AlignAndGuidesTests.
/// </summary>
[Collection("Page Editor Tests")]
public class AlignUiTests
{
    private static (MainWindow Window, PageEditorViewModel Editor, PageCanvasControl Canvas, PanelId Panel, Rect2D Bounds) Open(InterfaceLayout layout = InterfaceLayout.Canvas)
    {
        var window = CanvasLayoutHarness.Open(layout: layout);
        var editor = window.Editor;
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var panelId = editor.Working.PanelOrder[0];
        return (window, editor, canvas, panelId, editor.PanelBounds(panelId));
    }

    private static int DrawBox(PageEditorViewModel editor, PanelId panelId, Rect2D box)
    {
        editor.Tool = PageEditorTool.Rectangle;
        editor.BeginDrawShape(panelId);
        editor.UpdateDrawShape(new Point2D(box.Left, box.Top), new Point2D(box.Right, box.Bottom));
        var index = editor.CommitDrawShape();
        Dispatcher.UIThread.RunJobs();
        return index;
    }

    private static Rect2D Box(PageEditorViewModel editor, PanelId panelId, int index) =>
        PanelElements.VisualBounds(editor.Working.Panels[panelId].Elements[index]);

    private static Point At(MainWindow window, PageCanvasControl canvas, Point2D p) => canvas.TranslatePoint(canvas.PageToControl(p), window)!.Value;

    private static T InArrange<T>(MainWindow window, string name) where T : Control =>
        CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<ArrangeSection>().Single()
            .GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [Fact]
    public void The_inspectors_Align_row_lines_the_selection_up_and_Distribute_shows_for_three()
    {
        var (window, editor, _, panelId, bounds) = Open();
        var a = DrawBox(editor, panelId, new Rect2D(bounds.Left + 20, bounds.Top + 20, 20, 20));
        var b = DrawBox(editor, panelId, new Rect2D(bounds.Left + 50, bounds.Top + 60, 30, 20));
        var c = DrawBox(editor, panelId, new Rect2D(bounds.Left + 110, bounds.Top + 30, 20, 30));

        // One thing: Align shows (against the panel), Distribute doesn't.
        Assert.True(InArrange<DockPanel>(window, "AlignRow").IsVisible);
        Assert.False(InArrange<DockPanel>(window, "DistributeRow").IsVisible);
        foreach (var name in new[] { "AlignLeft", "AlignCentre", "AlignRight", "AlignTop", "AlignMiddle", "AlignBottom", "DistributeHorizontally", "DistributeVertically" })
        {
            var button = InArrange<Button>(window, name + "Button");
            Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(button) as string), $"{name} has no tooltip");
            Assert.Equal(name, Shortcut.GetFor(button));
        }

        editor.ToggleSelect(panelId, elementIndex: a);
        editor.ToggleSelect(panelId, elementIndex: b);
        Dispatcher.UIThread.RunJobs();
        Assert.True(InArrange<DockPanel>(window, "DistributeRow").IsVisible);
        LookTabTests.Snapshot(window, "align-inspector-rows");

        var top = InArrange<Button>(window, "AlignTopButton");
        Assert.True(top.IsEffectivelyEnabled);
        top.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Box(editor, panelId, a).Top, Box(editor, panelId, b).Top, 6);
        Assert.Equal(Box(editor, panelId, a).Top, Box(editor, panelId, c).Top, 6);
        Assert.False(top.IsEffectivelyEnabled); // nothing left for it to do

        InArrange<Button>(window, "DistributeHorizontallyButton").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Box(editor, panelId, b).Left - Box(editor, panelId, a).Right, Box(editor, panelId, c).Left - Box(editor, panelId, b).Right, 6);
        LookTabTests.Snapshot(window, "align-top-distributed");

        // Nothing in a panel selected: no Align row to press.
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        Assert.False(InArrange<DockPanel>(window, "AlignRow").IsVisible);
        window.Close();
    }

    [Fact]
    public void The_ribbons_Arrange_group_has_an_Align_menu_that_does_the_same()
    {
        var (window, editor, _, panelId, bounds) = Open(InterfaceLayout.Ribbon);
        var home = window.RibbonBarControl.GetVisualDescendants().OfType<HomeRibbonTab>().Single();
        var button = home.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AlignButton");
        Assert.False(button.IsEffectivelyEnabled);

        var shape = DrawBox(editor, panelId, new Rect2D(bounds.Left + 20, bounds.Top + 20, 20, 20));
        Assert.True(button.IsEffectivelyEnabled);

        LookTabTests.Snapshot(window, "align-ribbon");
        var menu = Assert.IsType<MenuFlyout>(button.Flyout);
        menu.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var items = menu.Items.OfType<MenuItem>().ToList();
        Assert.Equal(8, items.Count);
        Assert.All(items, item => Assert.NotNull(item.Command));
        Assert.False(items.Single(i => i.Name == "DistributeHorizontallyItem").IsEffectivelyEnabled);
        var centre = items.Single(i => i.Name == "AlignCentreItem");
        Assert.NotNull(centre.InputGesture); // Alt+H, shown in the menu
        centre.Command!.Execute(null);
        menu.Hide();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(bounds.MidX, Box(editor, panelId, shape).MidX, 6);
        window.Close();
    }

    [Fact]
    public void Right_click_offers_Align_and_the_shortcut_lines_things_up()
    {
        var (window, editor, canvas, panelId, bounds) = Open();
        var a = DrawBox(editor, panelId, new Rect2D(bounds.Left + 20, bounds.Top + 20, 20, 20));
        var b = DrawBox(editor, panelId, new Rect2D(bounds.Left + 60, bounds.Top + 60, 30, 20));
        var onB = Box(editor, panelId, b);

        // One shape: Align ▸ against the panel, without Distribute.
        var align = canvas.ContextMenuItems(new Point2D(onB.Left, onB.Top + onB.Height / 4)).OfType<MenuItem>().Single(i => i.Header as string == "Align");
        var choices = ((IEnumerable<Control>)align.ItemsSource!).OfType<MenuItem>().ToList();
        Assert.Equal(["Left", "Centre", "Right", "Top", "Middle", "Bottom"], choices.Select(i => (string)i.Header!));

        // Two: the whole selection's menu has it too.
        editor.ToggleSelect(panelId, elementIndex: a);
        Dispatcher.UIThread.RunJobs();
        var onA = Box(editor, panelId, a);
        align = canvas.ContextMenuItems(new Point2D(onA.Left, onA.Top + onA.Height / 4)).OfType<MenuItem>().Single(i => i.Header as string == "Align");
        Assert.Equal(2, editor.SelectionCount);

        // Alt+A, with the page focused.
        canvas.Focus();
        window.KeyPress(Key.A, RawInputModifiers.Alt, PhysicalKey.A, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Box(editor, panelId, a).Left, Box(editor, panelId, b).Left, 6);

        // And the menu's own item: bottoms in line.
        ((IEnumerable<Control>)align.ItemsSource!).OfType<MenuItem>().Single(i => (string)i.Header! == "Bottom")
            .RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(Box(editor, panelId, a).Bottom, Box(editor, panelId, b).Bottom, 6);
        window.Close();
    }

    [Fact]
    public void Dragging_a_shape_near_anothers_edge_snaps_it_into_line_and_shows_a_guide_while_the_drag_lasts()
    {
        var (window, editor, canvas, panelId, bounds) = Open();
        var other = DrawBox(editor, panelId, new Rect2D(bounds.Left + 90, bounds.Top + 90, 40, 20));
        var dragged = DrawBox(editor, panelId, new Rect2D(bounds.Left + 20, bounds.Top + 20, 30, 20));
        var target = Box(editor, panelId, other);
        var start = Box(editor, panelId, dragged);

        // Three screen pixels short of lining the left edges up - well inside the pull.
        // (An unfilled shape is picked up by its outline, between its handles.)
        var from = At(window, canvas, new Point2D(start.Left, start.Top + start.Height / 4));
        var to = At(window, canvas, new Point2D(target.Left, start.Top + start.Height / 4 + 12)) + new Vector(3, 0);
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(target.Left, Box(editor, panelId, dragged).Left, 6);
        Assert.Contains(editor.ActiveAlignGuides, g => g.IsVertical && Math.Abs(g.From.X - target.Left) < 1e-6);
        LookTabTests.Snapshot(window, "smart-guide");

        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Empty(editor.ActiveAlignGuides);
        Assert.Equal(target.Left, Box(editor, panelId, dragged).Left, 6);

        // With Snap switched off the same drag goes just where the pointer does.
        editor.SnapEnabled = false;
        var back = Box(editor, panelId, dragged);
        from = At(window, canvas, new Point2D(back.Left, back.Top + back.Height / 4));
        to = from + new Vector(3, 40);
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(back.Left + 3 / canvas.Zoom, Box(editor, panelId, dragged).Left, 3);
        window.Close();
    }
}

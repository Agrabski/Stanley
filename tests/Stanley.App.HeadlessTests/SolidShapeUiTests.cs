using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>3D shapes in the canvas layout: picked from the Shapes menu, placed on the page, turned to another angle in the inspector (docs/solid-shapes.md).</summary>
[Collection("Page Editor Tests")]
public class SolidShapeUiTests
{
    private static T Named<T>(Control scope, string name) where T : Control =>
        scope.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Click(MainWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        ClickAt(window, control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value);
    }

    private static void ClickAt(MainWindow window, Point at)
    {
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static RadioButton Choice(Control section, string tip) =>
        section.GetVisualDescendants().OfType<RadioButton>().Single(b => ToolTip.GetTip(b) as string == tip);

    /// <summary>Saves what the window looks like, only when STANLEY_UI_SNAPSHOTS names a folder.</summary>
    private static void Snapshot(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("STANLEY_UI_SNAPSHOTS") is not { Length: > 0 } dir)
            return;
        Directory.CreateDirectory(dir);
        using var frame = window.CaptureRenderedFrame();
#pragma warning disable CS0618 // the non-obsolete overload needs an encoder options type we have no concrete one of
        frame?.Save(Path.Combine(dir, name + ".png"));
#pragma warning restore CS0618
    }

    [Fact]
    public void A_box_from_the_Shapes_menu_is_placed_with_a_click_and_seen_from_another_angle_in_the_inspector()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var editor = window.Editor;
            var panel = editor.Working.PanelOrder[0];
            var bounds = editor.PanelBounds(panel);
            var toolbar = CanvasLayoutHarness.PageToolbar(window);
            var section = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<SolidSection>().Single();
            Assert.False(section.IsVisible);

            var chevron = Named<Button>(toolbar, "ShapeMenuButton");
            var menu = (MenuFlyout)chevron.Flyout!;
            menu.ShowAt(chevron);
            Dispatcher.UIThread.RunJobs();
            var item = menu.Items.OfType<MenuItem>().Single(i => i.Name == "BoxToolItem");
            item.Command!.Execute(item.CommandParameter);
            Snapshot(window, "solid-menu");
            menu.Hide();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(PageEditorTool.Solid, editor.Tool);
            Assert.True(Named<RadioButton>(toolbar, "SolidToolButton") is { IsVisible: true, IsChecked: true });
            Assert.False(Named<RadioButton>(toolbar, "RectangleToolButton").IsVisible);
            Assert.True(section.IsVisible); // the next one's kind and angle
            Assert.Equal("New shape", CanvasLayoutHarness.PageInspector(window).Title);

            var canvas = window.GetVisualDescendants().OfType<PageEditorView>().Single().Canvas;
            ClickAt(window, canvas.TranslatePoint(canvas.PageToControl(new Point2D(bounds.MidX, bounds.MidY)), window)!.Value);
            var placed = Assert.IsType<SolidElement>(Assert.Single(editor.Working.Panels[panel].Elements));
            Assert.Equal(placed.Bounds.Width, placed.Bounds.Height, 1e-6); // a cube
            Assert.Equal("Box", CanvasLayoutHarness.PageInspector(window).Title);
            Assert.True(CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<ShapeSection>().Single().IsVisible); // its colours
            Assert.False(CanvasLayoutHarness.Find<ToggleButton>(window, "EditPointsButton")!.IsEffectivelyVisible);
            editor.SetFillColorCommand.Execute(DrawingPalette.StandardColors.Single(c => c.Name == "Light Blue"));

            Click(window, Choice(section, "From below, left"));
            Assert.Equal(SolidView.BelowLeft, editor.SelectedSolid!.View);
            Assert.True(Choice(section, "From below, left").IsChecked);
            Snapshot(window, "solid-box");

            Click(window, Choice(section, "Cylinder"));
            Assert.Equal(SolidKind.Cylinder, editor.SelectedSolid!.Shape);
            Assert.Equal("Cylinder", CanvasLayoutHarness.PageInspector(window).Title);
            Assert.DoesNotContain(section.GetVisualDescendants().OfType<RadioButton>(), b => ToolTip.GetTip(b) as string == "From the left");
            Snapshot(window, "solid-cylinder");

            Click(window, Named<Button>(section, "ConvertSolidButton"));
            Assert.IsType<GroupElement>(editor.SelectedElement);
            Assert.False(section.IsVisible);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void The_ribbon_has_them_too()
    {
        var window = new MainWindow();
        window.Show();
        try
        {
            var editor = window.Editor;
            var panel = editor.Working.PanelOrder[0];
            editor.UseSolidToolCommand.Execute(SolidKind.Cone);
            editor.BeginDrawShape(panel);
            editor.UpdateDrawShape(new Point2D(30, 30), new Point2D(60, 70));
            editor.CommitDrawShape();
            Dispatcher.UIThread.RunJobs();

            var ribbon = window.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
            ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "ShapeTab");
            Dispatcher.UIThread.RunJobs();
            Assert.True(ribbon.FindControl<DropDownButton>("SolidChoicesButton")!.IsEffectivelyVisible);
            Assert.False(ribbon.FindControl<ToggleButton>("EditPointsButton")!.IsEffectivelyVisible);
            Snapshot(window, "solid-ribbon-shape");
            ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "InsertTab");
            Dispatcher.UIThread.RunJobs();
            Assert.True(ribbon.FindControl<DropDownButton>("InsertSolidButton")!.IsEffectivelyVisible);
            Snapshot(window, "solid-ribbon-insert");
        }
        finally
        {
            window.Close();
        }
    }
}

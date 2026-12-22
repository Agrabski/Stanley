using Avalonia;
using Avalonia.Controls;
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

/// <summary>Turning things on the page (issue #138): the round handle, resizing something turned, and Arrange's Rotate row in the inspector.</summary>
[Collection("Page Editor Tests")]
public class RotationUiTests
{
    private const double HandlePx = 24;

    private static (MainWindow Window, PageEditorViewModel Editor, PageCanvasControl Canvas, PanelId Panel, Rect2D Box) OpenWithBox()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var panelId = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panelId);
        var box = new Rect2D(bounds.Left + 30, bounds.Top + 40, 40, 20);
        editor.Tool = PageEditorTool.Rectangle;
        editor.BeginDrawShape(panelId);
        editor.UpdateDrawShape(new Point2D(box.Left, box.Top), new Point2D(box.Right, box.Bottom));
        editor.CommitDrawShape();
        Dispatcher.UIThread.RunJobs();
        return (window, editor, canvas, panelId, box);
    }

    private static Point At(MainWindow window, PageCanvasControl canvas, Point2D p) => canvas.TranslatePoint(canvas.PageToControl(p), window)!.Value;

    private static Point Handle(MainWindow window, PageCanvasControl canvas, RotatedRect frame) =>
        At(window, canvas, frame.ToPage(new Point2D(frame.Rect.MidX, frame.Rect.Top - HandlePx / canvas.Zoom)));

    private static void Drag(MainWindow window, Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left, modifiers);
        window.MouseMove(new Point((from.X + to.X) / 2, (from.Y + to.Y) / 2), modifiers | RawInputModifiers.LeftMouseButton);
        window.MouseMove(to, modifiers | RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void Dragging_the_round_handle_turns_the_shape_about_its_middle_in_one_undo_step()
    {
        var (window, editor, canvas, panelId, box) = OpenWithBox();
        var middle = At(window, canvas, new Point2D(box.MidX, box.MidY));
        var handle = Handle(window, canvas, editor.SelectedFrame!.Value);

        window.MouseMove(handle);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(StandardCursorType.Hand, canvas.CursorType);

        // Up and to the right of the middle: an eighth of a turn.
        Drag(window, handle, new Point(middle.X + 60, middle.Y - 60));
        Assert.Equal(45, editor.SelectedRotation, 6);
        var turned = editor.SelectedFrame!.Value;
        Assert.Equal(box.MidX, turned.Centre.X, 6);
        Assert.Equal(box.MidY, turned.Centre.Y, 6);

        // Nearly level settles on a right angle; Alt lets it stay off it.
        Drag(window, Handle(window, canvas, turned), new Point(middle.X + 100, middle.Y + 3));
        Assert.Equal(90, editor.SelectedRotation);
        editor.SelectedRotation = 0;
        Drag(window, Handle(window, canvas, editor.SelectedFrame!.Value), new Point(middle.X + 100, middle.Y + 3), RawInputModifiers.Alt);
        Assert.Equal(92, editor.SelectedRotation);

        window.Workspace.History.Undo();
        window.Workspace.History.Undo();
        window.Workspace.History.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(45, editor.SelectedRotation, 6);
        LookTabTests.Snapshot(window, "rotated-shape-canvas");
        window.Workspace.History.Undo();
        Assert.Equal(0, editor.SelectedRotation);
        window.Close();
    }

    [Fact]
    public void Dragging_an_edge_of_something_turned_moves_that_edge_and_leaves_the_opposite_one()
    {
        var (window, editor, canvas, panelId, box) = OpenWithBox();
        editor.SelectedRotation = 90; // its right edge now faces down
        Dispatcher.UIThread.RunJobs();
        var before = editor.SelectedFrame!.Value;
        var left = before.ToPage(new Point2D(before.Rect.Left, before.Rect.MidY));

        var grab = At(window, canvas, before.ToPage(new Point2D(before.Rect.Right, before.Rect.MidY)));
        window.MouseMove(grab);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(StandardCursorType.SizeNorthSouth, canvas.CursorType);
        Drag(window, grab, new Point(grab.X, grab.Y + 40));

        var after = editor.SelectedFrame!.Value;
        Assert.Equal(box.Width + 40 / canvas.Zoom, after.Rect.Width, 3);
        Assert.Equal(box.Height, after.Rect.Height, 3);
        var stillLeft = after.ToPage(new Point2D(after.Rect.Left, after.Rect.MidY));
        Assert.Equal(left.X, stillLeft.X, 6);
        Assert.Equal(left.Y, stillLeft.Y, 6);
        window.Close();
    }

    [Fact]
    public void The_inspector_turns_a_character_by_quarter_turns_a_typed_angle_and_straightens_it()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        window.ViewModel.Characters!.NewCharacterCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        var id = window.ViewModel.Characters.Items.Single().Character.Id;
        window.Workspace.Factory.SetActiveDockable(editor);
        Dispatcher.UIThread.RunJobs();
        var panelId = editor.Working.PanelOrder[0];
        editor.InsertCharacter(id, panelId);
        Dispatcher.UIThread.RunJobs();
        T Named<T>(string name) where T : Control => CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<ArrangeSection>().Single()
            .GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        var upright = editor.SelectedFrame!.Value;
        Named<Button>("RotateRightButton").Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(90, editor.SelectedCharacter!.Placement.Rotation);
        LookTabTests.Snapshot(window, "rotated-character-canvas");

        // Spun where it stood, not swung round its feet.
        Assert.Equal(upright.Centre.X, editor.SelectedFrame!.Value.Centre.X, 6);
        Assert.Equal(upright.Centre.Y, editor.SelectedFrame!.Value.Centre.Y, 6);

        // Its hand is still on the end of its dot, and still drags.
        var hand = editor.LimbHandles(editor.SelectedCharacter!).First();
        var to = new Point2D(hand.Point.X + 6, hand.Point.Y - 5);
        Drag(window, At(window, canvas, hand.Point), At(window, canvas, to));
        var moved = editor.LimbHandles(editor.SelectedCharacter!).First(h => h.Limb == hand.Limb).Point;
        Assert.Equal(to.X, moved.X, 0);
        Assert.Equal(to.Y, moved.Y, 0);

        // 270 comes round to -90.
        var value = Named<NumericUpDown>("RotationInput");
        value.Value = 270;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(-90, editor.SelectedRotation);
        Assert.Equal(-90, value.Value);

        Named<Button>("StraightenButton").Command!.Execute(null);
        Assert.Equal(0, editor.SelectedRotation);
        window.Close();
    }
}

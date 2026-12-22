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

/// <summary>Faces, single features and limbs of no character (docs/faces-and-limbs.md), from the canvas layout's toolbar, page and inspector, and the ribbon.</summary>
[Collection("Page Editor Tests")]
public class FacesAndLimbsUiTests
{
    private static PageCanvasControl Canvas(MainWindow window) => window.GetVisualDescendants().OfType<PageCanvasControl>().Single();

    private static void Click(TopLevel window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Button Tile(Control scope, string name) =>
        scope.GetVisualDescendants().OfType<Button>().First(b => b.DataContext is ElementChoice choice && choice.Name == name && b.IsEffectivelyVisible);

    private static void Drag(MainWindow window, Point2D from, Point2D to)
    {
        var canvas = Canvas(window);
        Point At(Point2D p) => canvas.TranslatePoint(canvas.PageToControl(p), window)!.Value;
        window.MouseMove(At(from));
        window.MouseDown(At(from), MouseButton.Left);
        window.MouseMove(At(new Point2D((from.X + to.X) / 2, (from.Y + to.Y) / 2)), RawInputModifiers.LeftMouseButton);
        window.MouseMove(At(to), RawInputModifiers.LeftMouseButton);
        window.MouseUp(At(to), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opens Insert ▾ on its Faces and limbs page and clicks <paramref name="name"/>.</summary>
    private static void Insert(MainWindow window, string name, string? snapshot = null)
    {
        var toolbar = CanvasLayoutHarness.PageToolbar(window);
        var insert = toolbar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "InsertButton");
        insert.Flyout!.ShowAt(insert);
        Dispatcher.UIThread.RunJobs();
        var content = (Control)((Flyout)toolbar.InsertFlyout).Content!;
        content.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "InsertFacesPage").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        if (snapshot is not null)
            LookTabTests.Snapshot(window, snapshot);
        Click(window, Tile(content, name));
        Assert.False(toolbar.InsertFlyout.IsOpen);
    }

    private static ShapeElement Shape(PageEditorViewModel editor, PanelId panel, Rect2D box, string color, PageEditorTool tool)
    {
        editor.Tool = tool;
        editor.SetFillColorCommand.Execute(new PaletteColor("", ColorValue.FromHex(color)));
        editor.BeginDrawShape(panel);
        editor.UpdateDrawShape(new Point2D(box.Left, box.Top), new Point2D(box.Right, box.Bottom));
        editor.CommitDrawShape();
        editor.Tool = PageEditorTool.Select;
        return (ShapeElement)editor.Working.Panels[panel].Elements[^1];
    }

    [Fact]
    public void A_sun_gets_a_face_a_cupboard_eyes_and_a_tyre_arms_and_legs_that_bend()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panel);
        PanelElement Last() => editor.Working.Panels[panel].Elements[^1];

        // A sun with a face, as cheeky as a character's.
        Shape(editor, panel, new Rect2D(bounds.Left + 8, bounds.Top + 8, 50, 50), "#ffd23f", PageEditorTool.Ellipse);
        editor.SelectElement(panel, 0);
        Insert(window, "Happy", "faces-insert");
        Assert.IsType<FaceElement>(Last());
        Assert.Equal("Face", CanvasLayoutHarness.PageInspector(window).Title);
        var expression = CanvasLayoutHarness.Find<DropDownButton>(window, "FaceExpressionButton")!;
        expression.Flyout!.ShowAt(expression);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "faces-expressions");
        Click(window, Tile((Control)((Flyout)expression.Flyout).Content!, "Cheeky"));
        expression.Flyout.Hide();
        Assert.Equal("Cheeky", editor.FaceExpressionName);
        LookTabTests.Snapshot(window, "faces-inspector");

        // A cupboard with eyes.
        var cupboard = Shape(editor, panel, new Rect2D(bounds.Right - 60, bounds.Top + 8, 45, 75), "#94603b", PageEditorTool.Rectangle);
        editor.SelectElement(panel, editor.Working.Panels[panel].Elements.Count - 1);
        Insert(window, "Eyes");
        Assert.Equal("Eyes", CanvasLayoutHarness.PageInspector(window).Title);
        Assert.InRange(PanelElements.Bounds(Last()).MidX, PanelElements.Bounds(cupboard).Left, PanelElements.Bounds(cupboard).Right);

        // A tyre with arms and legs.
        var tyre = Shape(editor, panel, new Rect2D(bounds.MidX - 25, bounds.MidY + 5, 50, 50), "#404040", PageEditorTool.Ellipse);
        editor.SelectElement(panel, editor.Working.Panels[panel].Elements.Count - 1);
        foreach (var part in new[] { "Arm", "Arm", "Leg", "Leg" })
            Insert(window, part);
        var limbs = editor.Working.Panels[panel].Elements.OfType<LimbElement>().ToList();
        Assert.Equal(4, limbs.Count);

        // Its hand is dragged up, then its elbow round; the bones keep their lengths.
        var index = editor.Working.Panels[panel].Elements.ToList().IndexOf(limbs[0]);
        editor.SelectElement(panel, index);
        Dispatcher.UIThread.RunJobs();
        LimbElement Arm() => (LimbElement)editor.Working.Panels[panel].Elements[index];
        var target = new Point2D(limbs[0].Root.X + 10, limbs[0].Root.Y - 22);
        Drag(window, limbs[0].Tip, target);
        Assert.InRange(Arm().Tip.X, target.X - 1, target.X + 1);
        Assert.InRange(Arm().Tip.Y, target.Y - 1, target.Y + 1);
        var bent = Arm();
        Drag(window, bent.Joint, new Point2D(bent.Joint.X, bent.Joint.Y + 8));
        Assert.NotEqual(bent.Joint, Arm().Joint);
        Assert.Equal(bent.Root, Arm().Root);
        Assert.Equal(LimbEditing.Length(limbs[0]), LimbEditing.Length(Arm()), 6);
        LookTabTests.Snapshot(window, "limbs-inspector");

        // Turned, its dots are still on it.
        editor.BeginRotate();
        editor.UpdateRotate(40, step: false, free: true);
        editor.EndRotate(true);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "limbs-turned");
        var dot = editor.LimbElementHandles[0];
        Drag(window, dot, new Point2D(dot.X - 5, dot.Y + 4));
        Assert.InRange(editor.LimbElementHandles[0].X, dot.X - 6, dot.X - 4);
        Assert.NotNull(tyre);
    }

    /// <summary>Nothing in the two sections sticks out of the inspector's column (a pixel over its 12 px padding is a UniformGrid rounding its halves up).</summary>
    [Fact]
    public void The_sections_fit_the_inspector()
    {
        var window = CanvasLayoutHarness.Open();
        foreach (var choice in new[] { window.Editor.FaceChoices[0], window.Editor.LimbChoices[1] })
        {
            choice.Apply.Execute(null);
            Dispatcher.UIThread.RunJobs();
            var column = CanvasLayoutHarness.InspectorColumn(window);
            var right = column.TranslatePoint(new Point(column.Bounds.Width, 0), window)!.Value.X;
            var section = column.GetVisualDescendants().OfType<UserControl>().Single(s => s is FaceSection or LimbSection && s.IsVisible);
            foreach (var control in section.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible))
                Assert.True(control.TranslatePoint(new Point(control.Bounds.Width, 0), window)!.Value.X <= right - 10.5, $"{control.Name} {(control.DataContext as ElementChoice)?.Name}");
        }
    }

    [Fact]
    public void The_right_click_menu_offers_expressions_and_hands()
    {
        var window = CanvasLayoutHarness.Open();
        var editor = window.Editor;
        editor.FaceChoices[0].Apply.Execute(null);
        var box = PanelElements.Bounds(editor.SelectedElement!);
        var items = Canvas(window).ContextMenuItems(new Point2D(box.MidX, box.MidY)).OfType<MenuItem>().ToList();
        Assert.Contains(items, i => i.Header as string == "Expression");
        Assert.Contains(items, i => i.Header as string == "Delete face");

        editor.LimbChoices[0].Apply.Execute(null);
        var arm = editor.SelectedLimb!;
        items = Canvas(window).ContextMenuItems(new Point2D((arm.Root.X + arm.Joint.X) / 2, (arm.Root.Y + arm.Joint.Y) / 2)).OfType<MenuItem>().ToList();
        Assert.Contains(items, i => i.Header as string == "Hand");
        Assert.Contains(items, i => i.Header as string == "Delete arm");
    }

    [Fact]
    public void The_ribbon_has_them_too()
    {
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null)));
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var ribbon = window.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        void Show(string tab)
        {
            ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == tab);
            Dispatcher.UIThread.RunJobs();
        }

        Show("InsertTab");
        var insert = ribbon.FindControl<DropDownButton>("InsertFacesAndLimbsButton")!;
        insert.Flyout!.ShowAt(insert);
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, "faces-ribbon-insert");
        Click(window, Tile((Control)((Flyout)insert.Flyout).Content!, "Laughing"));
        Assert.False(insert.Flyout.IsOpen);
        Assert.True(window.Editor.IsFaceContext);
        Show("FaceTab");
        LookTabTests.Snapshot(window, "faces-ribbon-tab");

        window.Editor.LimbChoices[1].Apply.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("HomeTab", ((TabItem)ribbon.TabControl.SelectedItem!).Name);
        Show("LimbTab");
        LookTabTests.Snapshot(window, "limbs-ribbon-tab");
    }
}

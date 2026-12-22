using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>One arm over a box and the other under it, from the inspector, the right-click menu, the Layers pane and the ribbon (docs/limb-layers.md).</summary>
[Collection("Page Editor Tests")]
public class LimbLayersUiTests
{
    private static readonly StackItem Body = new(StackKind.Character, 0);
    private static readonly StackItem NearArm = new(StackKind.Character, 0, BodyPart.RightArm);
    private static readonly StackItem FarArm = new(StackKind.Character, 0, BodyPart.LeftArm);
    private static readonly StackItem Box = new(StackKind.Element, 0);

    private static void Click(MainWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Anna in the page's first panel, side on, a hand either side of a box drawn there, which is behind her as drawn shapes are; she's selected.</summary>
    private static PanelId AnnaAndABox(MainWindow window)
    {
        var editor = window.Editor;
        var created = window.ViewModel.Characters!.CreateCharacter();
        var panel = editor.Working.PanelOrder[0];
        var index = editor.InsertCharacter(created.Id, panel);
        editor.SetCharacterView(panel, index, ViewAngle.Profile);

        var box = editor.CharacterBounds(editor.Working.Panels[panel].CharacterInstances[index]);
        var hand = new Point2D(box.MidX + box.Height * 0.25, box.Top + box.Height * 0.45);
        foreach (var (limb, at) in new[] { (Limb.LeftArm, new Point2D(hand.X + box.Height * 0.04, hand.Y + box.Height * 0.06)), (Limb.RightArm, hand) })
        {
            editor.BeginPoseLimb(panel, index, limb);
            editor.UpdatePoseLimb(panel, index, limb, at);
            editor.EndGesture(commit: true);
        }
        editor.Tool = PageEditorTool.Rectangle;
        editor.BeginDrawShape(panel);
        editor.UpdateDrawShape(new Point2D(hand.X - box.Height * 0.12, hand.Y - box.Height * 0.12), new Point2D(hand.X + box.Height * 0.15, hand.Y + box.Height * 0.12));
        editor.CommitDrawShape();
        editor.SetFillColorCommand.Execute(DrawingPalette.StandardColors.Single(c => c.Name == "Orange"));
        editor.Tool = PageEditorTool.Select;
        editor.SelectCharacter(panel, index);
        Dispatcher.UIThread.RunJobs();
        return panel;
    }

    private static IReadOnlyList<StackItem> Order(MainWindow window, PanelId panel) => PanelStack.Order(window.Editor.Working.Panels[panel]);

    /// <summary>The button of the row called <paramref name="limb"/> that says <paramref name="where"/>.</summary>
    private static RadioButton Choice(Control scope, string limb, string where) =>
        scope.GetVisualDescendants().OfType<RadioButton>().Single(b => b.DataContext is LimbRow row && row.Label == limb && b.Content as string == where);

    [Fact]
    public void The_inspector_puts_the_far_arm_under_the_box_in_one_click_and_the_layers_pane_shows_and_rejoins_it()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var panel = AnnaAndABox(window);
            var section = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<CharacterSection>().Single();
            var limbs = section.GetVisualDescendants().OfType<LimbOrder>().Single();
            Assert.True(Choice(limbs, "Near arm", "With body").IsChecked);

            Click(window, Choice(limbs, "Far arm", "Behind"));

            Assert.Equal([FarArm, Box, Body], Order(window, panel));
            Assert.True(Choice(limbs, "Far arm", "Behind").IsChecked);
            Assert.False(Choice(limbs, "Far arm", "With body").IsChecked);
            Assert.True(Choice(limbs, "Near arm", "With body").IsChecked);
            var layers = window.GetVisualDescendants().OfType<LayersView>().Single();
            var row = layers.GetVisualDescendants().OfType<Border>().First(b => b.DataContext is LayerRow { IsLimb: true });
            Assert.Equal("Far arm", ((LayerRow)row.DataContext!).Label);
            LookTabTests.Snapshot(window, "limbs-canvas");

            Click(window, layers.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PutLimbBackButton" && b.IsEffectivelyVisible));
            Assert.Equal([Box, Body], Order(window, panel));
            Assert.Null(window.Editor.Working.Panels[panel].Stack);
            Assert.True(Choice(limbs, "Near arm", "With body").IsChecked);

            // Clicking the one that's chosen already leaves it chosen.
            Click(window, Choice(limbs, "Near arm", "With body"));
            Assert.True(Choice(limbs, "Near arm", "With body").IsChecked);

            Click(window, limbs.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == "ShowAllLimbsCheck"));
            Assert.NotNull(Choice(limbs, "Near leg", "In front"));
            LookTabTests.Snapshot(window, "limbs-canvas-all");
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Right_clicking_an_arm_offers_to_put_it_in_front_of_or_behind_what_it_touches_by_name()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var panel = AnnaAndABox(window);
            window.Editor.SetElementLayer(panel, 0, ElementLayer.Foreground);
            window.Editor.SelectCharacter(panel, 0);
            var canvas = window.GetVisualDescendants().OfType<PageEditorView>().Single().Canvas;
            Point2D Dot(Limb limb) => window.Editor.LimbHandles(window.Editor.Working.Panels[panel].CharacterInstances[0]).Single(h => h.Limb == limb).Point;
            IReadOnlyList<MenuItem> Menu(Limb limb = Limb.RightArm) => canvas.ContextMenuItems(Dot(limb)).OfType<MenuItem>().ToList();

            // Her hands are under the box, but their handles show over it while she's selected.
            Menu().Single(i => i.Header as string == "Near arm in front of the shape").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal([Body, Box, NearArm], Order(window, panel));

            var again = Menu();
            Assert.DoesNotContain(again, i => i.Header as string == "Near arm in front of the shape");
            Assert.Contains(again, i => i.Header as string == "Near arm behind the shape");
            again.Single(i => i.Header as string == "Put the near arm back with the body").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Null(window.Editor.Working.Panels[panel].Stack);

            // The far hand's dot is about the far arm, though the near one lies over it.
            Menu(Limb.LeftArm).Single(i => i.Header as string == "Far arm in front of the shape").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal([Body, Box, FarArm], Order(window, panel));

            var canvasPoint = canvas.TranslatePoint(canvas.PageToControl(Dot(Limb.LeftArm)), window)!.Value;
            window.MouseDown(canvasPoint, MouseButton.Right);
            window.MouseUp(canvasPoint, MouseButton.Right);
            Dispatcher.UIThread.RunJobs();
            LookTabTests.Snapshot(window, "limbs-menu");
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void The_ribbon_has_the_same_choices_behind_its_Arms_button()
    {
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null)));
        ToolTip.SetServiceEnabled(window, false);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var panel = AnnaAndABox(window);
            var ribbon = window.RibbonBarControl!.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
            ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("CharacterTab");
            Dispatcher.UIThread.RunJobs();
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "LimbOrderButton");
            Click(window, button);
            var limbs = Assert.IsType<LimbOrder>(((Flyout)button.Flyout!).Content);
            LookTabTests.Snapshot(window, "limbs-ribbon");

            Click(window, Choice(limbs, "Far arm", "Behind"));

            Assert.Equal([FarArm, Box, Body], Order(window, panel));
            button.Flyout!.Hide();
        }
        finally
        {
            window.Close();
        }
    }
}

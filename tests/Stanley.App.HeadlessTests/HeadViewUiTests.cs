using Avalonia;
using Avalonia.Controls;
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
using Stanley.ProjectModel.Poses;

namespace Stanley.App.HeadlessTests;

/// <summary>Turning a character's head from the inspector, the right-click menu and the ribbon (docs/turned-view.md §7).</summary>
[Collection("Page Editor Tests")]
public class HeadViewUiTests
{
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

    /// <summary>A new character in the page's first panel, side on and selected.</summary>
    private static PanelId Anna(MainWindow window)
    {
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        editor.SetCharacterView(panel, editor.InsertCharacter(window.ViewModel.Characters!.CreateCharacter().Id, panel), ViewAngle.Profile);
        editor.SelectCharacter(panel, 0);
        Dispatcher.UIThread.RunJobs();
        return panel;
    }

    private static CharacterInstance Placed(MainWindow window, PanelId panel) => window.Editor.Working.Panels[panel].CharacterInstances[0];

    private static Button Choice(Control scope, HeadDirection direction) =>
        scope.GetVisualDescendants().OfType<Button>().Single(b => b.DataContext is HeadChoice choice && choice.Direction == direction && b.Classes.Contains("look"));

    [Fact]
    public void The_inspector_has_a_side_on_character_look_at_the_reader_in_one_click_and_go_with_the_body_again()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var panel = Anna(window);
            var head = CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<HeadLook>().Single();
            var withBody = head.GetVisualDescendants().OfType<RadioButton>().Single(b => b.Name == "HeadWithBodyButton");
            Assert.True(withBody.IsChecked);
            Assert.All(Enum.GetValues<HeadDirection>(), d => Assert.DoesNotContain("worn", Choice(head, d).Classes));

            Click(window, Choice(head, HeadDirection.Reader));
            Assert.Equal(new HeadView(ViewAngle.Front), Placed(window, panel).Pose.HeadView);
            Assert.Equal(ViewAngle.Profile, Placed(window, panel).Pose.ViewAngle);
            Assert.False(withBody.IsChecked);
            Assert.Contains("worn", Choice(head, HeadDirection.Reader).Classes);
            LookTabTests.Snapshot(window, "head-canvas-reader");

            // Left is the page's left, and still is once she's flipped.
            Click(window, Choice(head, HeadDirection.Left));
            Assert.Equal(new HeadView(ViewAngle.Profile, true), Placed(window, panel).Pose.HeadView);
            LookTabTests.Snapshot(window, "head-canvas-left");
            window.Editor.FlipCharacter(panel, 0);
            Dispatcher.UIThread.RunJobs();
            Assert.Contains("worn", Choice(head, HeadDirection.Right).Classes);
            Click(window, Choice(head, HeadDirection.Left));
            Assert.Equal(new HeadView(ViewAngle.Profile), Placed(window, panel).Pose.HeadView);

            Click(window, withBody);
            Assert.Null(Placed(window, panel).Pose.HeadView);
            Assert.True(withBody.IsChecked);
            Click(window, withBody); // already so: stays so
            Assert.True(withBody.IsChecked);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Right_clicking_a_character_has_the_same_choices_under_Head()
    {
        var window = CanvasLayoutHarness.Open();
        try
        {
            var panel = Anna(window);
            var canvas = window.GetVisualDescendants().OfType<PageEditorView>().Single().Canvas;
            MenuItem Head()
            {
                var box = window.Editor.CharacterBounds(Placed(window, panel));
                return canvas.ContextMenuItems(new Point2D(box.MidX, box.Top + box.Height * 0.35)).OfType<MenuItem>().Single(i => i.Header as string == "Head");
            }
            IReadOnlyList<MenuItem> Items() => Head().ItemsSource!.OfType<MenuItem>().ToList();

            Assert.Equal(["✓ With the body", "Look left", "Look partly left", "Look at the reader", "Look partly right", "Look right"], Items().Select(i => i.Header as string));
            Items()[3].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Equal(new HeadView(ViewAngle.Front), Placed(window, panel).Pose.HeadView);
            Assert.Equal("✓ Look at the reader", Items()[3].Header);
            Items()[0].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Assert.Null(Placed(window, panel).Pose.HeadView);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void The_ribbon_has_them_behind_its_Head_button()
    {
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null)));
        ToolTip.SetServiceEnabled(window, false);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            var panel = Anna(window);
            var ribbon = window.RibbonBarControl!.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
            ribbon.TabControl.SelectedItem = ribbon.FindControl<TabItem>("CharacterTab");
            Dispatcher.UIThread.RunJobs();
            var button = window.GetVisualDescendants().OfType<DropDownButton>().Single(b => b.Name == "HeadButton");
            Click(window, button);
            var head = Assert.IsType<HeadLook>(((Flyout)button.Flyout!).Content);
            LookTabTests.Snapshot(window, "head-ribbon");
            Click(window, Choice(head, HeadDirection.PartlyLeft));
            Assert.Equal(new HeadView(ViewAngle.ThreeQuarter, true), Placed(window, panel).Pose.HeadView);
            button.Flyout!.Hide();
        }
        finally
        {
            window.Close();
        }
    }
}

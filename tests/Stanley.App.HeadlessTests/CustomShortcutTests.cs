using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;

namespace Stanley.App.HeadlessTests;

/// <summary>File › Options › Keyboard shortcuts (#139) through the real window: pick new keys, use them, and see them on buttons and menus.</summary>
[Collection("Page Editor Tests")]
public class CustomShortcutTests
{
    private static (MainWindow Window, AppSettings Settings) Open()
    {
        var settings = new AppSettings(null);
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null), settings: settings));
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, settings);
    }

    private static void Press(MainWindow window, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, null);
        window.KeyRelease(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static ToggleButton KeysButton(MainWindow window, string id)
    {
        window.ViewModel.ShowBackstage(BackstagePage.Options);
        Dispatcher.UIThread.RunJobs();
        window.BackstageControl.GetVisualDescendants().OfType<Expander>().Single(e => e.Name == "ShortcutsExpander").IsExpanded = true;
        Dispatcher.UIThread.RunJobs();
        return window.BackstageControl.GetVisualDescendants().OfType<ToggleButton>().Single(b => (b.DataContext as ShortcutRow)?.Entry.Id == id);
    }

    private static void Click(MainWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var at = control.TranslatePoint(new Avalonia.Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public void New_keys_picked_in_options_work_at_once_and_show_everywhere()
    {
        var (window, settings) = Open();
        try
        {
            var editor = window.Editor;
            var panel = editor.Working.PanelOrder[0];
            var bounds = editor.PanelBounds(panel);
            editor.CreateBubble(panel, new Point2D(bounds.MidX, bounds.MidY));

            var button = KeysButton(window, "Duplicate");
            Assert.Equal("Ctrl+D", button.Content);
            Click(window, button);
            Assert.Equal("Press keys…", button.Content);
            LookTabTests.Snapshot(window, "options-shortcuts-recording");
            Press(window, Key.J, RawInputModifiers.Control, PhysicalKey.J);
            Assert.Equal("Ctrl+J", button.Content);
            Assert.Equal("Ctrl+J", settings.Shortcuts["Duplicate"]);
            LookTabTests.Snapshot(window, "options-shortcuts");

            window.ViewModel.IsBackstageOpen = false;
            Dispatcher.UIThread.RunJobs();
            var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
            canvas.Focus();
            Press(window, Key.D, RawInputModifiers.Control, PhysicalKey.D);
            Assert.Single(editor.Working.Panels[panel].Bubbles);
            Press(window, Key.J, RawInputModifiers.Control, PhysicalKey.J);
            Assert.Equal(2, editor.Working.Panels[panel].Bubbles.Count);

            var duplicate = window.RibbonBarControl.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DuplicateButton");
            Assert.Equal("Ctrl+J", Shortcut.GetKeys(duplicate));
            var menu = canvas.ContextMenuItems(new Point2D(bounds.MidX, bounds.MidY)).OfType<MenuItem>();
            Assert.Equal(KeyGesture.Parse("Ctrl+J"), menu.Single(i => i.Header as string == "Duplicate").InputGesture);
        }
        finally
        {
            KeyboardShortcuts.Current.ResetAll();
        }
    }

    [Fact]
    public void Keys_in_use_can_be_picked_without_doing_their_old_job_and_Esc_keeps_the_old_ones()
    {
        var (window, _) = Open();
        try
        {
            var shortcuts = window.ViewModel.Shortcuts;
            var button = KeysButton(window, "Save");
            Click(window, button);

            // A plain letter would go off while typing: it says so and goes on waiting.
            Press(window, Key.W, RawInputModifiers.None, PhysicalKey.W);
            Assert.NotNull(shortcuts.Recording);
            Assert.Contains("needs Ctrl", shortcuts.Recording.Note);
            Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Assert.Null(shortcuts.Recording);
            Assert.True(window.ViewModel.IsBackstageOpen); // Esc was for the row, not the File view
            Assert.Equal("Ctrl+S", button.Content);

            // Ctrl+N starts a new comic - but not while it's being picked for something else.
            var editor = window.Editor;
            Click(window, button);
            Press(window, Key.N, RawInputModifiers.Control, PhysicalKey.N);
            Assert.Same(editor, window.Editor);
            Assert.Equal("Ctrl+N", button.Content);
            Assert.Contains("New comic used it, and has no shortcut left", ((ShortcutRow)button.DataContext!).Note);
            LookTabTests.Snapshot(window, "options-shortcuts-taken");
            Assert.DoesNotContain(window.KeyBindings, b => b.Command == window.ViewModel.NewCommand);
            Assert.Contains(window.KeyBindings, b => b.Command == window.ViewModel.SaveCommand && b.Gesture == new KeyGesture(Key.N, KeyModifiers.Control));

            shortcuts.ResetAllCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Ctrl+S", button.Content);
            Assert.False(shortcuts.HasCustom);
            Assert.Contains(window.KeyBindings, b => b.Command == window.ViewModel.NewCommand);
        }
        finally
        {
            KeyboardShortcuts.Current.ResetAll();
        }
    }
}

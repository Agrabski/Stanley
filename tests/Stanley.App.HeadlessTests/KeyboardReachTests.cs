using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>Getting around without a mouse: F6 between the window's areas, Tab and arrows between buttons, Tab round the things on the page (docs/accessibility.md §3).</summary>
[Collection("Page Editor Tests")]
public class KeyboardReachTests
{
    private static void Press(Window window, Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPress(key, modifiers, PhysicalKey.None, null);
        window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static Control? Focused(Window window) => window.FocusManager?.GetFocusedElement() as Control;

    private static (MainWindow Window, PageCanvasControl Canvas) Open(InterfaceLayout layout)
    {
        var window = CanvasLayoutHarness.Open(layout: layout);
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().Single();
        canvas.Focus();
        Dispatcher.UIThread.RunJobs();
        return (window, canvas);
    }

    private static void Click(Window window, Control control)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void F6_goes_round_every_area_of_the_window_and_back_to_the_page(InterfaceLayout layout)
    {
        var (window, canvas) = Open(layout);
        try
        {
            var visited = new List<string>();
            for (var i = 0; i < 8; i++)
            {
                Press(window, Key.F6);
                var focused = Focused(window);
                Assert.NotNull(focused);
                if (ReferenceEquals(focused, canvas))
                    break;
                visited.Add(focused.GetSelfAndVisualAncestors().OfType<UserControl>().FirstOrDefault()?.GetType().Name ?? focused.GetType().Name);
            }
            Assert.Same(canvas, Focused(window));
            if (layout == InterfaceLayout.Canvas)
            {
                Assert.Equal(nameof(PageInspector), visited[0].Replace("PageSection", nameof(PageInspector)));
                Assert.Contains(visited, v => v is nameof(CanvasTopBar) or nameof(PageToolbar));
            }
            else
            {
                Assert.Contains(visited, v => v.EndsWith("RibbonTab", StringComparison.Ordinal) || v == nameof(PageEditorRibbon) || v == nameof(MainWindow));
            }
            Assert.Contains(nameof(PageNavigatorView), visited);
            Assert.Contains(nameof(LayersView), visited);

            // And the other way round.
            Press(window, Key.F6, RawInputModifiers.Shift);
            Assert.NotSame(canvas, Focused(window));
            Press(window, Key.F6);
            Assert.Same(canvas, Focused(window));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void A_button_that_never_takes_the_keyboard_from_the_page_can_be_reached_pressed_and_left()
    {
        var (window, canvas) = Open(InterfaceLayout.Canvas);
        try
        {
            var select = CanvasLayoutHarness.Find<RadioButton>(window, "SelectToolButton")!;
            var pan = CanvasLayoutHarness.Find<RadioButton>(window, "PanToolButton")!;
            Assert.False(pan.Focusable);

            // Shift+F6 from the page is the Layers pane, then Pages, then the top bar.
            for (var i = 0; i < 8 && Focused(window)?.FindAncestorOfType<CanvasTopBar>() is null; i++)
                Press(window, Key.F6, RawInputModifiers.Shift);
            Assert.True(KeyboardReach.IsOn);
            Assert.True(pan.Focusable);
            Assert.NotNull(Focused(window)!.FindAncestorOfType<CanvasTopBar>());

            // The arrows go along the bar; Space presses.
            select.Focus(NavigationMethod.Tab);
            Press(window, Key.Right);
            Assert.Same(pan, Focused(window));
            Press(window, Key.Space);
            Assert.Equal(PageEditorTool.Pan, window.Editor.Tool);
            Press(window, Key.Left);
            Assert.Same(select, Focused(window));

            // Escape is back on the page, where the tool keys work.
            Press(window, Key.Escape);
            Assert.Same(canvas, Focused(window));

            // A press of the mouse and the buttons are as they were: a click doesn't take the keyboard.
            pan.Focus(NavigationMethod.Tab);
            Assert.Same(pan, Focused(window));
            Click(window, select);
            Assert.False(KeyboardReach.IsOn);
            Assert.False(pan.Focusable);
            Assert.Same(canvas, Focused(window));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void A_gallery_opened_from_the_keyboard_takes_it_and_gives_it_back()
    {
        var (window, _) = Open(InterfaceLayout.Canvas);
        try
        {
            window.Editor.Select(window.Editor.Working.PanelOrder[0]);
            Dispatcher.UIThread.RunJobs();
            Press(window, Key.F6, RawInputModifiers.Shift);
            var background = CanvasLayoutHarness.Find<DropDownButton>(window, "PanelBackgroundButton")!;
            Assert.True(background.Focusable);
            background.Focus(NavigationMethod.Tab);
            Assert.Same(background, Focused(window));

            // Enter opens the gallery of backgrounds, and the keyboard is on its first swatch.
            Press(window, Key.Enter);
            var first = Assert.IsAssignableFrom<Button>(Focused(window));
            Assert.NotSame(background, first);
            Assert.True(AccessibilityAudit.IsName(AccessibilityAudit.NameOf(first)));

            // The arrows go from swatch to swatch, by where they are.
            Press(window, Key.Right);
            var second = Assert.IsAssignableFrom<Button>(Focused(window));
            Assert.NotSame(first, second);
            Assert.True(second.Bounds.X > first.Bounds.X || second.Bounds.Y > first.Bounds.Y);
            Press(window, Key.Left);
            Assert.Same(first, Focused(window));

            // Escape closes it and the keyboard is back on the button that opened it.
            Press(window, Key.Escape);
            Assert.Same(background, Focused(window));
            Assert.False(background.Flyout!.IsOpen);

            // Enter on a swatch picks it.
            Press(window, Key.Enter);
            Press(window, Key.Right);
            var before = window.Editor.Committed;
            Press(window, Key.Enter);
            Assert.NotEqual(before, window.Editor.Committed);
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void Tab_on_the_page_goes_round_what_is_on_it_and_a_screen_reader_is_told()
    {
        var (window, canvas) = Open(InterfaceLayout.Canvas);
        try
        {
            var editor = window.Editor;
            var panel = editor.Working.PanelOrder[0];
            editor.Select(panel);
            editor.AddBubbleToSelectedPanel();
            editor.Select(panel);
            editor.AddBubbleToSelectedPanel();
            editor.ClearSelection();
            canvas.Focus();
            Dispatcher.UIThread.RunJobs();

            var peer = ControlAutomationPeer.CreatePeerForElement(canvas);
            Assert.Equal(AutomationControlType.Pane, peer.GetAutomationControlType());
            Assert.Contains("nothing selected", peer.GetName());
            Assert.Equal(AutomationLiveSetting.Polite, peer.GetLiveSetting());
            var said = new List<string>();
            peer.PropertyChanged += (_, e) =>
            {
                if (e.Property == AutomationElementIdentifiers.NameProperty)
                    said.Add((string)e.NewValue!);
            };

            Press(window, Key.Tab);
            Assert.Same(canvas, Focused(window));
            Assert.Equal(panel, editor.SelectedPanelId);
            Assert.False(editor.HasSelectedBubble);
            Assert.StartsWith("Page 1, Panel 1 of", peer.GetName());

            Press(window, Key.Tab);
            Assert.True(editor.HasSelectedBubble);
            var first = editor.SelectedBubbleIndex;
            Assert.Contains("Speech bubble", peer.GetName());
            Assert.EndsWith("1 of 2 things", peer.GetName());
            Press(window, Key.Tab);
            Assert.NotEqual(first, editor.SelectedBubbleIndex);
            Assert.EndsWith("2 of 2 things", peer.GetName());

            Press(window, Key.Tab, RawInputModifiers.Shift);
            Assert.Equal(first, editor.SelectedBubbleIndex);
            Assert.Equal(peer.GetName(), said[^1]);
            Assert.True(said.Count >= 4, string.Join(" | ", said));
            Assert.Same(canvas, Focused(window));
        }
        finally
        {
            window.Close();
        }
    }

    [Fact]
    public void The_layers_list_is_gone_through_with_the_arrow_keys()
    {
        var (window, _) = Open(InterfaceLayout.Canvas);
        try
        {
            var editor = window.Editor;
            var panel = editor.Working.PanelOrder[0];
            editor.Select(panel);
            editor.AddBubbleToSelectedPanel();
            editor.Select(panel);
            editor.AddBubbleToSelectedPanel();
            editor.Select(panel);
            Dispatcher.UIThread.RunJobs();
            var layers = window.GetVisualDescendants().OfType<LayersView>().Single();
            var vm = (LayersViewModel)layers.DataContext!;
            Assert.Equal("Layers", AccessibilityAudit.NameOf(layers.List));

            for (var i = 0; i < 8 && Focused(window)?.FindAncestorOfType<LayersView>() is null; i++)
                Press(window, Key.F6);
            Assert.Same(layers.List, Focused(window));
            Press(window, Key.Right); // opens the panel if it's closed
            Press(window, Key.Down);

            Assert.True(editor.HasSelectedBubble);
            Assert.Same(layers.List, Focused(window));
            var front = editor.SelectedBubbleIndex;
            var order = PanelStack.Order(editor.Committed.Panels[panel]);
            Assert.Equal(order[^1].Index, front);

            // Ctrl+Down sends it back one.
            Press(window, Key.Down, RawInputModifiers.Control);
            order = PanelStack.Order(editor.Committed.Panels[panel]);
            Assert.NotEqual(new StackItem(StackKind.Bubble, editor.SelectedBubbleIndex), order[^1]);

            Press(window, Key.Enter);
            Assert.IsType<PageCanvasControl>(Focused(window));
            Assert.NotNull(vm);
        }
        finally
        {
            window.Close();
        }
    }
}

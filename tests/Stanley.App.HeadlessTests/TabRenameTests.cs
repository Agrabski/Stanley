using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Stanley.EditorFramework;
using Stanley.Editors;

namespace Stanley.App.HeadlessTests;

/// <summary>#36: double-clicking a page's or a character's tab renames it in place, like a spreadsheet's sheet tab.</summary>
[Collection("Page Editor Tests")]
public class TabRenameTests
{
    private static MainWindow Open(bool canvas)
    {
        if (canvas)
            return CanvasLayoutHarness.Open();
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new Documents.RecentProjects(null)));
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static TextBox Box(MainWindow window) => window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "TabNameBox");

    private static DocumentTabStripItem Tab(MainWindow window, IEditorPane pane) =>
        window.GetVisualDescendants().OfType<DocumentTabStripItem>().Single(t => ReferenceEquals(t.DataContext, pane));

    private static void DoubleClickTab(MainWindow window, IEditorPane pane)
    {
        var tab = Tab(window, pane);
        var at = tab.TranslatePoint(new Point(20, tab.Bounds.Height / 2), window)!.Value;
        // Clicks are counted by the clock and across windows: a click on the empty strip first makes
        // these one and two, and on a busy machine two can come too far apart to be a double-click.
        for (var tries = 0; tries < 10 && !Box(window).IsVisible; tries++)
        {
            Click(window, at + new Point(400, 0));
            Click(window, at);
            Click(window, at);
            Dispatcher.UIThread.RunJobs();
        }
        Assert.True(Box(window).IsVisible);
    }

    private static void Click(MainWindow window, Point at)
    {
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
    }

    private static void Type(MainWindow window, string text, PhysicalKey? then = null)
    {
        window.KeyTextInput(text);
        if (then is { } key)
            window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Double_clicking_a_page_tab_renames_the_page_in_place_and_undoes(bool canvas)
    {
        var window = Open(canvas);
        var state = window.WindowState;

        DoubleClickTab(window, window.Editor);
        var box = Box(window);
        Assert.True(box.IsFocused);
        Assert.Equal("Page 1", box.SelectedText); // typing replaces it
        var tab = Tab(window, window.Editor);
        Assert.Equal(tab.TranslatePoint(default, window)!.Value, box.TranslatePoint(default, window)!.Value);
        LookTabTests.Snapshot(window, canvas ? "rename-tab-canvas" : "rename-tab-ribbon");

        Type(window, "The chase", PhysicalKey.Enter);

        Assert.False(box.IsVisible);
        Assert.Equal("The chase", window.Editor.Title);
        Assert.Contains(tab.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "The chase");
        Assert.Equal("1 · The chase", window.ViewModel.Navigator!.CurrentPage.Caption);
        Assert.Equal(state, window.WindowState); // Dock's own double-click on the tab strip maximizes the window
        LookTabTests.Snapshot(window, canvas ? "renamed-tab-canvas" : "renamed-tab-ribbon");

        window.History.Undo();
        Assert.Equal("Page 1", window.Editor.Title);
        Assert.Equal("1", window.ViewModel.Navigator!.CurrentPage.Caption);
        Assert.False(window.History.CanUndo);
    }

    [Fact]
    public void Escape_and_an_empty_name_leave_the_tab_as_it_was()
    {
        var window = Open(canvas: true);

        DoubleClickTab(window, window.Editor);
        Type(window, "Oops", PhysicalKey.Escape);
        Assert.False(Box(window).IsVisible);
        Assert.Equal("Page 1", window.Editor.Title);

        DoubleClickTab(window, window.Editor);
        window.KeyPressQwerty(PhysicalKey.Delete, RawInputModifiers.None);
        Type(window, "  ", PhysicalKey.Enter);
        Assert.False(Box(window).IsVisible);
        Assert.Equal("Page 1", window.Editor.Title);
        Assert.False(window.History.CanUndo);
    }

    [Fact]
    public void A_character_tab_renames_the_character_and_a_press_elsewhere_keeps_the_name()
    {
        var window = Open(canvas: true);
        var characters = window.ViewModel.Characters!;
        var id = characters.CreateCharacter().Id;
        characters.OpenCharacter(id);
        var item = characters.Items.Single(c => c.Id == id);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(item.Editor, window.Workspace.ActiveEditor);

        DoubleClickTab(window, item.Editor);
        Type(window, "Zoë");
        var stage = window.GetVisualDescendants().OfType<CharacterEditorView>().Single();
        window.MouseDown(stage.TranslatePoint(new Point(5, stage.Bounds.Height / 2), window)!.Value, MouseButton.Left);
        window.MouseUp(stage.TranslatePoint(new Point(5, stage.Bounds.Height / 2), window)!.Value, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.False(Box(window).IsVisible);
        Assert.Equal("Zoë", item.Name);
        Assert.Equal("Zoë", item.Editor.Title);
        Assert.Same(item.Editor, window.Workspace.ActiveEditor);
    }

    [Fact]
    public void One_click_only_picks_the_tab()
    {
        var window = Open(canvas: true);
        var tab = Tab(window, window.Editor);
        var at = tab.TranslatePoint(new Point(20, tab.Bounds.Height / 2), window)!.Value;
        Click(window, at + new Point(400, 0));
        Click(window, at);
        Dispatcher.UIThread.RunJobs();
        Assert.False(Box(window).IsVisible);
    }
}

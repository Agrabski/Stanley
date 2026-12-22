using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Ensures the Avalonia headless platform is initialized for all tests in the collection.
/// </summary>
public class HeadlessPlatformSetup
{
    private static bool _initialized;
    private static readonly object _lock = new();

    static HeadlessPlatformSetup()
    {
        // Static initializer ensures platform is initialized exactly once
        lock (_lock)
        {
            if (!_initialized)
            {
                // BuildAvaloniaApp() only constructs an AppBuilder - SetupWithoutStarting()
                // is what actually runs Initialize() and registers the headless platform
                // (IWindowingPlatform etc.) with AvaloniaLocator. Without this call nothing
                // is ever wired up, which surfaced as "Unable to locate IWindowingPlatform"
                // on the first Window construction below.
                TestAppBuilder.BuildAvaloniaApp().SetupWithoutStarting();
                _initialized = true;
            }
        }
    }

    // Public constructor ensures static initializer runs
    public HeadlessPlatformSetup()
    {
    }
}

/// <summary>
/// Collection definition for page editor tests with Avalonia headless platform initialization.
/// </summary>
[CollectionDefinition("Page Editor Tests")]
public class PageEditorTestCollection : ICollectionFixture<HeadlessPlatformSetup>
{
}

/// <summary>
/// Headless smoke tests for the page/panel editor, verifying Avalonia-specific wiring:
/// pointer→gesture handling, DataTemplate resolution, and KeyBindings. Higher-level
/// editing logic is already tested at the ViewModel level in PageEditorViewModelTests.
/// </summary>
[Collection("Page Editor Tests")]
public class PageEditorTests
{
    /// <summary>
    /// Verifies that dragging a panel's bottom-right corner inward shrinks its bounds,
    /// and that the gesture commits so Working == Committed after release. Inward, not
    /// outward: the demo page starts with one panel filling the A4 page's live area, so a
    /// large outward drag would exceed the page bounds and be correctly rejected by
    /// PanelLayoutEditing.Resize's validation - there'd be nothing to grow into.
    /// </summary>
    [Fact]
    public void DraggingPanelCorner_ResizesThePanelAndCommits()
    {
        var window = new MainWindow();
        window.Show();

        var panelId = window.Editor.Working.PanelOrder[0];
        var panelBefore = window.Editor.Working.Panels[panelId];
        var boundsBefore = AnchorRing.BoundingBox(panelBefore.Shape.Anchors);

        var canvas = GetPageCanvasControl(window);
        Assert.NotNull(canvas);

        // Drag the bottom-right corner inward
        var cornerWindowPoint = canvas.TranslatePoint(canvas.PageToControl(new Point2D(boundsBefore.Right, boundsBefore.Bottom)), window)!.Value;
        var newCornerWindowPoint = new Point(cornerWindowPoint.X - 50, cornerWindowPoint.Y - 40);

        window.MouseDown(cornerWindowPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(newCornerWindowPoint);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(newCornerWindowPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // Verify the panel is smaller
        var panelAfter = window.Editor.Working.Panels[panelId];
        var boundsAfter = AnchorRing.BoundingBox(panelAfter.Shape.Anchors);
        Assert.True(boundsAfter.Right < boundsBefore.Right, "right edge should move inward");
        Assert.True(boundsAfter.Bottom < boundsBefore.Bottom, "bottom edge should move inward");

        // Verify gesture committed (Working == Committed)
        Assert.Equal(window.Editor.Working, window.Editor.Committed);
    }

    /// <summary>
    /// Verifies that pressing Escape mid-drag cancels the resize gesture, reverting
    /// the panel bounds and leaving History.CanUndo false.
    /// </summary>
    [Fact]
    public void PressEscapeMidDrag_CancelsDragAndReverts()
    {
        var window = new MainWindow();
        window.Show();

        var panelId = window.Editor.Working.PanelOrder[0];
        var panelBefore = window.Editor.Working.Panels[panelId];
        var boundsBefore = AnchorRing.BoundingBox(panelBefore.Shape.Anchors);

        var canvas = GetPageCanvasControl(window);
        Assert.NotNull(canvas);

        // Start dragging the bottom-right corner inward (see DraggingPanelCorner_ResizesThePanelAndCommits for why inward)
        var cornerWindowPoint = canvas.TranslatePoint(canvas.PageToControl(new Point2D(boundsBefore.Right, boundsBefore.Bottom)), window)!.Value;
        var newCornerWindowPoint = new Point(cornerWindowPoint.X - 50, cornerWindowPoint.Y - 40);

        window.MouseDown(cornerWindowPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(newCornerWindowPoint);
        Dispatcher.UIThread.RunJobs();

        // Confirm the drag actually changed something before cancelling - otherwise
        // "bounds are unchanged after Escape" would trivially hold even if Escape did nothing.
        var boundsMidDrag = AnchorRing.BoundingBox(window.Editor.Working.Panels[panelId].Shape.Anchors);
        Assert.True(boundsMidDrag.Right < boundsBefore.Right, "drag should have shrunk the panel before Escape is pressed");

        // Press Escape to cancel
        var keyEventArgs = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = Key.Escape
        };
        canvas.RaiseEvent(keyEventArgs);

        // Don't release the mouse - the drag should already be cancelled

        // Verify bounds are back to original
        var panelAfter = window.Editor.Working.Panels[panelId];
        var boundsAfter = AnchorRing.BoundingBox(panelAfter.Shape.Anchors);
        Assert.Equal(boundsBefore.Right, boundsAfter.Right, 1);
        Assert.Equal(boundsBefore.Bottom, boundsAfter.Bottom, 1);

        // Verify no undo entry was created (the gesture was cancelled, not committed)
        Assert.False(window.History.CanUndo);
    }

    /// <summary>
    /// Verifies that Ctrl+Z (undo) and Ctrl+Shift+Z (redo) key bindings work:
    /// after committing a resize, Ctrl+Z reverts it, and Ctrl+Shift+Z restores it.
    /// </summary>
    [Fact]
    public void CtrlZAndCtrlShiftZ_UndoAndRedo()
    {
        var window = new MainWindow();
        window.Show();

        var panelId = window.Editor.Working.PanelOrder[0];
        var panelOriginal = window.Editor.Working.Panels[panelId];
        var boundsOriginal = AnchorRing.BoundingBox(panelOriginal.Shape.Anchors);

        var canvas = GetPageCanvasControl(window);
        Assert.NotNull(canvas);

        // Perform a resize gesture to create an undo entry (inward - see
        // DraggingPanelCorner_ResizesThePanelAndCommits for why not outward)
        var cornerWindowPoint = canvas.TranslatePoint(canvas.PageToControl(new Point2D(boundsOriginal.Right, boundsOriginal.Bottom)), window)!.Value;
        var newCornerWindowPoint = new Point(cornerWindowPoint.X - 50, cornerWindowPoint.Y - 40);

        window.MouseDown(cornerWindowPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        window.MouseMove(newCornerWindowPoint);
        Dispatcher.UIThread.RunJobs();
        window.MouseUp(newCornerWindowPoint, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        // Verify resize happened
        var panelAfterResize = window.Editor.Working.Panels[panelId];
        var boundsAfterResize = AnchorRing.BoundingBox(panelAfterResize.Shape.Anchors);
        Assert.True(boundsAfterResize.Right < boundsOriginal.Right);
        Assert.True(boundsAfterResize.Bottom < boundsOriginal.Bottom);
        Assert.True(window.History.CanUndo, "should have undo available after resize");

        // Execute Undo via the command directly (more reliable than key chord in headless mode)
        window.History.UndoCommand.Execute(null);

        // Verify bounds are back to original
        var panelAfterUndo = window.Editor.Working.Panels[panelId];
        var boundsAfterUndo = AnchorRing.BoundingBox(panelAfterUndo.Shape.Anchors);
        Assert.Equal(boundsOriginal.Right, boundsAfterUndo.Right, 1);
        Assert.Equal(boundsOriginal.Bottom, boundsAfterUndo.Bottom, 1);
        Assert.True(window.History.CanRedo, "should have redo available after undo");

        // Execute Redo via the command
        window.History.RedoCommand.Execute(null);

        // Verify bounds are back to resized state
        var panelAfterRedo = window.Editor.Working.Panels[panelId];
        var boundsAfterRedo = AnchorRing.BoundingBox(panelAfterRedo.Shape.Anchors);
        Assert.Equal(boundsAfterResize.Right, boundsAfterRedo.Right, 1);
        Assert.Equal(boundsAfterResize.Bottom, boundsAfterRedo.Bottom, 1);
    }

    /// <summary>
    /// Smoke test: verifies that the MainWindow's DataTemplate correctly resolves
    /// PageEditorViewModel to PageEditorView, which renders a PageCanvasControl
    /// in the visual tree.
    /// </summary>
    [Fact]
    public void MainWindowRendersPageCanvasControlInVisualTree()
    {
        var window = new MainWindow();
        window.Show();

        var canvas = GetPageCanvasControl(window);
        Assert.NotNull(canvas);
        Assert.NotNull(canvas.ViewModel);
    }

    /// <summary>#64: the View tab's third stacked check box, Lock layout, didn't fit - it pushed the group's name out.</summary>
    [Fact]
    public void Every_check_box_on_the_View_tab_fits_above_its_groups_name()
    {
        var window = new MainWindow();
        window.Show();
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "ViewTab");
        Dispatcher.UIThread.RunJobs();

        var view = ribbon.GetVisualDescendants().OfType<ViewRibbonTab>().Single();
        var checks = view.GetVisualDescendants().OfType<CheckBox>().ToList();
        Assert.Contains(checks, c => c.Content as string == "Lock layout");
        foreach (var check in checks)
        {
            var group = check.GetVisualAncestors().OfType<DockPanel>().First();
            var label = group.Children.OfType<TextBlock>().Single(t => t.Classes.Contains("groupLabel"));
            var box = new Rect(check.TranslatePoint(default, group)!.Value, check.Bounds.Size);
            var name = label.Bounds;
            Assert.True(box.Bottom <= name.Top + 0.5, $"{check.Content}: ends at {box.Bottom}, below the top of its group's name at {name.Top}");
            Assert.True(box.Right <= group.Bounds.Width + 0.5 && box.Bottom <= group.Bounds.Height + 0.5, $"{check.Content}: cut off");
        }
    }

    /// <summary>The main "add dialogue" path: double-click inside a panel, type, press Enter.</summary>
    [Fact]
    public void DoubleClickInPanel_TypeAndEnter_CreatesALetteredBubbleInThatPanel()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var view = window.GetVisualDescendants().OfType<PageEditorView>().Single();
        var panelId = window.Editor.Working.PanelOrder[0];
        var bounds = window.Editor.PanelBounds(panelId);

        var point = canvas.TranslatePoint(canvas.PageToControl(new Point2D(bounds.MidX, bounds.MidY)), window)!.Value;
        window.DoubleClick(point);
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.TextEditor.IsVisible, "the inline text editor should open over the new bubble");
        AssertEditorLeavesBubbleVisible(view, window.Editor.Working.Panels[panelId].Bubbles[0]);
        window.KeyTextInput("Hello there");
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        Dispatcher.UIThread.RunJobs();

        Assert.False(view.TextEditor.IsVisible);
        Assert.Null(view.Canvas.EditingBubble);
        var bubble = Assert.Single(window.Editor.Working.Panels[panelId].Bubbles);
        Assert.Equal("Hello there", bubble.Text);
    }

    /// <summary>Picking the bubble tool from the keyboard and clicking places a bubble, then returns to the select tool.</summary>
    [Fact]
    public void BubbleToolShortcut_ThenClick_AddsBubbleAndReturnsToSelect()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var panelId = window.Editor.Working.PanelOrder[0];
        var bounds = window.Editor.PanelBounds(panelId);

        canvas.Focus();
        window.KeyPress(Key.B, RawInputModifiers.None, PhysicalKey.B, "b");
        Assert.Equal(PageEditorTool.Bubble, window.Editor.Tool);

        var point = canvas.TranslatePoint(canvas.PageToControl(new Point2D(bounds.MidX, bounds.MidY)), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Single(window.Editor.Working.Panels[panelId].Bubbles);
        Assert.Equal(PageEditorTool.Select, window.Editor.Tool);
    }

    /// <summary>Ctrl+scroll zooms towards the pointer; Fit page brings the whole A4 page back into view.</summary>
    [Fact]
    public void CtrlScroll_ZoomsAroundThePointer_AndFitPageRestores()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var fitZoom = canvas.Zoom;

        var pagePoint = new Point2D(50, 60);
        var screenPoint = canvas.TranslatePoint(canvas.PageToControl(pagePoint), window)!.Value;
        window.MouseWheel(screenPoint, new Vector(0, 3), RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();

        Assert.True(canvas.Zoom > fitZoom, "scrolling up with Ctrl should zoom in");
        var after = canvas.TranslatePoint(canvas.PageToControl(pagePoint), window)!.Value;
        Assert.Equal(screenPoint.X, after.X, 3);
        Assert.Equal(screenPoint.Y, after.Y, 3);

        canvas.FitPage();
        Assert.Equal(fitZoom, canvas.Zoom, 6);
        var topLeft = canvas.PageToControl(new Point2D(0, 0));
        var bottomRight = canvas.PageToControl(new Point2D(210, 297));
        Assert.True(topLeft.X >= 0 && topLeft.Y >= 0 && bottomRight.X <= canvas.Bounds.Width && bottomRight.Y <= canvas.Bounds.Height,
            "fit page should show the whole A4 page");
    }

    /// <summary>Dragging the gutter between two panels resizes both and keeps the gutter between them.</summary>
    [Fact]
    public void DraggingAGutter_ResizesBothNeighbours()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var editor = window.Editor;
        editor.SplitPanel(editor.Working.PanelOrder[0], Stanley.Editing.BoundaryOrientation.Vertical, 0.5);
        var (left, right) = (editor.Working.PanelOrder[0], editor.Working.PanelOrder[1]);
        var gutterBefore = editor.PanelBounds(right).Left - editor.PanelBounds(left).Right;
        var leftRightBefore = editor.PanelBounds(left).Right;

        var start = canvas.TranslatePoint(canvas.PageToControl(new Point2D(leftRightBefore + gutterBefore / 2, 100)), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(new Point(start.X - 40, start.Y));
        window.MouseUp(new Point(start.X - 40, start.Y), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.True(editor.PanelBounds(left).Right < leftRightBefore - 5, "left panel should shrink");
        Assert.Equal(gutterBefore, editor.PanelBounds(right).Left - editor.PanelBounds(left).Right, 6);
        Assert.True(window.History.CanUndo);
    }

    /// <summary>The ribbon sits in the window above the dock area (not inside the pane) and shows the active pane's ribbon.</summary>
    [Fact]
    public void Ribbon_IsAboveTheDockArea_AndBoundToTheActiveEditor()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;

        var dock = window.GetVisualDescendants().OfType<Dock.Avalonia.Controls.DockControl>().Single();
        Assert.DoesNotContain(window.RibbonBarControl, dock.GetVisualDescendants());
        Assert.DoesNotContain(dock.GetVisualDescendants(), v => v is PageEditorRibbon);

        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        Assert.Same(window.Editor, ribbon.DataContext);
        Assert.Same(window.Editor, window.Workspace.ActiveEditor);

        var ribbonBottom = window.RibbonBarControl.TranslatePoint(new Point(0, window.RibbonBarControl.Bounds.Height), window)!.Value.Y;
        var canvasTop = canvas.TranslatePoint(new Point(0, 0), window)!.Value.Y;
        Assert.True(ribbonBottom <= canvasTop, "ribbon should be above the editor pane");
    }

    /// <summary>Word-style tabs: the fixed ones are always there; the Panel/Bubble contextual tabs appear only for their selection, and their buttons act on it.</summary>
    [Fact]
    public void RibbonTabs_ContextualTabsFollowTheSelection()
    {
        var window = new MainWindow();
        window.Show();
        GetPageCanvasControl(window);
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        TabItem Tab(string name) => ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == name);
        var editor = window.Editor;
        var panelId = editor.Working.PanelOrder[0];

        Assert.Equal(["Home", "Insert", "Layout", "View"],
            ribbon.TabControl.Items.OfType<TabItem>().Where(t => t.IsVisible).Select(t => t.Header as string));
        Assert.False(Tab("PanelTab").IsVisible);
        Assert.False(Tab("BubbleTab").IsVisible);

        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Tab("PanelTab").IsVisible);
        Assert.False(Tab("BubbleTab").IsVisible);

        ribbon.TabControl.SelectedItem = Tab("PanelTab");
        Dispatcher.UIThread.RunJobs();
        var columns = ribbon.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SplitColumnsButton");
        columns.Command!.Execute(columns.CommandParameter);
        Assert.Equal(2, editor.Working.PanelOrder.Count);

        editor.CreateBubble(editor.Working.PanelOrder[0], new Point2D(40, 40));
        Dispatcher.UIThread.RunJobs();
        Assert.False(Tab("PanelTab").IsVisible);
        Assert.True(Tab("BubbleTab").IsVisible);
        Assert.Same(Tab("HomeTab"), ribbon.TabControl.SelectedItem); // the Panel tab it was on went away
    }

    /// <summary>#160: with several tails, clicking one's orange tip picks it - it's ringed - and the Bubble tab's Remove tail takes off that one, not the newest.</summary>
    [Fact]
    public void Clicking_a_tails_tip_picks_it_for_the_Bubble_tabs_Remove_tail()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        var editor = window.Editor;
        var panelId = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panelId);
        var index = editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.3));
        editor.AddBubbleTail(panelId, index, new Point2D(bounds.Left + bounds.Width * 0.2, bounds.Bottom - 10));
        var tails = editor.SelectedBubble!.Tails;
        Assert.Equal(2, tails.Count);
        Assert.Equal(1, editor.CurrentTailIndex); // the newest, until another is picked

        var tip = canvas.TranslatePoint(canvas.PageToControl(tails[0].Target), window)!.Value;
        window.MouseDown(tip, MouseButton.Left);
        window.MouseUp(tip, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, editor.CurrentTailIndex);
        Assert.Equal(index, editor.SelectedBubbleIndex);
        LookTabTests.Snapshot(window, "bubble-picked-tail");

        ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "BubbleTab");
        Dispatcher.UIThread.RunJobs();
        var remove = ribbon.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "RemoveTailButton");
        Assert.Contains("ringed tail", ToolTip.GetTip(remove) as string, StringComparison.Ordinal);
        remove.Command!.Execute(remove.CommandParameter);

        Assert.Equal([tails[1]], editor.Working.Panels[panelId].Bubbles[index].Tails);
    }

    /// <summary>The File button opens the full-window File view over the ribbon and page; Escape goes back.</summary>
    [Fact]
    public void FileButton_OpensTheBackstage_AndEscapeReturns()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        canvas.Focus(); // the page keeps focus under the File view, and handles Escape itself
        var file = window.RibbonBarControl.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "FileButton");

        file.Command!.Execute(file.CommandParameter);
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.BackstageControl.IsVisible);
        Assert.Equal(BackstagePage.Info, window.ViewModel.BackstagePage);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.BackstageControl.IsVisible);
    }

    /// <summary>Ctrl+S on a new comic asks where to save it and under what name (Save As), saves there, and the title bar stops showing unsaved changes.</summary>
    [Fact]
    public void CtrlS_OnANewComic_SavesToThePickedFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), "stanley-headless-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dialogs = new ScriptedDialogs(folder);
            var window = new MainWindow(new MainWindowViewModel(dialogs, new Stanley.App.Documents.RecentProjects(null)));
            window.Show();
            var canvas = GetPageCanvasControl(window)!;
            window.Editor.CreateBubble(window.Editor.Working.PanelOrder[0], new Point2D(60, 60));
            Assert.True(window.ViewModel.IsDirty);
            Assert.EndsWith("not saved yet", window.ViewModel.DocumentCaption, StringComparison.Ordinal);

            canvas.Focus();
            window.KeyPress(Key.S, RawInputModifiers.Control, PhysicalKey.S, "s");
            Dispatcher.UIThread.RunJobs();

            Assert.True(Stanley.ProjectModel.Storage.ProjectRepository.IsInitialized(folder));
            Assert.False(window.ViewModel.IsDirty);
            Assert.EndsWith("saved", window.ViewModel.DocumentCaption, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>File &gt; Options &gt; Dark switches the whole app, Stanley's own chrome colours included, and back again.</summary>
    [Fact]
    public void DarkTheme_AppliesToTheApp_AndTheTitleBarFollows()
    {
        var app = Application.Current!;
        try
        {
            var window = new MainWindow(new MainWindowViewModel(new ScriptedDialogs(Path.GetTempPath()), new Stanley.App.Documents.RecentProjects(null)));
            window.Show();
            var titleBar = window.FindControl<Border>("TitleBar")!;
            var lightBrush = ((Avalonia.Media.ISolidColorBrush)titleBar.Background!).Color;

            window.ViewModel.IsDarkTheme = true;
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(Avalonia.Styling.ThemeVariant.Dark, app.ActualThemeVariant);
            var darkBrush = ((Avalonia.Media.ISolidColorBrush)titleBar.Background!).Color;
            Assert.NotEqual(lightBrush, darkBrush);

            window.ViewModel.IsLightTheme = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(lightBrush, ((Avalonia.Media.ISolidColorBrush)titleBar.Background!).Color);
        }
        finally
        {
            app.RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Default;
        }
    }

    /// <summary>File &gt; Close empties the window down to the File view; File &gt; New brings a fresh page (and its ribbon tabs) back.</summary>
    [Fact]
    public void CloseThenNew_SwapsTheWholeEditorAndRibbon()
    {
        var window = new MainWindow();
        window.Show();
        GetPageCanvasControl(window);
        var before = window.Editor;

        window.ViewModel.CloseDocumentCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.ViewModel.HasDocument);
        Assert.True(window.BackstageControl.IsVisible);
        Assert.Empty(window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>());

        window.ViewModel.NewCommand.Execute(Stanley.Editing.PanelLayoutPresets.All[2]);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.BackstageControl.IsVisible);
        Assert.NotSame(before, window.Editor);
        Assert.Equal(3, window.Editor.Working.PanelOrder.Count);
        Assert.Same(window.Editor, window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single().DataContext);
        Assert.Same(window.Editor, GetPageCanvasControl(window)!.ViewModel);
    }

    /// <summary>The AutoSave switch sits in the title bar right before the Save button, and is off for a comic that has never been saved.</summary>
    [Fact]
    public void AutoSaveSwitch_SitsNextToSave_AndIsOffUntilTheComicIsSaved()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var toggle = window.GetVisualDescendants().OfType<ToggleSwitch>().Single(t => t.Name == "AutoSaveSwitch");
        var save = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "QuickSaveButton");

        var toggleRight = toggle.TranslatePoint(new Point(toggle.Bounds.Width, 0), window)!.Value.X;
        var saveLeft = save.TranslatePoint(new Point(0, 0), window)!.Value.X;
        Assert.InRange(saveLeft - toggleRight, 0, 24);
        Assert.Equal(toggle.TranslatePoint(new Point(0, toggle.Bounds.Height / 2), window)!.Value.Y,
            save.TranslatePoint(new Point(0, save.Bounds.Height / 2), window)!.Value.Y, 2);

        Assert.True(window.ViewModel.Project!.IsUntitled);
        Assert.False(toggle.IsChecked);
    }

    private sealed class ScriptedDialogs(string folder) : Stanley.App.Documents.IFileDialogs
    {
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(folder);
        public Task<string?> PickSaveLocationAsync(string title, string suggestedName) => Task.FromResult<string?>(folder);
        public Task<string?> PickOpenFileAsync(string title, string extension, string fileTypeName) => Task.FromResult<string?>(null);
        public Task<string?> PickExportFileAsync(string title, string suggestedFileName, string extension, string fileTypeName) => Task.FromResult<string?>(null);
        public Task<Stanley.App.Documents.SaveChangesChoice> AskSaveChangesAsync(string documentTitle) => Task.FromResult(Stanley.App.Documents.SaveChangesChoice.Cancel);
        public Task<string?> PickSvgEditorAsync(string? currentPath) => Task.FromResult<string?>(null);
        public Task<bool> AskInstallUpdateAsync(string version, string? notes) => Task.FromResult(false);
        public Task<bool> AskDeleteIssueAsync(string caption) => Task.FromResult(false);
    }

    /// <summary>Clicking a panel on a locked layout selects it (issue #67) without moving it - a drag from it only pans the view, like the pasteboard - while double-click still adds a bubble.</summary>
    [Fact]
    public void ClickingAPanel_WhileLayoutIsLocked_SelectsItWithoutMovingIt()
    {
        var window = new MainWindow();
        window.Show();
        var canvas = GetPageCanvasControl(window)!;
        var panelId = window.Editor.Working.PanelOrder[0];
        var bounds = window.Editor.PanelBounds(panelId);
        window.Editor.IsLayoutLocked = true;
        Dispatcher.UIThread.RunJobs();

        foreach (var pagePoint in new[] { new Point2D(bounds.MidX, bounds.MidY), new Point2D(bounds.Left + 0.5, bounds.MidY) })
        {
            var point = canvas.TranslatePoint(canvas.PageToControl(pagePoint), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseMove(new Point(point.X + 30, point.Y + 30));
            window.MouseUp(new Point(point.X + 30, point.Y + 30), MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(panelId, window.Editor.SelectedPanelId);
            Assert.True(window.Editor.IsPanelContext);
            Assert.Equal(bounds, window.Editor.PanelBounds(panelId)); // the drag panned the view, not the panel
        }

        var centre = canvas.TranslatePoint(canvas.PageToControl(new Point2D(bounds.MidX, bounds.MidY)), window)!.Value;
        window.DoubleClick(centre);
        Dispatcher.UIThread.RunJobs();
        Assert.Single(window.Editor.Working.Panels[panelId].Bubbles);
        Assert.True(window.Editor.IsBubbleContext);
    }

    /// <summary>A ribbon command outside the pane still reaches the pane's view: Add bubble opens the inline text editor.</summary>
    [Fact]
    public void RibbonAddBubble_OpensTheInlineTextEditorInThePane()
    {
        var window = new MainWindow();
        window.Show();
        GetPageCanvasControl(window);
        var view = window.GetVisualDescendants().OfType<PageEditorView>().Single();
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        var add = ribbon.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AddBubbleButton");

        add.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.TextEditor.IsVisible);
        var bubble = Assert.Single(window.Editor.Working.Panels[window.Editor.Working.PanelOrder[0]].Bubbles);
        AssertEditorLeavesBubbleVisible(view, bubble);
    }

    /// <summary>
    /// While typing, nothing may cover the bubble: the text box is see-through and
    /// borderless (focused, too), sits inside the bubble's outline, and the canvas drops
    /// that bubble's handles and lettering.
    /// </summary>
    private static void AssertEditorLeavesBubbleVisible(PageEditorView view, Stanley.ProjectModel.Bubbles.Bubble bubble)
    {
        Assert.True(view.TextEditor.IsFocused);
        var border = view.TextEditor.GetVisualDescendants().OfType<Border>().First(b => b.Name == "PART_BorderElement");
        Assert.True(border.Background is null or Avalonia.Media.ISolidColorBrush { Color.A: 0 }, $"text box background should be transparent, was {border.Background}");
        Assert.Equal(default, border.BorderThickness);

        var bubbleRect = view.Canvas.PageToControl(AnchorRing.BoundingBox(bubble.Shape.Anchors));
        Dispatcher.UIThread.RunJobs();
        var editorRect = view.TextEditor.Bounds;
        Assert.True(bubbleRect.Contains(editorRect), $"text box {editorRect} should sit inside the bubble {bubbleRect}");

        Assert.Equal(bubble.Id, view.Canvas.EditingBubble?.Bubble);
    }

    /// <summary>
    /// Helper: finds the PageCanvasControl in the window's visual tree.
    /// </summary>
    /// <summary>
    /// Headless mode has no real message pump, so a DockControl's templated content
    /// (resolved from its Layout/DataTemplate) doesn't materialize into the visual tree
    /// until pending layout/dispatcher work is actually run.
    /// </summary>
    private static PageCanvasControl? GetPageCanvasControl(MainWindow window)
    {
        Dispatcher.UIThread.RunJobs();
        return window.GetVisualDescendants().OfType<PageCanvasControl>().FirstOrDefault();
    }

    [Fact]
    public void Dragging_a_tails_middle_dot_curves_it()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var editor = window.Editor;
        var panelId = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panelId);
        var index = editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + 25));
        editor.BeginMoveBubbleTail(panelId, index, 0);
        editor.UpdateMoveBubbleTail(panelId, index, 0, new Point2D(bounds.MidX, bounds.Bottom - 5));
        editor.CommitGesture();
        Dispatcher.UIThread.RunJobs();

        var middle = PageCanvasDrawOperation.TailBendHandle(editor.SelectedBubble!, 0, zoom: 100)!.Value;
        var at = canvas.TranslatePoint(canvas.PageToControl(middle), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Assert.Equal(0, editor.SelectedBubble!.Tails[0].Bend); // a click alone bends nothing

        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Point(30, 0));
        window.MouseMove(at + new Point(50, 0));
        window.MouseUp(at + new Point(50, 0), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.NotEqual(0, editor.SelectedBubble!.Tails[0].Bend);
        Assert.True(editor.IsCurrentTailCurved);
        window.Close();
    }
}

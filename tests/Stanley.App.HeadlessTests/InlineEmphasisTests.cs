using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SkiaSharp;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// Stressing one word of a bubble or a free text (docs/inline-text-editing.md §6): select it
/// while typing and press Ctrl+B / Ctrl+I or the Bold / Italic buttons; the editor shows it
/// stressed and breaks its lines where the page will.
/// </summary>
[Collection("Page Editor Tests")]
public class InlineEmphasisTests
{
    //                            0123456789
    private const string Words = "I said no!";
    private const string Long = "I told you the bridge was closed three times already, but nobody on this crew ever listens to a word I say";

    private static (MainWindow Window, PageCanvasControl Canvas, PageEditorView View, PanelId Panel, Rect2D Bounds) Open()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var view = window.GetVisualDescendants().OfType<PageEditorView>().Single();
        var panelId = window.Editor.Working.PanelOrder[0];
        return (window, canvas, view, panelId, window.Editor.PanelBounds(panelId));
    }

    private static Point At(MainWindow window, PageCanvasControl canvas, double x, double y) =>
        canvas.TranslatePoint(canvas.PageToControl(new Point2D(x, y)), window)!.Value;

    private static void TypeBubble(MainWindow window, PageCanvasControl canvas, Rect2D panel, string words)
    {
        window.DoubleClick(At(window, canvas, panel.MidX, panel.MidY));
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput(words);
        Dispatcher.UIThread.RunJobs();
    }

    private static void SelectTyped(PageEditorView view, int start, int length)
    {
        // Moving the caret drops the selection, as a click does; dragging sets the two ends.
        view.TextEditor.CaretIndex = start;
        view.TextEditor.SelectionStart = start;
        view.TextEditor.SelectionEnd = start + length;
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(MainWindow window, Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.Control)
    {
        window.KeyPress(key, modifiers, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void PressEnter(MainWindow window) => Press(window, Key.Enter, PhysicalKey.Enter, RawInputModifiers.None);

    private static Bubble OnlyBubble(MainWindow window, PanelId panel) => Assert.Single(window.Editor.Working.Panels[panel].Bubbles);

    [Fact]
    public void Ctrl_B_and_Ctrl_I_stress_just_the_selected_word()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);

        SelectTyped(view, 7, 2);
        Press(window, Key.B, PhysicalKey.B);
        Press(window, Key.I, PhysicalKey.I);

        Assert.True(view.TextEditor.IsVisible, "styling a word mustn't close the editor");
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], view.TypedEmphasis);
        Assert.Equal(Words, view.TextEditor.Text);

        PressEnter(window);
        var bubble = OnlyBubble(window, panelId);
        Assert.Equal(Words, bubble.Text);
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], bubble.Emphasis);
        Assert.False(bubble.Bold);
        Assert.False(bubble.Italic);
    }

    [Fact]
    public void With_nothing_selected_Ctrl_B_is_the_whole_bubble_as_ever()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);

        Press(window, Key.B, PhysicalKey.B);
        PressEnter(window);

        var bubble = OnlyBubble(window, panelId);
        Assert.True(bubble.Bold);
        Assert.Null(bubble.Emphasis);

        // And with the bubble just selected, not typed into.
        canvas.Focus();
        Press(window, Key.I, PhysicalKey.I);
        Assert.True(OnlyBubble(window, panelId).Italic);
        Assert.Null(OnlyBubble(window, panelId).Emphasis);
    }

    [Fact]
    public void The_Bold_and_Italic_buttons_show_and_change_the_selection_while_typing()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);
        var vm = window.Editor;
        var ribbon = window.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        var bold = ribbon.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Name == "BoldButton");

        SelectTyped(view, 7, 2);
        Assert.False(vm.IsTextBold);
        Assert.NotNull(vm.InlineSelection);
        bold.IsChecked = true; // what a click does
        Dispatcher.UIThread.RunJobs();

        Assert.True(view.TextEditor.IsVisible);
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true)], view.TypedEmphasis);
        Assert.True(vm.IsTextBold);
        Assert.True(bold.IsChecked);
        Assert.False(vm.IsTextItalic);

        // Another word: the buttons follow the selection...
        SelectTyped(view, 2, 4);
        Assert.False(vm.IsTextBold);
        Assert.False(bold.IsChecked);
        // ...a selection only partly bold isn't bold...
        SelectTyped(view, 5, 4);
        Assert.False(vm.IsTextBold);
        // ...and with none they're the whole bubble's again.
        SelectTyped(view, 3, 0);
        Assert.Null(vm.InlineSelection);
        Assert.False(vm.IsTextBold);

        // Pressing it again on the bold word takes it off, leaving no trace.
        SelectTyped(view, 7, 2);
        Assert.True(bold.IsChecked);
        bold.IsChecked = false;
        Dispatcher.UIThread.RunJobs();
        Assert.Null(view.TypedEmphasis);

        PressEnter(window);
        Assert.Null(OnlyBubble(window, panelId).Emphasis);
        Assert.Null(vm.InlineSelection);
    }

    [Fact]
    public void Typing_inside_a_stressed_word_carries_on_stressed_and_before_it_moves_it_along()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);
        SelectTyped(view, 7, 2);
        Press(window, Key.B, PhysicalKey.B);

        SelectTyped(view, 9, 0);
        window.KeyTextInput("pe");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("I said nope!", view.TextEditor.Text);
        Assert.Equal([new EmphasisSpan(7, 4, Bold: true)], view.TypedEmphasis);

        SelectTyped(view, 0, 0);
        window.KeyTextInput("So ");
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([new EmphasisSpan(10, 4, Bold: true)], view.TypedEmphasis);

        PressEnter(window);
        Assert.Equal("So I said nope!", OnlyBubble(window, panelId).Text);
        Assert.Equal([new EmphasisSpan(10, 4, Bold: true)], OnlyBubble(window, panelId).Emphasis);
    }

    [Fact]
    public void Stressing_a_word_is_undone_and_redone_with_its_words_and_Esc_throws_it_away()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);
        PressEnter(window);
        Assert.Null(OnlyBubble(window, panelId).Emphasis);

        // Only the stress changes: that alone is kept, as one step.
        window.Editor.RequestTextEdit(panelId, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.TextEditor.IsVisible);
        SelectTyped(view, 7, 2);
        Press(window, Key.I, PhysicalKey.I);
        PressEnter(window);
        Assert.Equal([new EmphasisSpan(7, 2, Italic: true)], OnlyBubble(window, panelId).Emphasis);

        window.History.Undo();
        Assert.Null(OnlyBubble(window, panelId).Emphasis);
        Assert.Equal(Words, OnlyBubble(window, panelId).Text);
        window.History.Redo();
        Assert.Equal([new EmphasisSpan(7, 2, Italic: true)], OnlyBubble(window, panelId).Emphasis);

        // Opened again it shows what's stored; Esc keeps that.
        window.Editor.RequestTextEdit(panelId, 0);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([new EmphasisSpan(7, 2, Italic: true)], view.TypedEmphasis);
        var presenter = view.TextEditor.GetVisualDescendants().OfType<EmphasisTextPresenter>().Single();
        Assert.Equal(view.TypedEmphasis, presenter.Emphasis);
        SelectTyped(view, 0, 1);
        Press(window, Key.B, PhysicalKey.B);
        Assert.Equal(2, view.TypedEmphasis!.Count);
        Press(window, Key.Escape, PhysicalKey.Escape, RawInputModifiers.None);
        Assert.Equal([new EmphasisSpan(7, 2, Italic: true)], OnlyBubble(window, panelId).Emphasis);
    }

    [Fact]
    public void A_copied_bubble_keeps_its_stressed_word()
    {
        var (window, canvas, view, panelId, bounds) = Open();
        TypeBubble(window, canvas, bounds, Words);
        SelectTyped(view, 7, 2);
        Press(window, Key.B, PhysicalKey.B);
        PressEnter(window);

        window.Editor.Select(panelId, 0);
        window.Editor.Duplicate();

        var bubbles = window.Editor.Working.Panels[panelId].Bubbles;
        Assert.Equal(2, bubbles.Count);
        Assert.All(bubbles, b => Assert.Equal([new EmphasisSpan(7, 2, Bold: true)], b.Emphasis));
    }

    /// <summary>The editor letters the stressed stretch in its own face, so its lines must break where the page - which measures each run in its face - breaks them.</summary>
    [Fact]
    public void A_bubble_with_a_stressed_stretch_breaks_its_lines_where_the_page_does_while_typing()
    {
        var (window, canvas, view, _, bounds) = Open();
        TypeBubble(window, canvas, bounds, Long);
        var start = Long.IndexOf("closed", StringComparison.Ordinal);
        var length = Long.IndexOf(", but", StringComparison.Ordinal) - start;

        SelectTyped(view, start, length);
        Press(window, Key.B, PhysicalKey.B);
        Press(window, Key.I, PhysicalKey.I);
        SelectTyped(view, Long.Length, 0);

        var draft = view.Canvas.EditingBubble?.Draft;
        Assert.NotNull(draft);
        Assert.Equal([new EmphasisSpan(start, length, Bold: true, Italic: true)], draft.Emphasis);
        using var styled = StyledLettering.For(Long, draft.Emphasis, PageRenderer.FontSizeMm, false, false, null);
        Assert.NotNull(styled);
        using var paint = new SKPaint { IsAntialias = true };
        var onPage = styled.Wrap(paint, (float)BubbleTextRenderer.TextArea(draft).Width);

        var layout = view.TextEditor.GetVisualDescendants().OfType<TextPresenter>().Single().TextLayout;
        var typed = layout.TextLines.Select(l => Long.Substring(l.FirstTextSourceIndex, l.Length).TrimEnd()).ToList();
        Assert.True(onPage.Count > 1, "the test text should need more than one line");
        Assert.Equal(onPage.Select(l => l.Text).ToList(), typed);
        // And each line is as wide in the editor as the page measures it - bold italics and all.
        for (var i = 0; i < onPage.Count; i++)
        {
            var width = layout.TextLines[i].Width / canvas.Zoom;
            Assert.Equal(onPage[i].Width, width, width * 2e-3);
        }
        LookTabTests.Snapshot(window, "inline-emphasis");
        PressEnter(window);
        LookTabTests.Snapshot(window, "inline-emphasis-kept");
    }

    [Fact]
    public void A_free_text_takes_a_stressed_word_the_same_way()
    {
        var (window, _, view, panelId, bounds) = Open();
        var index = window.Editor.CreateText(panelId, new Point2D(bounds.MidX, bounds.MidY));
        window.Editor.RequestElementTextEdit(panelId, index);
        Dispatcher.UIThread.RunJobs();
        window.KeyTextInput(Words);
        Dispatcher.UIThread.RunJobs();

        SelectTyped(view, 7, 2);
        Press(window, Key.B, PhysicalKey.B);
        var draft = view.Canvas.EditingTextDraft;
        Assert.NotNull(draft);
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true)], draft.Emphasis);
        PressEnter(window);

        var text = Assert.IsType<TextElement>(window.Editor.Working.Panels[panelId].Elements[index]);
        Assert.Equal(Words, text.Text);
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true)], text.Emphasis);
        Assert.False(text.Style.Bold);
        // Its box was sized for the stressed word, not the plain one.
        Assert.True(text.Bounds.Height >= ElementRenderer.NeededHeight(text) - 1e-6);
    }
}

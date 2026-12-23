using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors.Tests;

/// <summary>A stressed word in a bubble or a free text, as the page editor keeps it and as its Bold / Italic buttons see it (docs/inline-text-editing.md §6).</summary>
public class PageEditorEmphasisTests
{
    private static (EditorHistory History, PageEditorViewModel Editor, PanelId Panel) NewEditor()
    {
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(new Rect2D(10, 10, 190, 270)), Background: null, CharacterInstances: [], Bubbles: []);
        var history = new EditorHistory();
        var editor = new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel }));
        return (history, editor, panelId);
    }

    [Fact]
    public void Words_and_their_stress_are_kept_as_one_undo_step()
    {
        var (history, editor, panelId) = NewEditor();
        var index = editor.CreateBubble(panelId, new Point2D(100, 100));

        editor.SetBubbleText(panelId, index, "I said no!", [new EmphasisSpan(7, 2, Bold: true, Italic: true)]);

        var bubble = editor.Working.Panels[panelId].Bubbles[index];
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], bubble.Emphasis);
        history.Undo();
        Assert.Equal("", editor.Working.Panels[panelId].Bubbles[index].Text);
        Assert.Null(editor.Working.Panels[panelId].Bubbles[index].Emphasis);
        history.Redo();
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], editor.Working.Panels[panelId].Bubbles[index].Emphasis);
    }

    [Fact]
    public void A_bubble_grows_for_its_stressed_words_and_the_preview_is_what_is_kept()
    {
        var (_, editor, panelId) = NewEditor();
        var index = editor.CreateBubble(panelId, new Point2D(100, 100));
        var words = string.Join(" ", Enumerable.Repeat("thunder", 30));
        IReadOnlyList<EmphasisSpan> all = [new(0, words.Length, Bold: true)];

        var preview = editor.PreviewBubbleText(panelId, index, words, all);
        Assert.NotNull(preview);
        Assert.Equal("", editor.Working.Panels[panelId].Bubbles[index].Text);
        editor.SetBubbleText(panelId, index, words, all);

        var kept = editor.Working.Panels[panelId].Bubbles[index];
        Assert.Equal(AnchorRing.BoundingBox(preview.Shape.Anchors), AnchorRing.BoundingBox(kept.Shape.Anchors));
        Assert.Equal(1f, BubbleTextRenderer.NeededScale(kept, PageRenderer.FontSizeMm));
        // Bolder words need at least the room plain ones do.
        var plain = editor.PreviewBubbleText(panelId, index, words, null);
        Assert.NotNull(plain);
        Assert.True(AnchorRing.BoundingBox(kept.Shape.Anchors).Width >= AnchorRing.BoundingBox(plain.Shape.Anchors).Width);
    }

    [Fact]
    public void Changing_only_the_words_keeps_the_stress_on_them()
    {
        var (_, editor, panelId) = NewEditor();
        var index = editor.CreateBubble(panelId, new Point2D(100, 100));
        editor.SetBubbleText(panelId, index, "I said no!", [new EmphasisSpan(7, 2, Bold: true)]);

        editor.SetBubbleText(panelId, index, "Well, I said no!");

        Assert.Equal([new EmphasisSpan(13, 2, Bold: true)], editor.Working.Panels[panelId].Bubbles[index].Emphasis);
    }

    [Fact]
    public void The_whole_bubbles_bold_leaves_a_stressed_word_as_it_is()
    {
        var (_, editor, panelId) = NewEditor();
        var index = editor.CreateBubble(panelId, new Point2D(100, 100));
        editor.SetBubbleText(panelId, index, "I said no!", [new EmphasisSpan(7, 2, Bold: true, Italic: true)]);
        editor.Select(panelId, index);

        editor.IsTextBold = true;

        var bubble = editor.Working.Panels[panelId].Bubbles[index];
        Assert.True(bubble.Bold);
        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], bubble.Emphasis);
    }

    [Fact]
    public void A_free_texts_words_and_stress_are_kept_together()
    {
        var (history, editor, panelId) = NewEditor();
        var index = editor.CreateText(panelId, new Point2D(100, 100));

        var preview = editor.PreviewElementText(panelId, index, "KRAK a-thoom", [new EmphasisSpan(0, 4, Bold: true)]);
        editor.SetElementText(panelId, index, "KRAK a-thoom", [new EmphasisSpan(0, 4, Bold: true)]);

        var text = Assert.IsType<TextElement>(editor.Working.Panels[panelId].Elements[index]);
        Assert.Equal([new EmphasisSpan(0, 4, Bold: true)], text.Emphasis);
        Assert.Equal(preview?.Bounds, text.Bounds);
        history.Undo();
        Assert.Null(Assert.IsType<TextElement>(editor.Working.Panels[panelId].Elements[index]).Emphasis);
    }

    [Fact]
    public void While_the_inline_editor_has_a_selection_Bold_and_Italic_are_about_it()
    {
        var (history, editor, panelId) = NewEditor();
        var index = editor.CreateBubble(panelId, new Point2D(100, 100));
        editor.Select(panelId, index);
        var asked = new List<(EmphasisKind Kind, bool Value)>();
        editor.InlineEmphasisRequested += (kind, value) => asked.Add((kind, value));
        var raised = new List<string?>();
        editor.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        var before = editor.Working;
        var steps = history.CanUndo;

        editor.InlineSelection = new InlineTextSelection(Bold: true, Italic: false);
        Assert.Contains(nameof(PageEditorViewModel.IsTextBold), raised);
        Assert.Contains(nameof(PageEditorViewModel.IsTextItalic), raised);
        Assert.True(editor.IsTextBold);
        Assert.False(editor.IsTextItalic);

        editor.IsTextItalic = true;
        editor.ToggleEmphasis(EmphasisKind.Bold);

        Assert.Equal([(EmphasisKind.Italic, true), (EmphasisKind.Bold, false)], asked);
        Assert.Same(before, editor.Working); // the whole bubble wasn't touched
        Assert.Equal(steps, history.CanUndo);

        // No selection: the whole bubble again.
        editor.InlineSelection = null;
        Assert.False(editor.IsTextBold);
        editor.ToggleEmphasis(EmphasisKind.Bold);
        Assert.True(editor.Working.Panels[panelId].Bubbles[index].Bold);
        Assert.Equal(2, asked.Count);
    }
}

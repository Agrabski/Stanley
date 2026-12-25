using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>What the inline text editor has selected, as the Bold and Italic buttons show it: whether all of it is bold, and italic.</summary>
public readonly record struct InlineTextSelection(bool Bold, bool Italic);

// Stressing part of a bubble's or a text's words (docs/inline-text-editing.md §6). The words
// and their emphasis are kept together, as one undo step, by the inline editor; while it has
// some of them selected, the Font group's Bold and Italic are about that selection - they
// show it and change it - and go back to the whole bubble or text when it has none.
public sealed partial class PageEditorViewModel
{
    private InlineTextSelection? _inlineSelection;

    /// <summary>
    /// Set by the inline text editor while part of its text is selected (null otherwise): Bold
    /// and Italic then show this, and pressing one asks the editor to change the selection
    /// (<see cref="InlineEmphasisRequested"/>) instead of the whole bubble or text.
    /// </summary>
    public InlineTextSelection? InlineSelection
    {
        get => _inlineSelection;
        set
        {
            if (_inlineSelection == value)
                return;
            _inlineSelection = value;
            OnPropertyChanged(nameof(IsTextBold));
            OnPropertyChanged(nameof(IsTextItalic));
        }
    }

    /// <summary>Bold or Italic was pressed while the inline editor has a selection: it makes the selected words that (true) or takes it off them.</summary>
    public event Action<EmphasisKind, bool>? InlineEmphasisRequested;

    /// <summary>Ctrl+B / Ctrl+I and their buttons: flips bold (or italic) on the inline editor's selection, else on the whole selected bubble or text (or what the next one gets).</summary>
    public void ToggleEmphasis(EmphasisKind kind)
    {
        if (kind == EmphasisKind.Bold)
            IsTextBold = !IsTextBold;
        else
            IsTextItalic = !IsTextItalic;
    }

    /// <summary>True when the press was for the inline editor's selection, and has been passed on to it.</summary>
    private bool StressInlineSelection(EmphasisKind kind, bool value)
    {
        if (_inlineSelection is null || InlineEmphasisRequested is not { } requested)
            return false;
        requested(kind, value);
        return true;
    }

    /// <summary>Sets a bubble's words and which of them are stressed (one undo step), growing it to fit them.</summary>
    public void SetBubbleText(PanelId panelId, int bubbleIndex, string text, IReadOnlyList<EmphasisSpan>? emphasis) =>
        Apply(WithBubbleText(Working, panelId, bubbleIndex, text, emphasis));

    /// <summary>The bubble exactly as <see cref="SetBubbleText(PanelId, int, string, IReadOnlyList{EmphasisSpan})"/> would leave it, without changing anything - for the inline editor to show while typing.</summary>
    public Bubble? PreviewBubbleText(PanelId panelId, int bubbleIndex, string text, IReadOnlyList<EmphasisSpan>? emphasis) =>
        WithBubbleText(Working, panelId, bubbleIndex, text, emphasis) is { IsValid: true } result && result.Value.Panels.TryGetValue(panelId, out var panel)
            ? panel.Bubbles[bubbleIndex]
            : null;

    private static EditResult<PageDocument> WithBubbleText(PageDocument document, PanelId panelId, int bubbleIndex, string text, IReadOnlyList<EmphasisSpan>? emphasis) =>
        EditBubbleInPanel(document, panelId, bubbleIndex, (b, _) =>
        {
            var set = BubbleEditing.SetText(b, text, emphasis);
            return set.IsValid ? GrownBubbleEdit(set.Value) : set;
        });

    /// <summary>Sets a text element's words and which of them are stressed (one undo step), its box following them as <see cref="SetElementText(PanelId, int, string)"/> has it.</summary>
    public void SetElementText(PanelId panelId, int index, string value, IReadOnlyList<EmphasisSpan>? emphasis) =>
        Apply(WithElementText(Working, panelId, index, value, emphasis));

    /// <summary>The text element exactly as <see cref="SetElementText(PanelId, int, string, IReadOnlyList{EmphasisSpan})"/> would leave it, without changing anything - for the inline editor to show while typing.</summary>
    public TextElement? PreviewElementText(PanelId panelId, int index, string value, IReadOnlyList<EmphasisSpan>? emphasis) =>
        WithElementText(Working, panelId, index, value, emphasis) is { IsValid: true } result && result.Value.Panels.TryGetValue(panelId, out var panel)
            ? panel.Elements[index] as TextElement
            : null;

    private EditResult<PageDocument> WithElementText(PageDocument document, PanelId panelId, int index, string value, IReadOnlyList<EmphasisSpan>? emphasis) =>
        EditElementInPanel(document, panelId, index, e => e is TextElement text
            ? TextEditing.SetText(text, value, emphasis) is { IsValid: true } set
                ? EditResult<PanelElement>.Success(SizedToText(set.Value, Bounds(document.Panels[panelId])))
                : EditResult<PanelElement>.Failure(T("Text can't exceed {0} characters.", TextEditing.MaxTextLength))
            : EditResult<PanelElement>.Failure(T("That isn't text.")));
}

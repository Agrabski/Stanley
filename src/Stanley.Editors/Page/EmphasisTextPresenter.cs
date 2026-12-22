using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors;

/// <summary>
/// The inline text editor's own text presenter: a <see cref="TextPresenter"/> that letters
/// some stretches of what's typed bolder or more slanted than the rest
/// (<see cref="Emphasis"/>), so a stressed word looks stressed while it's being typed and
/// the lines break where the page will break them (docs/inline-text-editing.md §6). A plain
/// text box letters everything in one face; this is the one thing it adds. With nothing
/// stressed it lays text out exactly as its base does.
/// </summary>
public sealed class EmphasisTextPresenter : TextPresenter
{
    private IReadOnlyList<EmphasisSpan>? _emphasis;

    protected override Type StyleKeyOverride => typeof(TextPresenter);

    /// <summary>The stressed stretches of <see cref="TextPresenter.Text"/>; what they leave alone is lettered in the presenter's own weight and style.</summary>
    public IReadOnlyList<EmphasisSpan>? Emphasis
    {
        get => _emphasis;
        set
        {
            if (ReferenceEquals(_emphasis, value))
                return;
            _emphasis = value;
            InvalidateTextLayout();
        }
    }

    protected override TextLayout CreateTextLayout()
    {
        var plain = base.CreateTextLayout();
        var text = Text;
        // Not while an input method is composing: its text isn't in Text yet, so the spans
        // wouldn't line up with what's shown.
        if (_emphasis is null || string.IsNullOrEmpty(text) || !string.IsNullOrEmpty(PreeditText) || PasswordChar != default)
            return plain;

        var overrides = Overrides(text);
        if (overrides.Count == 0)
            return plain;

        var layout = new TextLayout(
            text,
            new Typeface(FontFamily, FontStyle, FontWeight, FontStretch),
            FontSize,
            Foreground,
            TextAlignment,
            TextWrapping,
            null,
            null,
            FlowDirection,
            plain.MaxWidth,
            plain.MaxHeight,
            LineHeight,
            LetterSpacing,
            0,
            FontFeatures,
            overrides);
        plain.Dispose();
        return layout;
    }

    /// <summary>One run per stretch that isn't lettered as the rest: a stressed one, or a selected one where selections change the letters' colour (the base's own override, which a second list would otherwise lose).</summary>
    private List<ValueSpan<TextRunProperties>> Overrides(string text)
    {
        var (bold, italic) = EmphasisSpans.Expand(_emphasis, text.Length);
        var wholeBold = FontWeight >= FontWeight.SemiBold;
        var wholeItalic = FontStyle != FontStyle.Normal;
        var selectionStart = Math.Min(SelectionStart, SelectionEnd);
        var selectionEnd = Math.Max(SelectionStart, SelectionEnd);
        var selectedBrush = ShowSelectionHighlight ? SelectionForegroundBrush : null;

        var overrides = new List<ValueSpan<TextRunProperties>>();
        for (var i = 0; i < text.Length;)
        {
            var start = i;
            var isBold = bold[i] ?? wholeBold;
            var isItalic = italic[i] ?? wholeItalic;
            var selected = selectedBrush is not null && i >= selectionStart && i < selectionEnd;
            while (i < text.Length && (bold[i] ?? wholeBold) == isBold && (italic[i] ?? wholeItalic) == isItalic
                   && (selectedBrush is not null && i >= selectionStart && i < selectionEnd) == selected)
                i++;
            if (isBold == wholeBold && isItalic == wholeItalic && !selected)
                continue;

            var typeface = new Typeface(
                FontFamily,
                isItalic == wholeItalic ? FontStyle : isItalic ? FontStyle.Italic : FontStyle.Normal,
                isBold == wholeBold ? FontWeight : isBold ? FontWeight.Bold : FontWeight.Normal,
                FontStretch);
            overrides.Add(new ValueSpan<TextRunProperties>(start, i - start,
                new GenericTextRunProperties(typeface, FontSize, foregroundBrush: selected ? selectedBrush : Foreground, fontFeatures: FontFeatures)));
        }
        return overrides;
    }
}

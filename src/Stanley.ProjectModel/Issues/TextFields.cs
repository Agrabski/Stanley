namespace Stanley.ProjectModel.Issues;

/// <summary>
/// Stanley's fields, like Word's: a name in braces inside a text - <c>{title}</c>,
/// <c>{issue}</c> - that shows the comic's own value wherever the text is drawn, printed
/// or exported. The text keeps the field, so it follows the comic when its title or issue
/// number changes, while the words around it are the user's own ("Wydanie #{issue}").
/// Names are matched ignoring case; anything else in braces is left as typed.
/// </summary>
/// <param name="Title">The comic's title (File › Info).</param>
/// <param name="Issue">The issue's number as displayed ("1", "0", "1.5").</param>
public sealed record TextFields(string Title, string Issue)
{
    public const string TitleField = "{title}";
    public const string IssueField = "{issue}";

    /// <summary><paramref name="text"/> with every field replaced by its value, in one pass (a title that itself contains "{issue}" stays as it is).</summary>
    public string Fill(string text)
    {
        if (!text.Contains('{', StringComparison.Ordinal))
            return text;

        var filled = new System.Text.StringBuilder(text.Length);
        for (var i = 0; i < text.Length;)
        {
            if (At(text, i, TitleField))
            {
                filled.Append(Title);
                i += TitleField.Length;
            }
            else if (At(text, i, IssueField))
            {
                filled.Append(Issue);
                i += IssueField.Length;
            }
            else
            {
                filled.Append(text[i++]);
            }
        }
        return filled.ToString();
    }

    /// <summary>
    /// Where <paramref name="emphasis"/> - spans over <paramref name="text"/> as it's stored -
    /// lands once <see cref="Fill(string)"/> has put the values in: a value is lettered as its
    /// field's opening brace was, and everything after it moves along.
    /// </summary>
    public IReadOnlyList<EmphasisSpan>? Fill(string text, IReadOnlyList<EmphasisSpan>? emphasis)
    {
        if (emphasis is null || emphasis.Count == 0)
            return null;
        if (!text.Contains('{', StringComparison.Ordinal))
            return emphasis;

        var (bold, italic) = EmphasisSpans.Expand(emphasis, text.Length);
        var filledBold = new List<bool?>(text.Length);
        var filledItalic = new List<bool?>(text.Length);
        for (var i = 0; i < text.Length;)
        {
            var (value, field) = At(text, i, TitleField) ? (Title, TitleField) : At(text, i, IssueField) ? (Issue, IssueField) : (null, null);
            var count = value?.Length ?? 1;
            for (var n = 0; n < count; n++)
            {
                filledBold.Add(bold[i]);
                filledItalic.Add(italic[i]);
            }
            i += field?.Length ?? 1;
        }
        return EmphasisSpans.Collapse(filledBold, filledItalic);
    }

    /// <summary><paramref name="bubble"/> as it's drawn: fields filled in, its emphasis still on the same words.</summary>
    public Bubbles.Bubble Fill(Bubbles.Bubble bubble) =>
        bubble with { Text = Fill(bubble.Text), Emphasis = Fill(bubble.Text, bubble.Emphasis) };

    /// <summary><paramref name="text"/> as it's drawn: fields filled in, its emphasis still on the same words.</summary>
    public TextElement Fill(TextElement text) =>
        text with { Text = Fill(text.Text), Emphasis = Fill(text.Text, text.Emphasis) };

    private static bool At(string text, int index, string field) =>
        index + field.Length <= text.Length && string.Compare(text, index, field, 0, field.Length, StringComparison.OrdinalIgnoreCase) == 0;
}

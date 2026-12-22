using Stanley.ProjectModel.Issues;

namespace Stanley.Editing;

/// <summary>Which way a stretch of text is stressed.</summary>
public enum EmphasisKind
{
    Bold,
    Italic
}

/// <summary>
/// Editing the stressed stretches of a bubble's or a free text's words
/// (<see cref="EmphasisSpan"/>, docs/inline-text-editing.md §6): stressing a selection,
/// asking whether one is, and keeping the stress on the same words while the text around
/// them is typed into. Pure functions over the spans; the result is always as it's stored
/// (<see cref="EmphasisSpans.Normalize"/>), null when nothing is stressed.
/// </summary>
public static class EmphasisEditing
{
    /// <summary>
    /// True when every character of [<paramref name="start"/>, <paramref name="start"/> +
    /// <paramref name="length"/>) is bold (or italic), counting the whole text's own setting
    /// (<paramref name="whole"/>) where no span says. An empty stretch never is.
    /// </summary>
    public static bool IsAll(IReadOnlyList<EmphasisSpan>? spans, int textLength, int start, int length, EmphasisKind kind, bool whole)
    {
        var (from, to) = Range(textLength, start, length);
        if (to <= from)
            return false;
        var (bold, italic) = EmphasisSpans.Expand(spans, textLength);
        var values = kind == EmphasisKind.Bold ? bold : italic;
        for (var i = from; i < to; i++)
        {
            if (!(values[i] ?? whole))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Makes the stretch bold (or italic) or takes that off it, leaving its other trait and the
    /// rest of the text alone. Where that's what the whole text is anyway
    /// (<paramref name="whole"/>) nothing is stored for it, so stressing a word and taking it
    /// back leaves no trace.
    /// </summary>
    public static IReadOnlyList<EmphasisSpan>? Set(IReadOnlyList<EmphasisSpan>? spans, int textLength, int start, int length, EmphasisKind kind, bool value, bool whole)
    {
        var (from, to) = Range(textLength, start, length);
        var (bold, italic) = EmphasisSpans.Expand(spans, textLength);
        var values = kind == EmphasisKind.Bold ? bold : italic;
        for (var i = from; i < to; i++)
            values[i] = value == whole ? null : value;
        return EmphasisSpans.Collapse(bold, italic);
    }

    /// <summary>
    /// The spans once <paramref name="before"/> has been edited into <paramref name="after"/>:
    /// what the two share at the start and the end keeps its stress, and what was typed (or
    /// pasted) in between takes on the stress of what it replaced, or of the character it
    /// follows - so typing inside or at the end of a stressed word carries on stressed, as in
    /// any word processor.
    /// </summary>
    public static IReadOnlyList<EmphasisSpan>? AfterEdit(IReadOnlyList<EmphasisSpan>? spans, string before, string after)
    {
        if (spans is null || spans.Count == 0)
            return null;
        if (before == after)
            return EmphasisSpans.Normalize(spans, after.Length);

        var prefix = 0;
        var shortest = Math.Min(before.Length, after.Length);
        while (prefix < shortest && before[prefix] == after[prefix])
            prefix++;
        var suffix = 0;
        while (suffix < shortest - prefix && before[^(suffix + 1)] == after[^(suffix + 1)])
            suffix++;

        var (bold, italic) = EmphasisSpans.Expand(spans, before.Length);
        var removed = before.Length - prefix - suffix;
        // What the new characters are lettered like: the first one they replaced, else the one
        // before them - unless that's the end of the line above.
        var like = removed > 0 ? prefix
            : prefix > 0 && before[prefix - 1] != '\n' ? prefix - 1
            : prefix < before.Length ? prefix
            : -1;

        var newBold = new bool?[after.Length];
        var newItalic = new bool?[after.Length];
        for (var i = 0; i < after.Length; i++)
        {
            var from = i < prefix ? i
                : i >= after.Length - suffix ? before.Length - (after.Length - i)
                : like;
            if (from < 0)
                continue;
            newBold[i] = bold[from];
            newItalic[i] = italic[from];
        }
        return EmphasisSpans.Collapse(newBold, newItalic);
    }

    private static (int From, int To) Range(int textLength, int start, int length)
    {
        var from = Math.Clamp(start, 0, Math.Max(textLength, 0));
        var to = (int)Math.Clamp((long)start + length, from, Math.Max(textLength, 0));
        return (from, to);
    }
}

using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Editing.Tests;

/// <summary>Stressing part of a bubble's or a text's words, and keeping the stress on those words while the text is edited.</summary>
public class EmphasisEditingTests
{
    //                            0123456789
    private const string Words = "I said no!";

    [Fact]
    public void Stressing_a_word_stores_one_span_for_it()
    {
        var spans = EmphasisEditing.Set(null, Words.Length, 7, 2, EmphasisKind.Bold, true, whole: false);
        spans = EmphasisEditing.Set(spans, Words.Length, 7, 2, EmphasisKind.Italic, true, whole: false);

        Assert.Equal([new EmphasisSpan(7, 2, Bold: true, Italic: true)], spans);
    }

    [Fact]
    public void Taking_the_stress_back_off_leaves_no_trace()
    {
        var spans = EmphasisEditing.Set(null, Words.Length, 7, 2, EmphasisKind.Bold, true, whole: false);

        Assert.Null(EmphasisEditing.Set(spans, Words.Length, 7, 2, EmphasisKind.Bold, false, whole: false));
    }

    [Fact]
    public void Bold_on_a_word_of_a_bold_bubble_is_nothing_new_and_plain_is_stored()
    {
        Assert.Null(EmphasisEditing.Set(null, Words.Length, 7, 2, EmphasisKind.Bold, true, whole: true));
        Assert.Equal([new EmphasisSpan(7, 2, Bold: false)], EmphasisEditing.Set(null, Words.Length, 7, 2, EmphasisKind.Bold, false, whole: true));
    }

    [Fact]
    public void Changing_one_trait_leaves_the_other_alone()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(2, 7, Bold: true, Italic: true)];

        var result = EmphasisEditing.Set(spans, Words.Length, 7, 2, EmphasisKind.Bold, false, whole: false);

        Assert.Equal([new EmphasisSpan(2, 5, Bold: true, Italic: true), new EmphasisSpan(7, 2, Italic: true)], result);
    }

    [Fact]
    public void A_selection_is_bold_only_when_all_of_it_is()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.True(EmphasisEditing.IsAll(spans, Words.Length, 7, 2, EmphasisKind.Bold, whole: false));
        Assert.False(EmphasisEditing.IsAll(spans, Words.Length, 6, 3, EmphasisKind.Bold, whole: false));
        Assert.False(EmphasisEditing.IsAll(spans, Words.Length, 7, 2, EmphasisKind.Italic, whole: false));
        Assert.False(EmphasisEditing.IsAll(spans, Words.Length, 7, 0, EmphasisKind.Bold, whole: false));
        // In a bold bubble everything is, but for a stretch told otherwise.
        Assert.True(EmphasisEditing.IsAll(null, Words.Length, 0, Words.Length, EmphasisKind.Bold, whole: true));
        Assert.False(EmphasisEditing.IsAll([new EmphasisSpan(2, 1, Bold: false)], Words.Length, 0, Words.Length, EmphasisKind.Bold, whole: true));
    }

    [Fact]
    public void Typing_before_a_stressed_word_moves_its_stress_along()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.Equal([new EmphasisSpan(13, 2, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "Well, I said no!"));
    }

    [Fact]
    public void Typing_inside_or_at_the_end_of_a_stressed_word_carries_on_stressed()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.Equal([new EmphasisSpan(7, 3, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I said nuo!"));
        Assert.Equal([new EmphasisSpan(7, 4, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I said nope!"));
    }

    [Fact]
    public void Typing_after_plain_words_stays_plain()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.Equal([new EmphasisSpan(7, 2, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I said no! Never."));
        Assert.Equal([new EmphasisSpan(12, 2, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I just said no!"));
    }

    [Fact]
    public void A_new_line_after_a_stressed_last_word_starts_plain_only_once_past_the_break()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(0, 2, Bold: true)];

        // The break itself follows the bold word; what's typed on the new line doesn't inherit across it.
        var broken = EmphasisEditing.AfterEdit(spans, "NO", "NO\n");
        Assert.Equal([new EmphasisSpan(0, 3, Bold: true)], broken);
        Assert.Equal([new EmphasisSpan(0, 3, Bold: true)], EmphasisEditing.AfterEdit(broken, "NO\n", "NO\nyes"));
    }

    [Fact]
    public void Deleting_a_stressed_word_deletes_its_stress()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.Null(EmphasisEditing.AfterEdit(spans, Words, "I said !"));
        Assert.Null(EmphasisEditing.AfterEdit(spans, Words, ""));
    }

    [Fact]
    public void Typing_over_a_selection_takes_on_what_it_replaced()
    {
        IReadOnlyList<EmphasisSpan> spans = [new(7, 2, Bold: true)];

        Assert.Equal([new EmphasisSpan(7, 5, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I said never!"));
        Assert.Equal([new EmphasisSpan(8, 2, Bold: true)], EmphasisEditing.AfterEdit(spans, Words, "I heard no!"));
    }

    [Fact]
    public void Setting_a_bubbles_words_keeps_its_stress_on_the_same_words()
    {
        var bubble = new Bubble(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 40, 20)).Anchors), BubbleStylePreset.Speech, [], Words)
        {
            Emphasis = [new EmphasisSpan(7, 2, Bold: true)]
        };

        var edited = BubbleEditing.SetText(bubble, "Well, " + Words);
        Assert.Equal([new EmphasisSpan(13, 2, Bold: true)], edited.Value.Emphasis);

        var given = BubbleEditing.SetText(bubble, "no", [new EmphasisSpan(0, 50, Italic: true)]);
        Assert.Equal([new EmphasisSpan(0, 2, Italic: true)], given.Value.Emphasis);

        Assert.Null(BubbleEditing.SetText(bubble, "Something else entirely", null).Value.Emphasis);
    }

    [Fact]
    public void Setting_a_free_texts_words_keeps_its_stress_on_the_same_words()
    {
        var text = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 40, 10), Words, new TextStyle(10, null))
        {
            Emphasis = [new EmphasisSpan(7, 2, Italic: true)]
        };

        Assert.Equal([new EmphasisSpan(7, 2, Italic: true)], TextEditing.SetText(text, Words + "!!").Value.Emphasis);
        Assert.Equal([new EmphasisSpan(0, 1, Bold: true)], TextEditing.SetText(text, "x", [new EmphasisSpan(0, 9, Bold: true)]).Value.Emphasis);
    }

    [Fact]
    public void A_copy_of_a_bubble_keeps_its_stress()
    {
        var bubble = new Bubble(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 40, 20)).Anchors), BubbleStylePreset.Speech, [], Words)
        {
            Emphasis = [new EmphasisSpan(7, 2, Bold: true, Italic: true)]
        };

        var copy = LetteringFont.Of(bubble).ApplyTo(bubble with { Id = BubbleId.New() });

        Assert.Equal(bubble.Emphasis, copy.Emphasis);
    }
}

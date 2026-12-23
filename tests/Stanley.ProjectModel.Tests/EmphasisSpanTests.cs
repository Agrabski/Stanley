using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;
using Xunit;

namespace Stanley.ProjectModel.Tests;

/// <summary>A stressed word in a bubble or a free text: how it's written to a comic's files, and that a comic without one is written as it always was.</summary>
public class EmphasisSpanTests
{
    private static Bubble Bubble(string text) =>
        new(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 40, 20)).Anchors), BubbleStylePreset.Speech, [], text);

    private static TextElement Text(string text) =>
        new(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 40, 10), text, new TextStyle(10, ColorValue.Parse("#000000")));

    [Fact]
    public void A_bubble_with_nothing_stressed_says_nothing_about_emphasis_in_its_file()
    {
        Assert.DoesNotContain("emphasis", ProjectJson.Serialize(Bubble("I said *no*!")), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("emphasis", ProjectJson.Serialize<PanelElement>(Text("2 * 3 = 6")), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_file_from_before_emphasis_reads_as_nothing_stressed_and_writes_back_the_same()
    {
        var json = ProjectJson.Serialize(Bubble("Asterisks *stay* as typed"));
        var read = ProjectJson.Deserialize<Bubble>(json);

        Assert.Null(read.Emphasis);
        Assert.Equal("Asterisks *stay* as typed", read.Text);
        Assert.Equal(json, ProjectJson.Serialize(read));
    }

    [Fact]
    public void A_stressed_word_is_one_short_line_in_the_file()
    {
        var bubble = Bubble("I said no!") with { Emphasis = [new EmphasisSpan(7, 2, Bold: true, Italic: true)] };

        var json = ProjectJson.Serialize(bubble);

        Assert.Contains("\"7,2 bold italic\"", json);
        Assert.Contains("\"text\": \"I said no!\"", json);
        var read = ProjectJson.Deserialize<Bubble>(json);
        Assert.Equal(bubble.Emphasis, read.Emphasis);
    }

    [Fact]
    public void A_free_texts_emphasis_round_trips()
    {
        PanelElement text = Text("quiet LOUD quiet") with { Emphasis = [new EmphasisSpan(6, 4, Bold: true), new EmphasisSpan(11, 5, Italic: false)] };

        var read = Assert.IsType<TextElement>(ProjectJson.Deserialize<PanelElement>(ProjectJson.Serialize(text)));

        Assert.Equal([new EmphasisSpan(6, 4, Bold: true), new EmphasisSpan(11, 5, Italic: false)], read.Emphasis);
    }

    [Theory]
    [InlineData("7,2 bold italic", 7, 2, true, true)]
    [InlineData("0,5 bold", 0, 5, true, null)]
    [InlineData("3,1 italic", 3, 1, null, true)]
    [InlineData("3,1 regular upright", 3, 1, false, false)]
    [InlineData("  3,1   ITALIC  ", 3, 1, null, true)]
    public void A_span_reads_back_what_it_writes(string written, int start, int length, bool? bold, bool? italic)
    {
        Assert.True(EmphasisSpan.TryParse(written, out var span));
        Assert.Equal(new EmphasisSpan(start, length, bold, italic), span);
        Assert.True(EmphasisSpan.TryParse(span.ToString(), out var again));
        Assert.Equal(span, again);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bold")]
    [InlineData("7 bold")]
    [InlineData("-1,2 bold")]
    [InlineData("7,2 heavy")]
    public void What_isnt_a_span_isnt_read_as_one(string written)
    {
        Assert.False(EmphasisSpan.TryParse(written, out _));
        Assert.ThrowsAny<System.Text.Json.JsonException>(() => ProjectJson.Deserialize<EmphasisSpan>($"\"{written}\""));
    }

    [Fact]
    public void Spans_are_tidied_into_the_fewest_that_say_the_same()
    {
        // Overlapping, out of order, one running off the end, one saying nothing.
        IReadOnlyList<EmphasisSpan> messy =
        [
            new(8, 100, Italic: true),
            new(0, 3, Bold: true),
            new(3, 2, Bold: true),
            new(6, 1),
            new(-4, 5, Italic: true),
        ];

        var tidy = EmphasisSpans.Normalize(messy, 10);

        Assert.Equal([new EmphasisSpan(0, 1, Bold: true, Italic: true), new EmphasisSpan(1, 4, Bold: true), new EmphasisSpan(8, 2, Italic: true)], tidy);
    }

    [Fact]
    public void Spans_that_say_nothing_tidy_away_to_none()
    {
        Assert.Null(EmphasisSpans.Normalize([], 10));
        Assert.Null(EmphasisSpans.Normalize([new EmphasisSpan(2, 3)], 10));
        Assert.Null(EmphasisSpans.Normalize([new EmphasisSpan(20, 3, Bold: true)], 10));
        Assert.True(EmphasisSpans.Same(null, [new EmphasisSpan(20, 3, Bold: true)], 10));
        Assert.False(EmphasisSpans.Same(null, [new EmphasisSpan(2, 3, Bold: true)], 10));
    }

    [Fact]
    public void A_later_span_wins_where_two_overlap_and_can_take_bold_off_again()
    {
        var tidy = EmphasisSpans.Normalize([new EmphasisSpan(0, 6, Bold: true), new EmphasisSpan(2, 2, Bold: false)], 6);

        Assert.Equal([new EmphasisSpan(0, 2, Bold: true), new EmphasisSpan(2, 2, Bold: false), new EmphasisSpan(4, 2, Bold: true)], tidy);
    }

    [Fact]
    public void Filling_in_a_field_keeps_the_stress_on_the_same_words()
    {
        var fields = new TextFields("Stanley", "12");
        //                      0123456789012345678
        var bubble = Bubble("{title} issue {issue} out NOW") with
        {
            Emphasis = [new EmphasisSpan(14, 7, Bold: true), new EmphasisSpan(26, 3, Italic: true)]
        };

        var filled = fields.Fill(bubble);

        Assert.Equal("Stanley issue 12 out NOW", filled.Text);
        Assert.Equal([new EmphasisSpan(14, 2, Bold: true), new EmphasisSpan(21, 3, Italic: true)], filled.Emphasis);
    }

    [Fact]
    public void Filling_in_fields_leaves_a_text_with_nothing_stressed_alone()
    {
        var filled = new TextFields("Stanley", "12").Fill(Text("#{issue}"));

        Assert.Equal("#12", filled.Text);
        Assert.Null(filled.Emphasis);
    }
}

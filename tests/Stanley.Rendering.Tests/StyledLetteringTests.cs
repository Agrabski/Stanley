using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>A stressed word inside a bubble's or a free text's words: wrapped, measured and drawn in its own face among the plain ones.</summary>
public class StyledLetteringTests
{
    private const float Size = 4f;
    //                            0123456789
    private const string Words = "I said no! Not now, not ever, not for anything";
    private static readonly IReadOnlyList<EmphasisSpan> NoStressed = [new(7, 2, Bold: true, Italic: true)];

    private static Bubble MakeBubble(string text, Rect2D? bounds = null, TextAlign? align = null) =>
        new(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(bounds ?? new Rect2D(0, 0, 200, 60)).Anchors), BubbleStylePreset.Speech, [], text, FontSizePt: 20, Align: align);

    private static TextElement MakeText(string text, Rect2D? bounds = null, TextAlign align = TextAlign.Left) =>
        new(ElementId.New(), ElementLayer.Foreground, bounds ?? new Rect2D(0, 0, 200, 30), text, new TextStyle(20, ColorValue.Parse("#000000"), Align: align));

    private static SKBitmap Render(Action<SKCanvas> draw, int width = 420, int height = 140)
    {
        var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        canvas.Scale(2);
        draw(canvas);
        return bitmap;
    }

    private static bool Same(SKBitmap a, SKBitmap b, int fromX = 0, int toX = int.MaxValue)
    {
        for (var y = 0; y < a.Height; y++)
            for (var x = fromX; x < Math.Min(a.Width, toX); x++)
                if (a.GetPixel(x, y) != b.GetPixel(x, y))
                    return false;
        return true;
    }

    private static int Ink(SKBitmap bitmap)
    {
        var count = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Red < 128)
                    count++;
        return count;
    }

    [Fact]
    public void Text_with_nothing_stressed_isnt_styled_lettering_at_all()
    {
        Assert.Null(StyledLettering.For(Words, null, Size, false, false, null));
        Assert.Null(StyledLettering.For(Words, [], Size, false, false, null));
        Assert.Null(StyledLettering.For("", NoStressed, Size, false, false, null));
        // Bold on a word of a bold text, or on nothing but a space, changes nothing to draw.
        Assert.Null(StyledLettering.For(Words, [new EmphasisSpan(7, 2, Bold: true)], Size, bold: true, italic: false, null));
        Assert.Null(StyledLettering.For(Words, [new EmphasisSpan(6, 1, Bold: true)], Size, false, false, null));
        Assert.Null(StyledLettering.For(Words, [new EmphasisSpan(500, 3, Bold: true)], Size, false, false, null));
    }

    [Fact]
    public void A_line_is_split_into_runs_where_the_face_changes()
    {
        using var styled = StyledLettering.For("I said no!", NoStressed, Size, false, false, null)!;
        using var paint = new SKPaint();

        var line = Assert.Single(styled.Wrap(paint, 1000));

        Assert.Equal(
            [new StyledLettering.Run("I said ", false, false), new StyledLettering.Run("no", true, true), new StyledLettering.Run("!", false, false)],
            line.Runs);
        Assert.Equal("I said no!", line.Text);
    }

    [Fact]
    public void A_lines_width_is_its_runs_each_in_their_own_face()
    {
        using var styled = StyledLettering.For("I said no!", NoStressed, Size, false, false, null)!;
        using var paint = new SKPaint();
        using var plain = Lettering.Font(Size);
        using var stressed = Lettering.Font(Size, bold: true, italic: true);
        using var plainMeasure = new Lettering.Measurer(plain);
        using var stressedMeasure = new Lettering.Measurer(stressed);

        var line = Assert.Single(styled.Wrap(paint, 1000));

        var expected = plainMeasure.Width("I said ", paint) + stressedMeasure.Width("no", paint) + plainMeasure.Width("!", paint);
        Assert.Equal(expected, line.Width, 3);
    }

    [Fact]
    public void Wrapping_keeps_plain_letterings_paragraphs_and_counts_a_run_of_spaces_as_one()
    {
        const string text = "no  way \n\nnot   now\n";
        using var styled = StyledLettering.For(text, [new EmphasisSpan(0, 2, Bold: true)], Size, false, false, null)!;
        using var paint = new SKPaint();
        using var font = Lettering.Font(Size);

        var lines = styled.Wrap(paint, 1000).Select(l => l.Text).ToList();

        Assert.Equal(["no way", "", "not now", ""], lines);
        Assert.Equal(Lettering.Wrap(text, font, paint, 1000), lines);
    }

    [Fact]
    public void No_wrapped_line_is_wider_than_asked_but_a_single_long_word()
    {
        using var styled = StyledLettering.For(Words, NoStressed, Size, false, false, null)!;
        using var paint = new SKPaint();

        var lines = styled.Wrap(paint, 40);

        Assert.True(lines.Count > 1);
        Assert.All(lines, line => Assert.True(line.Width <= 40));
        Assert.Equal(Words, string.Join(" ", lines.Select(l => l.Text)));
    }

    [Fact]
    public void A_stressed_word_is_drawn_differently_and_only_it_and_what_follows_on_its_line_moves()
    {
        var plain = MakeBubble("AAAA no BBBB", align: TextAlign.Left);
        var stressed = plain with { Emphasis = [new EmphasisSpan(5, 2, Bold: true)] };
        using var paint = new SKPaint();
        using var font = Lettering.Font((float)FontPoints.ToMm(20));
        // Where "no" starts on the canvas: the text area's left plus the words before it (x2, the test's scale).
        var left = (float)BubbleTextRenderer.TextArea(plain).Left;
        var before = (int)Math.Floor((left + font.MeasureText("AAAA", paint)) * 2);

        using var a = Render(c => BubbleTextRenderer.Draw(c, plain));
        using var b = Render(c => BubbleTextRenderer.Draw(c, stressed));

        Assert.True(Same(a, b, toX: before), "the words before the stressed one should be drawn exactly as before");
        Assert.False(Same(a, b), "the stressed word should look different");
        Assert.True(Ink(b) > Ink(a), "bold lays down more ink");
    }

    [Fact]
    public void A_span_that_only_repeats_what_the_whole_bubble_is_draws_exactly_the_same()
    {
        var bold = MakeBubble(Words) with { Bold = true };

        using var a = Render(c => BubbleTextRenderer.Draw(c, bold));
        using var b = Render(c => BubbleTextRenderer.Draw(c, bold with { Emphasis = [new EmphasisSpan(7, 2, Bold: true)] }));

        Assert.True(Same(a, b));
    }

    [Fact]
    public void A_plain_word_in_a_bold_bubble_is_drawn_plain()
    {
        var bold = MakeBubble("AAAA no BBBB") with { Bold = true };

        using var a = Render(c => BubbleTextRenderer.Draw(c, bold));
        using var b = Render(c => BubbleTextRenderer.Draw(c, bold with { Emphasis = [new EmphasisSpan(5, 2, Bold: false)] }));

        Assert.True(Ink(b) < Ink(a), "taking bold off a word lays down less ink");
    }

    [Theory]
    [InlineData(TextAlign.Left)]
    [InlineData(TextAlign.Center)]
    [InlineData(TextAlign.Right)]
    public void Stressed_lines_line_up_the_way_plain_ones_do(TextAlign align)
    {
        // Every letter stressed the same way is the whole bubble that way: both must land in the same place.
        var whole = MakeBubble("no\nnot ever", align: align) with { Italic = true };
        // One plain space keeps it mixed, so it goes the styled way.
        var spans = MakeBubble("no\nnot ever", align: align) with { Emphasis = [new EmphasisSpan(0, 2, Italic: true), new EmphasisSpan(3, 3, Italic: true), new EmphasisSpan(7, 4, Italic: true)] };
        Assert.NotNull(StyledLettering.For(spans.Text, spans.Emphasis, Size, false, false, null));

        using var a = Render(c => BubbleTextRenderer.Draw(c, whole));
        using var b = Render(c => BubbleTextRenderer.Draw(c, spans));

        var (aLeft, aRight) = InkColumns(a);
        var (bLeft, bRight) = InkColumns(b);
        Assert.InRange(bLeft, aLeft - 1, aLeft + 1);
        Assert.InRange(bRight, aRight - 1, aRight + 1);
    }

    private static (int Left, int Right) InkColumns(SKBitmap bitmap)
    {
        var (left, right) = (int.MaxValue, -1);
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Red < 128)
                    (left, right) = (Math.Min(left, x), Math.Max(right, x));
        return (left, right);
    }

    [Fact]
    public void A_bubble_grows_enough_for_its_stressed_words()
    {
        var text = string.Join(" ", Enumerable.Repeat("word", 30));
        var plain = MakeBubble(text, new Rect2D(0, 0, 40, 20));
        var stressed = plain with { Emphasis = [new EmphasisSpan(0, text.Length, Bold: true)] };
        var wholeBold = plain with { Bold = true };

        var scale = BubbleTextRenderer.NeededScale(stressed);

        Assert.True(scale > 1f);
        // Every word bold is as wide as a bold bubble (but for the plain route's own measuring), and wider than a plain one.
        Assert.Equal(BubbleTextRenderer.NeededScale(wholeBold), BubbleTextRenderer.NeededScale(plain with { Emphasis = [new EmphasisSpan(0, 4, Bold: true)], Bold = true }));
        Assert.True(scale >= BubbleTextRenderer.NeededScale(plain));

        // Grown by that much, nothing spills: no line wider or more lines than the text area holds.
        var area = BubbleTextRenderer.TextArea(plain);
        using var lettering = StyledLettering.For(text, stressed.Emphasis, (float)FontPoints.ToMm(20), false, false, null)!;
        using var paint = new SKPaint();
        var lines = lettering.Wrap(paint, (float)area.Width * scale);
        Assert.All(lines, l => Assert.True(l.Width <= area.Width * scale));
        Assert.True(lettering.Spacing * lines.Count <= area.Height * scale);
    }

    [Fact]
    public void A_free_text_is_measured_with_its_stressed_words()
    {
        var plain = MakeText("AAAA no BBBB");
        var stressed = plain with { Emphasis = [new EmphasisSpan(0, 4, Bold: true), new EmphasisSpan(8, 4, Bold: true)] };
        using var paint = new SKPaint();
        using var regular = new Lettering.Measurer(Lettering.Font((float)plain.Style.FontSizeMm));
        using var bold = new Lettering.Measurer(Lettering.Font((float)plain.Style.FontSizeMm, bold: true));
        var expected = bold.Width("AAAA", paint) + regular.Width(" no ", paint) + bold.Width("BBBB", paint);

        var (width, height) = ElementRenderer.NeededSize(stressed, 1000);

        Assert.Equal(expected, width, expected * 0.01);
        Assert.Equal(ElementRenderer.NeededSize(plain, 1000).Height, height, 3);
        Assert.Equal(ElementRenderer.NeededHeight(plain), ElementRenderer.NeededHeight(stressed), 3);
        // Narrow enough to wrap: the stressed text needs at least as many lines as its runs make it.
        var narrow = stressed with { Bounds = new Rect2D(0, 0, 30, 10) };
        Assert.True(ElementRenderer.NeededHeight(narrow) > ElementRenderer.NeededHeight(stressed));
    }

    [Fact]
    public void A_free_text_draws_its_stressed_word_outline_and_all()
    {
        var plain = MakeText("AAAA no BBBB") with { Style = new TextStyle(20, ColorValue.Parse("#000000"), Align: TextAlign.Left, Outline: ColorValue.Parse("#000000")) };
        var stressed = plain with { Emphasis = [new EmphasisSpan(5, 2, Italic: true)] };

        using var a = Render(c => ElementRenderer.DrawText(c, plain));
        using var b = Render(c => ElementRenderer.DrawText(c, stressed));

        Assert.False(Same(a, b));
        Assert.True(Ink(b) > 0);
    }

    [Fact]
    public void A_free_text_too_tall_for_its_box_still_shrinks_to_fit_with_a_stressed_word_in_it()
    {
        var text = MakeText("no\nnot\never\nnot\nnow", new Rect2D(0, 0, 200, 12)) with { Emphasis = [new EmphasisSpan(0, 2, Bold: true)] };

        using var bitmap = Render(c => ElementRenderer.DrawText(c, text), height: 200);

        // Five lines at full size would run to ~45mm; shrunk to a third they stay within ~15mm (x2 scale).
        var lowest = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).Red < 128)
                    lowest = y;
        Assert.InRange(lowest, 1, 2 * 20);
    }
}

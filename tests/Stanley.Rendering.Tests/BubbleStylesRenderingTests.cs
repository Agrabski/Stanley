using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>The newer bubble styles' tails, a bubble's fill, joined bubbles and bent lettering as they're drawn (docs/bubble-styles.md).</summary>
public class BubbleStylesRenderingTests
{
    private static Bubble Bubble(BubbleStylePreset style, Rect2D bounds, params BubbleTail[] tails) =>
        new(BubbleId.New(), BubbleStylePresets.GenerateShape(style, bounds), style, tails, "");

    private static BubbleTail TailTo(Bubble bubble, Point2D target, double bend = 0)
    {
        var box = AnchorRing.BoundingBox(bubble.Shape.Anchors);
        var t = AnchorRing.TowardsT(bubble.Shape.Anchors, new Point2D(box.MidX, box.MidY), target);
        return new BubbleTail(t, target, BubbleStylePresets.TailKindFor(bubble.Style)) { Bend = bend };
    }

    /// <summary>How many separate outlines a path has - one for a bubble with its tails properly unioned on, no islands and no holes.</summary>
    private static int Contours(SKPath path)
    {
        using var measure = new SKPathMeasure(path, false);
        var count = 0;
        do
        {
            if (measure.Length > 0)
                count++;
        } while (measure.NextContour());
        return count;
    }

    [Theory]
    [InlineData(BubbleStylePreset.Radio, 0)]
    [InlineData(BubbleStylePreset.Radio, 0.3)]
    [InlineData(BubbleStylePreset.Caption, 0)]
    [InlineData(BubbleStylePreset.Caption, -0.3)]
    [InlineData(BubbleStylePreset.Burst, 0)]
    [InlineData(BubbleStylePreset.Wobbly, 0)]
    [InlineData(BubbleStylePreset.Wobbly, 0.4)]
    public void A_tail_in_any_direction_is_one_outline_with_its_bubble_and_reaches_its_target(BubbleStylePreset style, double bend)
    {
        var bounds = new Rect2D(100, 100, 42, 26);
        for (var k = 0; k < 16; k++)
        {
            var angle = k * Math.PI / 8 + 0.05;
            var target = new Point2D(bounds.MidX + Math.Cos(angle) * 60, bounds.MidY + Math.Sin(angle) * 60);
            var bubble = Bubble(style, bounds);
            bubble = bubble with { Tails = [TailTo(bubble, target, bend)] };

            using var path = BubbleRenderer.BuildRenderPath(bubble, PageRenderer.TailBaseHalfWidthMm);

            Assert.True(Contours(path) == 1, $"{style} tail towards {k}/16 of a turn: {Contours(path)} outlines");
            Assert.True(path.Contains((float)bounds.MidX, (float)bounds.MidY));
            // The tip itself is a corner of the outline; a hair back along the tail is inside it.
            var from = AnchorRing.PointAt(bubble.Shape.Anchors, bubble.Tails[0].AttachmentT);
            var nearTip = bubble.Tails[0].PointOn(from, 0.97);
            Assert.True(path.Contains((float)nearTip.X, (float)nearTip.Y), $"{style} tail towards {k}/16 of a turn doesn't reach its target");
        }
    }

    [Fact]
    public void A_lightning_tail_steps_sideways_where_a_plain_one_runs_straight()
    {
        var bounds = new Rect2D(100, 100, 42, 26);
        var target = new Point2D(121, 180);
        var radio = Bubble(BubbleStylePreset.Radio, bounds);
        radio = radio with { Tails = [TailTo(radio, target)] };
        var caption = Bubble(BubbleStylePreset.Caption, bounds);
        caption = caption with { Tails = [TailTo(caption, target)] };

        using var bolt = TailPath.Generate(radio.Tails[0], radio.Shape, PageRenderer.TailBaseHalfWidthMm);
        using var plain = TailPath.Generate(caption.Tails[0], caption.Shape, PageRenderer.TailBaseHalfWidthMm);

        // Below the bubble, the bolt is wider than the plain tail's base ever is: its two strokes step out past it.
        using var below = Box(new SKRect(0, 130, 300, 300));
        using var boltBelow = bolt.Op(below, SKPathOp.Intersect);
        using var plainBelow = plain.Op(below, SKPathOp.Intersect);
        Assert.True(boltBelow.TightBounds.Width > plainBelow.TightBounds.Width * 1.15);
        Assert.True(bolt.PointCount > plain.PointCount);
    }

    [Fact]
    public void A_caption_tail_is_as_wide_on_a_long_side_as_on_a_short_one()
    {
        var bubble = Bubble(BubbleStylePreset.Caption, new Rect2D(100, 100, 90, 12));
        var down = TailTo(bubble, new Point2D(145, 160));
        var right = TailTo(bubble, new Point2D(260, 106));

        using var downPath = TailPath.Generate(down, bubble.Shape, PageRenderer.TailBaseHalfWidthMm);
        using var rightPath = TailPath.Generate(right, bubble.Shape, PageRenderer.TailBaseHalfWidthMm);
        using var outside = Box(new SKRect(0, 112.5f, 400, 400));
        using var downOutside = downPath.Op(outside, SKPathOp.Intersect);
        using var rightOf = Box(new SKRect(190.5f, 0, 400, 400));
        using var rightOutside = rightPath.Op(rightOf, SKPathOp.Intersect);

        // A fraction of the outline would make the long side's base seven times the short side's.
        Assert.InRange(downOutside.TightBounds.Width, 4, 9);
        Assert.InRange(rightOutside.TightBounds.Height, 4, 9);
    }

    [Fact]
    public void The_first_four_styles_tails_are_drawn_as_they_always_were()
    {
        // An oval's tail stands on the outline; the newer styles' tails reach in to the bubble's middle.
        foreach (var style in new[] { BubbleStylePreset.Speech, BubbleStylePreset.Whisper, BubbleStylePreset.Shout })
        {
            var bubble = Bubble(style, new Rect2D(100, 100, 42, 26));
            var tail = TailTo(bubble, new Point2D(110, 170));

            using var path = TailPath.Generate(tail, bubble.Shape, PageRenderer.TailBaseHalfWidthMm);

            Assert.False(path.Contains(121, 113), $"{style}'s tail has changed");
        }
        var caption = Bubble(BubbleStylePreset.Caption, new Rect2D(100, 100, 42, 26));
        using var profiled = TailPath.Generate(TailTo(caption, new Point2D(110, 170)), caption.Shape, PageRenderer.TailBaseHalfWidthMm);
        Assert.True(profiled.Contains(121, 114));
    }

    [Fact]
    public void Joined_bubbles_are_one_outline_with_a_neck_between_them()
    {
        var a = Bubble(BubbleStylePreset.Speech, new Rect2D(20, 20, 40, 24));
        var b = Bubble(BubbleStylePreset.Speech, new Rect2D(90, 70, 40, 24)) with { JoinedTo = a.Id };
        Bubble[] bubbles = [a, b];

        using var path = BubbleRenderer.BuildJoinedPath(bubbles, [0, 1], PageRenderer.TailBaseHalfWidthMm);

        Assert.Equal(1, Contours(path));
        Assert.True(path.Contains(40, 32)); // in the first
        Assert.True(path.Contains(110, 82)); // in the second
        Assert.True(path.Contains(75, 57)); // and in the neck, half way between their middles
        Assert.False(path.Contains(75, 40)); // which is narrow
        Assert.False(path.Contains(75, 74));
    }

    [Fact]
    public void A_joined_run_is_drawn_once_with_no_line_across_its_neck()
    {
        var a = Bubble(BubbleStylePreset.Speech, new Rect2D(20, 20, 40, 24));
        var b = Bubble(BubbleStylePreset.Speech, new Rect2D(90, 70, 40, 24)) with { JoinedTo = a.Id };
        Bubble[] bubbles = [a, b];
        using var bitmap = new SKBitmap(150, 110);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Red);

        BubbleRenderer.DrawInPanel(canvas, bubbles, 0, SKColors.Black, 1f, 4f, PageRenderer.TailBaseHalfWidthMm);
        using var afterFirst = bitmap.Copy();
        BubbleRenderer.DrawInPanel(canvas, bubbles, 1, SKColors.Black, 1f, 4f, PageRenderer.TailBaseHalfWidthMm);

        // The whole run came with its first bubble; the second's turn adds nothing.
        Assert.Equal(afterFirst.Bytes, bitmap.Bytes);
        Assert.Equal(SKColors.White, bitmap.GetPixel(110, 82));
        // Walking down the neck from one middle to the other never crosses ink.
        for (var i = 0; i <= 20; i++)
        {
            var (x, y) = (40 + 70 * i / 20, 32 + 50 * i / 20);
            Assert.True(bitmap.GetPixel(x, y) == SKColors.White, $"a line crosses the neck at {x},{y}");
        }
    }

    [Fact]
    public void A_caption_is_pale_yellow_unless_it_has_a_fill_of_its_own_and_other_bubbles_are_white()
    {
        var caption = Bubble(BubbleStylePreset.Caption, new Rect2D(10, 10, 60, 20));
        var blue = ColorValue.FromHex("#0000ff");
        SKColor Middle(Bubble bubble)
        {
            using var bitmap = new SKBitmap(80, 40);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Red);
            BubbleRenderer.DrawInPanel(canvas, [bubble], 0, SKColors.Black, 1f, 4f);
            return bitmap.GetPixel(40, 20);
        }

        Assert.Equal(new SKColor(0xff, 0xf4, 0xc2), Middle(caption));
        Assert.Equal(new SKColor(0, 0, 255), Middle(caption with { Fill = blue }));
        Assert.Equal(SKColors.White, Middle(Bubble(BubbleStylePreset.Radio, new Rect2D(10, 10, 60, 20))));
    }

    [Fact]
    public void A_captions_words_get_nearly_the_whole_box()
    {
        var bounds = new Rect2D(10, 10, 60, 20);

        var caption = BubbleTextRenderer.TextArea(Bubble(BubbleStylePreset.Caption, bounds));
        var speech = BubbleTextRenderer.TextArea(Bubble(BubbleStylePreset.Speech, bounds));

        Assert.True(caption.Width > 50);
        Assert.True(caption.Width > speech.Width * 1.3);
        // So the same words need a smaller box than an oval would.
        var words = "Meanwhile, back at the laboratory";
        var small = new Rect2D(10, 10, 30, 10);
        Assert.True(BubbleTextRenderer.NeededScale(Bubble(BubbleStylePreset.Caption, small) with { Text = words }, 3.5f)
            < BubbleTextRenderer.NeededScale(Bubble(BubbleStylePreset.Speech, small) with { Text = words }, 3.5f));
    }

    // ---------------------------------------------------------------- bent text

    private static IReadOnlyList<BentText.Placed> Layout(double bend, TextAlign align = TextAlign.Center, params string[] lines)
    {
        using var font = Lettering.Font(10);
        using var paint = new SKPaint();
        return BentText.Layout(lines.Length == 0 ? ["WHAM"] : lines, font, paint, new Rect2D(0, 0, 100, 20), 14, align, bend);
    }

    [Fact]
    public void Arched_letters_rise_in_the_middle_and_lean_outwards_and_sagging_ones_do_the_opposite()
    {
        var arched = Layout(0.25);
        var sagging = Layout(-0.25);

        Assert.Equal(4, arched.Count);
        Assert.True(arched[1].At.Y < arched[0].At.Y && arched[2].At.Y < arched[3].At.Y);
        Assert.True(arched[0].Degrees < 0 && arched[3].Degrees > 0);
        Assert.True(sagging[1].At.Y > sagging[0].At.Y && sagging[2].At.Y > sagging[3].At.Y);
        Assert.True(sagging[0].Degrees > 0 && sagging[3].Degrees < 0);
        // Still in reading order, centred on the box.
        Assert.True(arched[0].At.X < arched[1].At.X && arched[2].At.X < arched[3].At.X);
        Assert.Equal(50, (arched[0].At.X + arched[3].At.X) / 2, 0);
    }

    [Fact]
    public void A_bigger_bend_is_a_tighter_arch_and_no_bend_places_nothing()
    {
        float Rise(double bend) { var l = Layout(bend, TextAlign.Center, "KRAKATHOOM"); return l[0].At.Y - l[l.Count / 2].At.Y; }

        Assert.True(Rise(0.4) > Rise(0.15));
        Assert.True(Rise(0.15) > 0);
        Assert.Empty(Layout(0));
    }

    [Fact]
    public void Lines_of_an_arch_share_a_centre_so_the_upper_one_spreads_wider()
    {
        var two = Layout(0.3, TextAlign.Center, "MMMM", "MMMM");

        var (upper, lower) = (two.Take(4).ToList(), two.Skip(4).ToList());
        Assert.True(upper[0].At.Y < lower[0].At.Y);
        // Same letters, same spacing along their arcs, so the same turn-per-letter only on the same radius: the inner line turns more.
        Assert.True(Math.Abs(lower[0].Degrees) > Math.Abs(upper[0].Degrees));
    }

    [Fact]
    public void Aligned_left_a_bent_line_starts_at_the_boxs_left_end_of_the_arc()
    {
        var left = Layout(0.2, TextAlign.Left, "AB");
        var right = Layout(0.2, TextAlign.Right, "AB");

        Assert.True(left[1].At.X < 30);
        Assert.True(right[0].At.X > 70);
    }

    [Fact]
    public void Bent_text_is_drawn_bent_with_its_outline()
    {
        var style = new TextStyle(60, ColorValue.FromHex("#ffff00"), Bold: true, Outline: ColorValue.FromHex("#0000ff"), OutlineWidthMm: 3);
        var straight = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 50, 100, 26), "BOOM", style);
        var bent = straight with { Style = style with { Bend = 0.3 } };
        SKBitmap Draw(TextElement text)
        {
            var bitmap = new SKBitmap(120, 120);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            ElementRenderer.Draw(canvas, text);
            return bitmap;
        }
        (int Top, int Bottom, int Yellow, int Blue) Ink(SKBitmap bitmap)
        {
            var (top, bottom, yellow, blue) = (int.MaxValue, -1, 0, 0);
            for (var y = 0; y < bitmap.Height; y++)
            {
                for (var x = 0; x < bitmap.Width; x++)
                {
                    var c = bitmap.GetPixel(x, y);
                    if (c == SKColors.White)
                        continue;
                    (top, bottom) = (Math.Min(top, y), Math.Max(bottom, y));
                    if (c is { Red: > 200, Green: > 200, Blue: < 80 })
                        yellow++;
                    else if (c.Blue > c.Red + 60)
                        blue++;
                }
            }
            return (top, bottom, yellow, blue);
        }

        using var straightBitmap = Draw(straight);
        using var bentBitmap = Draw(bent);
        var (flat, arched) = (Ink(straightBitmap), Ink(bentBitmap));

        // The arch takes up more height than the line did, and is still filled and outlined.
        Assert.True(arched.Bottom - arched.Top > (flat.Bottom - flat.Top) * 1.3);
        Assert.True(arched.Yellow > 50);
        Assert.True(arched.Blue > 50);
    }

    private static SKPath Box(SKRect rect)
    {
        using var builder = new SKPathBuilder();
        builder.AddRect(rect);
        return builder.Detach();
    }
}

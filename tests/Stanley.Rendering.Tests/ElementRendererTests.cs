using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Xunit;

namespace Stanley.Rendering.Tests;

public class ElementRendererTests
{
    private static readonly ColorValue Red = ColorValue.FromHex("#ff0000");
    private static readonly ColorValue Blue = ColorValue.FromHex("#0000ff");
    private static readonly ColorValue Black = ColorValue.FromHex("#000000");
    private static readonly Rect2D PanelBounds = new(10, 10, 80, 60);

    private static ShapeElement Box(Rect2D bounds, ColorValue fill, ElementLayer layer) =>
        new(ElementId.New(), layer, PanelShapes.Rectangle(bounds).Anchors, Closed: true, new ShapeStyle(Stroke: null, fill, 0));

    private static SKBitmap Render(Panel panel, IReadOnlyDictionary<CharacterId, CharacterDefinition>? characters = null)
    {
        var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        PageRenderer.Draw(canvas, new Rect2D(0, 0, 100, 100), [panel], characters: characters);
        return bitmap;
    }

    private static Panel PanelWith(PanelBackground? background, IReadOnlyList<CharacterInstance> characters, params PanelElement[] elements) =>
        new(PanelId.New(), PanelShapes.Rectangle(PanelBounds), background, characters, [], elements);

    [Fact]
    public void A_colour_background_fills_the_panel_and_nothing_outside_it()
    {
        using var bitmap = Render(PanelWith(new ColorBackground(Blue), []));

        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(50, 40));
        Assert.Equal(SKColors.White, bitmap.GetPixel(50, 90));
    }

    [Fact]
    public void A_gradient_background_runs_from_its_top_colour_to_its_bottom_colour()
    {
        using var bitmap = Render(PanelWith(new GradientBackground(Blue, Red), []));

        var top = bitmap.GetPixel(50, 12);
        var bottom = bitmap.GetPixel(50, 68);
        Assert.True(top.Blue > 200 && top.Red < 60, $"top should be blue, was {top}");
        Assert.True(bottom.Red > 200 && bottom.Blue < 60, $"bottom should be red, was {bottom}");
    }

    [Fact]
    public void Characters_stand_in_front_of_background_elements_and_behind_foreground_ones()
    {
        var character = CharacterDefinition.Create("A") with
        {
            ColorSlots = new SortedDictionary<string, ColorValue> { [CharacterDefinition.SkinSlot] = ColorValue.FromHex("#00ff00") }
        };
        var characters = new Dictionary<CharacterId, CharacterDefinition> { [character.Id] = character };
        var instance = new CharacterInstance(character.Id, new CharacterPlacement(new Point2D(50, 90), 70, false), null, new PoseData(ViewAngle.Front, [], []), null);

        using (var behind = Render(PanelWith(null, [instance], Box(PanelBounds, Red, ElementLayer.Background)), characters))
            Assert.Equal(new SKColor(0, 255, 0), behind.GetPixel(50, 50)); // the chest, over the red scenery

        using (var inFront = Render(PanelWith(null, [instance], Box(PanelBounds, Red, ElementLayer.Foreground)), characters))
            Assert.Equal(new SKColor(255, 0, 0), inFront.GetPixel(50, 50)); // hidden behind the red bush
    }

    [Fact]
    public void Foreground_elements_draw_over_background_ones_whatever_their_list_order()
    {
        var front = Box(new Rect2D(30, 30, 20, 20), Red, ElementLayer.Foreground);
        var back = Box(new Rect2D(20, 20, 40, 40), Blue, ElementLayer.Background);

        using var bitmap = Render(PanelWith(null, [], front, back));

        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(40, 40));
        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(25, 25));
    }

    [Fact]
    public void Within_a_layer_later_elements_draw_on_top_and_bubbles_stay_above_everything()
    {
        var first = Box(new Rect2D(20, 20, 40, 40), Blue, ElementLayer.Foreground);
        var second = Box(new Rect2D(30, 30, 20, 20), Red, ElementLayer.Foreground);
        var bubble = new Bubble(BubbleId.New(), BubbleStylePresets.GenerateShape(BubbleStylePreset.Speech, new Rect2D(32, 32, 16, 16)), BubbleStylePreset.Speech, [], "");
        var panel = PanelWith(null, [], first, second) with { Bubbles = [bubble] };

        using var bitmap = Render(panel);

        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(31, 48)); // second over first, outside the bubble
        Assert.Equal(SKColors.White, bitmap.GetPixel(40, 40)); // the bubble's white fill over both
    }

    [Fact]
    public void Elements_are_clipped_to_their_panel()
    {
        using var bitmap = Render(PanelWith(null, [], Box(new Rect2D(0, 0, 100, 100), Red, ElementLayer.Background)));

        Assert.Equal(SKColors.White, bitmap.GetPixel(5, 5));
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(15, 15));
    }

    [Fact]
    public void An_open_stroke_is_drawn_as_a_line_and_never_filled()
    {
        var anchors = new List<ShapeAnchor>
        {
            new(new Point2D(20, 50), new Point2D(20, 50), new Point2D(20, 50), AnchorHandleKind.Corner),
            new(new Point2D(50, 20), new Point2D(50, 20), new Point2D(50, 20), AnchorHandleKind.Corner),
            new(new Point2D(80, 50), new Point2D(80, 50), new Point2D(80, 50), AnchorHandleKind.Corner),
        };
        var stroke = new ShapeElement(ElementId.New(), ElementLayer.Background, anchors, Closed: false, new ShapeStyle(Black, Fill: Red, 4));

        using var bitmap = Render(PanelWith(null, [], stroke));

        Assert.Equal(new SKColor(0, 0, 0), bitmap.GetPixel(35, 35)); // on the first leg
        Assert.Equal(SKColors.White, bitmap.GetPixel(50, 45)); // inside the "V": no fill for an open line
    }

    [Fact]
    public void Hit_testing_a_thing_with_no_outline_at_the_very_point_finds_its_inside_and_nothing_beside_it()
    {
        var plain = new ShapeStyle(null, Red, 0.5);
        PanelElement[] things =
        [
            new ShapeElement(ElementId.New(), ElementLayer.Foreground, PanelShapes.Rectangle(new Rect2D(20, 20, 40, 40)).Anchors, Closed: true, plain),
            new SolidElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(20, 20, 40, 40), SolidKind.Box, SolidView.AboveRight, plain),
            new SolidElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(20, 20, 40, 40), SolidKind.Box, SolidView.AboveRight, plain with { Stroke = Black }),
            new LimbElement(ElementId.New(), ElementLayer.Foreground, LimbPart.Arm, new(40, 10), new(40, 40), new(40, 70), new LimbForm(LimbStyle.Tube, 8), plain)
        ];
        foreach (var thing in things)
        {
            Assert.True(ElementRenderer.Hits(thing, new Point2D(40, 40), 0), thing.GetType().Name);
            Assert.False(ElementRenderer.Hits(thing, new Point2D(90, 40), 0), thing.GetType().Name);
        }
    }

    [Fact]
    public void Hit_testing_finds_filled_shapes_inside_but_unfilled_ones_only_on_their_outline()
    {
        var filled = Box(new Rect2D(20, 20, 40, 40), Red, ElementLayer.Background);
        var outlined = new ShapeElement(ElementId.New(), ElementLayer.Background, PanelShapes.Rectangle(new Rect2D(20, 20, 40, 40)).Anchors, Closed: true,
            new ShapeStyle(Black, Fill: null, 0.5));

        Assert.True(ElementRenderer.Hits(filled, new Point2D(40, 40), 1));
        Assert.False(ElementRenderer.Hits(outlined, new Point2D(40, 40), 1));
        Assert.True(ElementRenderer.Hits(outlined, new Point2D(20.8, 40), 1));
        Assert.False(ElementRenderer.Hits(filled, new Point2D(70, 40), 1));
    }

    [Fact]
    public void A_group_draws_every_child_at_its_own_absolute_position()
    {
        var first = Box(new Rect2D(20, 20, 10, 10), Red, ElementLayer.Background);
        var second = Box(new Rect2D(60, 40, 10, 10), Blue, ElementLayer.Background);
        var group = new GroupElement(ElementId.New(), ElementLayer.Background, [first, second]);

        using var bitmap = Render(PanelWith(null, [], group));

        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(25, 25));
        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(65, 45));
    }

    [Fact]
    public void A_nested_group_draws_all_the_way_down()
    {
        var innermost = Box(new Rect2D(20, 20, 10, 10), Red, ElementLayer.Background);
        var inner = new GroupElement(ElementId.New(), ElementLayer.Background, [innermost]);
        var sibling = Box(new Rect2D(60, 40, 10, 10), Blue, ElementLayer.Background);
        var outer = new GroupElement(ElementId.New(), ElementLayer.Background, [inner, sibling]);

        using var bitmap = Render(PanelWith(null, [], outer));

        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(25, 25));
        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(65, 45));
    }

    [Fact]
    public void A_group_leaves_off_lettering_for_every_child_while_their_boxes_still_draw()
    {
        var caption = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(15, 15, 40, 20), "WHAM",
            new TextStyle(23, Black, BoxFill: ColorValue.FromHex("#ffff00")));
        var group = new GroupElement(ElementId.New(), ElementLayer.Foreground, [caption]);
        var panel = PanelWith(null, [], group);

        using var bitmap = new SKBitmap(100, 100);
        using (var canvas = new SKCanvas(bitmap))
            PageRenderer.DrawPanels(canvas, [panel], hideText: group.Id);

        for (var y = 16; y < 35; y++)
            for (var x = 16; x < 55; x++)
                Assert.Equal(new SKColor(255, 255, 0), bitmap.GetPixel(x, y));
    }

    [Fact]
    public void Hit_testing_a_group_uses_the_union_box_of_its_children_even_in_a_gap_between_them()
    {
        var first = Box(new Rect2D(20, 20, 10, 10), Red, ElementLayer.Background);
        var second = Box(new Rect2D(60, 40, 10, 10), Blue, ElementLayer.Background);
        var group = new GroupElement(ElementId.New(), ElementLayer.Background, [first, second]);

        Assert.True(ElementRenderer.Hits(group, new Point2D(25, 25), 0)); // inside the first child
        Assert.True(ElementRenderer.Hits(group, new Point2D(40, 30), 0)); // the empty gap between the two, still inside the union box
        Assert.False(ElementRenderer.Hits(group, new Point2D(5, 5), 0)); // clearly outside the union box
    }

    [Fact]
    public void Hit_testing_a_group_respects_tolerance_past_its_union_box()
    {
        var only = Box(new Rect2D(20, 20, 10, 10), Red, ElementLayer.Background);
        var group = new GroupElement(ElementId.New(), ElementLayer.Background, [only]);

        Assert.False(ElementRenderer.Hits(group, new Point2D(31, 25), 0)); // just outside, no tolerance
        Assert.True(ElementRenderer.Hits(group, new Point2D(31, 25), 2)); // same point, within tolerance
    }

    [Fact]
    public void Text_wraps_inside_its_box_and_a_caption_box_is_drawn_behind_it()
    {
        var caption = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(15, 15, 40, 20), "Meanwhile, back at the lab",
            new TextStyle(10, Black, Align: TextAlign.Left, BoxFill: ColorValue.FromHex("#ffff00"), BoxStroke: Black));

        using var bitmap = Render(PanelWith(null, [], caption));

        Assert.Equal(new SKColor(255, 255, 0), bitmap.GetPixel(53, 33)); // box corner, clear of the text
        var ink = 0;
        for (var y = 16; y < 35; y++)
            for (var x = 16; x < 55; x++)
                if (bitmap.GetPixel(x, y) is { Red: < 100, Green: < 100 })
                    ink++;
        Assert.True(ink > 10, "some letters should be drawn");
        for (var y = 0; y < 100; y++)
            Assert.NotEqual(new SKColor(0, 0, 0), bitmap.GetPixel(70, y)); // nothing ran past the box's right edge
    }

    [Fact]
    public void Needed_height_grows_with_the_text_and_counts_the_box_padding()
    {
        var style = new TextStyle(10, Black);
        var one = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 40, 5), "Hi", style);
        var many = one with { Text = "Hi\nthere\nyou\nfour" };
        var boxed = one with { Style = style with { BoxFill = ColorValue.FromHex("#ffffff") } };

        Assert.True(ElementRenderer.NeededHeight(many) > 3.5 * ElementRenderer.NeededHeight(one));
        Assert.Equal(ElementRenderer.NeededHeight(one) + 2 * style.FontSizeMm * ElementRenderer.BoxPaddingFraction, ElementRenderer.NeededHeight(boxed), 3);
    }

    [Fact]
    public void Lettering_can_be_left_off_while_the_box_still_draws()
    {
        var caption = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(15, 15, 40, 20), "WHAM",
            new TextStyle(23, Black, BoxFill: ColorValue.FromHex("#ffff00")));
        var panel = PanelWith(null, [], caption);

        using var bitmap = new SKBitmap(100, 100);
        using (var canvas = new SKCanvas(bitmap))
            PageRenderer.DrawPanels(canvas, [panel], hideText: caption.Id);

        for (var y = 16; y < 35; y++)
            for (var x = 16; x < 55; x++)
                Assert.Equal(new SKColor(255, 255, 0), bitmap.GetPixel(x, y));
    }

    [Fact]
    public void A_turned_shape_is_drawn_and_clicked_where_it_is_turned_to_in_a_group_too()
    {
        // 40 wide and 10 high round (50, 40): upright it covers (35, 40), on its end (50, 25).
        var box = Box(new Rect2D(30, 35, 40, 10), Red, ElementLayer.Foreground);
        var onEnd = box with { Rotation = 90 };
        var group = new GroupElement(ElementId.New(), ElementLayer.Foreground, [box with { Rotation = 45 }]) { Rotation = 45 };
        foreach (var element in new PanelElement[] { onEnd, group })
        {
            using var bitmap = Render(PanelWith(null, [], element));
            Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(50, 25));
            Assert.Equal(SKColors.White, bitmap.GetPixel(35, 40));
            Assert.True(ElementRenderer.Hits(element, new Point2D(50, 25), 0.5));
        }
        Assert.False(ElementRenderer.Hits(onEnd, new Point2D(35, 40), 0.5));
    }
}

public class LineStyleRenderingTests
{
    private static readonly ColorValue Black = ColorValue.FromHex("#000000");

    private static SKBitmap Render(params PanelElement[] elements)
    {
        var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        PageRenderer.Draw(canvas, new Rect2D(0, 0, 100, 100), [new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 100, 100)), null, [], [], elements)]);
        return bitmap;
    }

    private static int InkAlong(SKBitmap bitmap, int y, int from, int to)
    {
        var ink = 0;
        for (var x = from; x < to; x++)
            if (bitmap.GetPixel(x, y).Red < 128)
                ink++;
        return ink;
    }

    private static ShapeElement Line(LineDash dash) =>
        new(ElementId.New(), ElementLayer.Background,
            [AnchorRing.Corner(new Point2D(10, 50)), AnchorRing.Corner(new Point2D(90, 50))], Closed: false, new ShapeStyle(Black, null, 2, dash));

    [Fact]
    public void Dashed_and_dotted_lines_leave_gaps_a_solid_one_doesnt()
    {
        using var solid = Render(Line(LineDash.Solid));
        using var dashed = Render(Line(LineDash.Dash));
        using var dotted = Render(Line(LineDash.RoundDot));

        Assert.True(InkAlong(solid, 50, 12, 88) >= 75);
        Assert.InRange(InkAlong(dashed, 50, 12, 88), 30, 55); // 4 on, 3 off
        Assert.InRange(InkAlong(dotted, 50, 12, 88), 25, 55); // round dots, a dot's width apart
    }

    [Fact]
    public void Hollow_letters_draw_only_their_outline_and_a_heavier_box_border_is_thicker()
    {
        var text = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 20, 80, 40), "O",
            new TextStyle(85, Color: null, Bold: true, Outline: Black, OutlineWidthMm: 1));
        using var hollow = Render(text);
        using var filled = Render(text with { Style = text.Style with { Color = Black } });
        int Ink(SKBitmap b) { var n = 0; for (var y = 20; y < 60; y++) n += InkAlong(b, y, 10, 90); return n; }
        Assert.True(Ink(hollow) > 0);
        Assert.True(Ink(hollow) < Ink(filled) * 0.7, "a hollow O should be mostly empty inside");

        var thin = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 20, 80, 40), "", new TextStyle(10, Black, BoxStroke: Black));
        using var thinBox = Render(thin);
        using var thickBox = Render(thin with { Style = thin.Style with { BoxStrokeWidthMm = 3 } });
        Assert.True(InkAlong(thickBox, 40, 5, 15) > InkAlong(thinBox, 40, 5, 15));
    }
}

public class SpeedLinesRendererTests
{
    private static readonly ColorValue Black = ColorValue.FromHex("#000000");
    private static readonly Rect2D Focus = new(40, 40, 20, 20); // centred on a 100x100 panel, radius 10 each way

    private static SpeedLinesElement Burst(int seed = 1, int count = 40, double widthMm = 3) =>
        new(ElementId.New(), ElementLayer.Background, Focus, new SpeedLinesStyle(Black, count, widthMm, Jitter: 0.5, Seed: seed));

    private static SKBitmap Render(SpeedLinesElement speedLines)
    {
        var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        PageRenderer.Draw(canvas, new Rect2D(0, 0, 100, 100), [new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 100, 100)), null, [], [], [speedLines])]);
        return bitmap;
    }

    private static bool HasInkOnBorder(SKBitmap bitmap)
    {
        for (var x = 0; x < bitmap.Width; x++)
        {
            if (bitmap.GetPixel(x, 0) != SKColors.White || bitmap.GetPixel(x, bitmap.Height - 1) != SKColors.White)
                return true;
        }
        for (var y = 0; y < bitmap.Height; y++)
        {
            if (bitmap.GetPixel(0, y) != SKColors.White || bitmap.GetPixel(bitmap.Width - 1, y) != SKColors.White)
                return true;
        }
        return false;
    }

    [Fact]
    public void Lines_reach_the_panel_edge_but_leave_the_focus_ellipse_clear()
    {
        using var bitmap = Render(Burst());

        Assert.True(HasInkOnBorder(bitmap), "a 40-line burst around the whole panel should reach its edge somewhere");
        // The focus ellipse (centre 50,50, radius 10 each way) and a little past it: no wedge's tip ever sits inside it.
        foreach (var (x, y) in new (int, int)[] { (50, 50), (45, 50), (55, 50), (50, 45), (50, 55) })
            Assert.Equal(SKColors.White, bitmap.GetPixel(x, y));
    }

    [Fact]
    public void The_same_seed_always_draws_the_same_burst()
    {
        var style = new SpeedLinesStyle(Black, Count: 60, WidthMm: 2, Jitter: 0.7, Seed: 42);
        var speedLines = new SpeedLinesElement(ElementId.New(), ElementLayer.Background, Focus, style);

        using var first = Render(speedLines);
        using var second = Render(speedLines with { Id = ElementId.New() }); // a different element, same style: still pixel-identical

        Assert.Equal(first.Bytes, second.Bytes);
    }

    [Fact]
    public void Shuffling_the_seed_draws_a_different_burst()
    {
        using var one = Render(Burst(seed: 1));
        using var two = Render(Burst(seed: 2));

        Assert.NotEqual(one.Bytes, two.Bytes);
    }

    [Fact]
    public void Zero_lines_draws_nothing()
    {
        using var bitmap = Render(Burst(count: 0));

        // Everything inside the panel's own border stays paper.
        for (var y = 3; y < bitmap.Height - 3; y++)
            for (var x = 3; x < bitmap.Width - 3; x++)
                Assert.Equal(SKColors.White, bitmap.GetPixel(x, y));
    }

    [Fact]
    public void Hit_testing_only_finds_the_focus_ellipse_not_the_lines_covering_the_panel()
    {
        var speedLines = Burst();

        Assert.True(ElementRenderer.Hits(speedLines, new Point2D(50, 50), 1)); // dead centre
        Assert.True(ElementRenderer.Hits(speedLines, new Point2D(49.5, 40.6), 1)); // just inside the ellipse's edge
        Assert.False(ElementRenderer.Hits(speedLines, new Point2D(50, 32), 1)); // well outside the ellipse, but under a line
        Assert.False(ElementRenderer.Hits(speedLines, new Point2D(5, 5), 1)); // a corner the lines reach, far from the focus
    }
}

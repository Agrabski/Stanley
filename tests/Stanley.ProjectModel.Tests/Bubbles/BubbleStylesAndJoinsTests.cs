using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;
using Xunit;

namespace Stanley.ProjectModel.Tests.Bubbles;

/// <summary>The styles past the first four, a bubble's own fill, and joined bubbles as they're stored and read (docs/bubble-styles.md).</summary>
public class BubbleStylesAndJoinsTests
{
    private static Bubble Bubble(double x, double y, BubbleStylePreset style = BubbleStylePreset.Speech) =>
        new(BubbleId.New(), BubbleStylePresets.GenerateShape(style, new Rect2D(x, y, 40, 24)), style, [], "");

    private static Panel PanelWith(params Bubble[] bubbles) =>
        new(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 200, 200)), null, [], bubbles);

    [Fact]
    public void Every_style_has_a_name_a_description_a_tail_and_room_for_its_words()
    {
        foreach (var style in BubbleStylePresets.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(BubbleStylePresets.Name(style)));
            Assert.False(string.IsNullOrWhiteSpace(BubbleStylePresets.Description(style)));
            Assert.True(Enum.IsDefined(BubbleStylePresets.TailKindFor(style)));
            var (across, down) = BubbleStylePresets.TextPadding(style);
            Assert.InRange(across, 0.01, 0.4);
            Assert.InRange(down, 0.01, 0.4);
        }
    }

    [Fact]
    public void A_radio_bubble_has_a_lightning_tail_and_only_a_caption_starts_without_one()
    {
        Assert.Equal(TailKind.Lightning, BubbleStylePresets.TailKindFor(BubbleStylePreset.Radio));
        Assert.All(BubbleStylePresets.All, style => Assert.Equal(style != BubbleStylePreset.Caption, BubbleStylePresets.StartsWithTail(style)));
    }

    [Fact]
    public void A_caption_is_a_box_and_pale_yellow_unless_told_otherwise()
    {
        var shape = BubbleStylePresets.GenerateShape(BubbleStylePreset.Caption, new Rect2D(10, 10, 50, 12));

        Assert.Equal(4, shape.Anchors.Count);
        Assert.All(shape.Anchors, a => Assert.Equal(AnchorHandleKind.Corner, a.HandleKind));
        Assert.Equal(BubbleStylePresets.CaptionYellow, BubbleStylePresets.DefaultFill(BubbleStylePreset.Caption));
        Assert.Equal(BubbleStylePresets.White, BubbleStylePresets.DefaultFill(BubbleStylePreset.Speech));
        // A box wastes far less of itself on padding than an oval.
        Assert.True(BubbleStylePresets.TextPadding(BubbleStylePreset.Caption).Horizontal < BubbleStylePresets.TextPadding(BubbleStylePreset.Speech).Horizontal / 2);
    }

    [Fact]
    public void A_long_radio_box_gets_more_teeth_not_longer_ones()
    {
        var square = BubbleStylePresets.GenerateShape(BubbleStylePreset.Radio, new Rect2D(0, 0, 40, 40));
        var wide = BubbleStylePresets.GenerateShape(BubbleStylePreset.Radio, new Rect2D(0, 0, 120, 40));

        Assert.True(wide.Anchors.Count > square.Anchors.Count);
        // A point on each corner.
        foreach (var corner in new[] { new Point2D(0, 0), new Point2D(120, 0), new Point2D(120, 40), new Point2D(0, 40) })
            Assert.Contains(wide.Anchors, a => a.Point == corner);
    }

    [Fact]
    public void Fill_and_join_are_absent_from_a_plain_bubbles_file_and_round_trip_when_set()
    {
        var plain = Bubble(10, 10);
        var joined = Bubble(60, 60, BubbleStylePreset.Radio) with { Fill = ColorValue.FromHex("#aaddff"), JoinedTo = plain.Id };

        var plainJson = ProjectJson.Serialize(PanelWith(plain));
        Assert.DoesNotContain("fill", plainJson, StringComparison.Ordinal);
        Assert.DoesNotContain("joinedTo", plainJson, StringComparison.Ordinal);

        var json = ProjectJson.Serialize(PanelWith(plain, joined));
        var read = ProjectJson.Deserialize<Panel>(json);
        Assert.Contains("\"style\": \"radio\"", json, StringComparison.Ordinal);
        Assert.Contains("\"kind\": \"lightning\"", ProjectJson.Serialize(PanelWith(joined with { Tails = [new BubbleTail(0.5, new Point2D(5, 5), TailKind.Lightning)] })), StringComparison.Ordinal);
        Assert.Equal(ColorValue.FromHex("#aaddff"), read.Bubbles[1].Fill);
        Assert.Equal(plain.Id, read.Bubbles[1].JoinedTo);
        Assert.Null(read.Bubbles[0].Fill);
        Assert.Null(read.Bubbles[0].JoinedTo);
    }

    [Fact]
    public void A_straight_text_says_nothing_about_bend_and_a_bent_one_keeps_it()
    {
        var straight = new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 10, 40, 10), "BOOM", new TextStyle(28, ColorValue.FromHex("#000000")));
        var bent = straight with { Id = ElementId.New(), Style = straight.Style with { Bend = 0.25 } };
        Panel With(TextElement text) => new(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 200, 200)), null, [], [], [text]);

        Assert.DoesNotContain("bend", ProjectJson.Serialize(With(straight)), StringComparison.Ordinal);
        var json = ProjectJson.Serialize(With(bent));
        Assert.Contains("\"bend\": 0.25", json, StringComparison.Ordinal);
        Assert.Equal(0.25, ((TextElement)ProjectJson.Deserialize<Panel>(json).Elements[0]).Style.Bend);
    }

    [Fact]
    public void Joined_bubbles_are_one_group_whichever_way_the_joins_point()
    {
        var a = Bubble(10, 10);
        var b = Bubble(60, 10) with { JoinedTo = a.Id };
        var c = Bubble(110, 10);
        var d = Bubble(10, 100) with { JoinedTo = b.Id };
        Bubble[] bubbles = [a, b, c, d];

        Assert.Equal([0, 1, 3], BubbleJoins.Group(bubbles, 0));
        Assert.Equal([0, 1, 3], BubbleJoins.Group(bubbles, 3));
        Assert.Equal([2], BubbleJoins.Group(bubbles, 2));
        Assert.True(BubbleJoins.IsJoined(bubbles, 0));
        Assert.False(BubbleJoins.IsJoined(bubbles, 2));
        Assert.Equal([0, 0, 2, 0], Assert.IsAssignableFrom<IReadOnlyList<int>>(BubbleJoins.Leads(bubbles)));
        Assert.Equal([(1, 0), (3, 1)], BubbleJoins.Necks(bubbles, BubbleJoins.Group(bubbles, 0)));
    }

    [Fact]
    public void Nothing_joined_costs_nothing_and_a_stray_join_joins_nothing()
    {
        var a = Bubble(10, 10);
        var toNobody = Bubble(60, 10) with { JoinedTo = BubbleId.New() };
        var toItself = Bubble(110, 10);
        toItself = toItself with { JoinedTo = toItself.Id };

        Assert.Null(BubbleJoins.Leads([a, Bubble(60, 60)]));
        Assert.Null(BubbleJoins.Leads([a, toNobody, toItself]));
        Assert.Equal(-1, BubbleJoins.Partner([a, toNobody, toItself], 1));
        Assert.Equal(-1, BubbleJoins.Partner([a, toNobody, toItself], 2));
        Assert.Equal([1], BubbleJoins.Group([a, toNobody, toItself], 1));
    }

    [Fact]
    public void Two_bubbles_naming_each_other_are_one_neck_and_a_ring_of_joins_is_still_one_group()
    {
        var a = Bubble(10, 10);
        var b = Bubble(60, 10) with { JoinedTo = a.Id };
        a = a with { JoinedTo = b.Id };
        Assert.Single(BubbleJoins.Necks([a, b], BubbleJoins.Group([a, b], 0)));

        var x = Bubble(10, 10);
        var y = Bubble(60, 10) with { JoinedTo = x.Id };
        var z = Bubble(110, 10) with { JoinedTo = y.Id };
        x = x with { JoinedTo = z.Id };
        Assert.Equal([0, 1, 2], BubbleJoins.Group([x, y, z], 1));
    }

    [Fact]
    public void The_neck_runs_from_middle_to_middle_narrower_than_either_bubble()
    {
        var a = Bubble(0, 0);
        var b = Bubble(100, 0);

        var neck = BubbleJoins.Neck(a, b);

        Assert.Equal(4, neck.Count);
        Assert.Equal(20, neck.Min(p => p.X), 6);
        Assert.Equal(120, neck.Max(p => p.X), 6);
        var width = neck.Max(p => p.Y) - neck.Min(p => p.Y);
        Assert.InRange(width, 2, 24 * 0.5);
        Assert.Empty(BubbleJoins.Neck(a, a)); // on top of each other: no direction to run in
    }
}

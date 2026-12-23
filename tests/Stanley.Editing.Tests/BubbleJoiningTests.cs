using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing.Tests;

/// <summary>Joining bubbles, separating them, and what deleting or copying one of a joined run leaves behind (docs/bubble-styles.md §4).</summary>
public class BubbleJoiningTests
{
    private static Bubble Bubble(double x, double y) => BubbleEditing.Create(new Rect2D(x, y, 40, 24), BubbleStylePreset.Speech).Value;

    [Fact]
    public void Join_chains_the_picked_bubbles_in_reading_order()
    {
        Bubble[] bubbles = [Bubble(100, 100), Bubble(10, 10), Bubble(60, 55), Bubble(150, 10)];

        var joined = BubbleJoining.Join(bubbles, [0, 1, 2]).Value;

        // Top to bottom: 1, then 2, then 0; each joined to the one before it.
        Assert.Null(joined[1].JoinedTo);
        Assert.Equal(bubbles[1].Id, joined[2].JoinedTo);
        Assert.Equal(bubbles[2].Id, joined[0].JoinedTo);
        Assert.Null(joined[3].JoinedTo);
        Assert.Equal([0, 1, 2], BubbleJoins.Group(joined, 0));
    }

    [Fact]
    public void Join_needs_two_bubbles_that_exist()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60)];

        Assert.False(BubbleJoining.Join(bubbles, [0]).IsValid);
        Assert.False(BubbleJoining.Join(bubbles, [0, 0]).IsValid);
        Assert.False(BubbleJoining.Join(bubbles, [0, 5]).IsValid);
    }

    [Fact]
    public void Joining_again_changes_nothing_and_joining_on_a_third_keeps_the_first_two()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60), Bubble(110, 110)];
        var pair = BubbleJoining.Join(bubbles, [0, 1]).Value;

        Assert.Equal(pair, BubbleJoining.Join(pair, [1, 0]).Value);

        var three = BubbleJoining.Join(pair, [1, 2]).Value;
        Assert.Equal([0, 1, 2], BubbleJoins.Group(three, 0));
        Assert.Equal(2, BubbleJoins.Necks(three, [0, 1, 2]).Count);
    }

    [Fact]
    public void Joining_the_two_ends_of_a_run_doesnt_close_it_into_a_ring()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60), Bubble(110, 110)];
        var run = BubbleJoining.Join(bubbles, [0, 1, 2]).Value;

        var again = BubbleJoining.Join(run, [0, 2]).Value;

        Assert.Equal(2, BubbleJoins.Necks(again, [0, 1, 2]).Count);
    }

    [Fact]
    public void Separate_takes_one_out_and_leaves_the_rest_as_they_were()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60), Bubble(110, 110), Bubble(10, 150)];
        var run = BubbleJoining.Join(bubbles, [0, 1, 2]).Value;

        var endGone = BubbleJoining.Separate(run, [2]);
        Assert.Equal([0, 1], BubbleJoins.Group(endGone, 0));
        Assert.Equal([2], BubbleJoins.Group(endGone, 2));

        var middleGone = BubbleJoining.Separate(run, [1]);
        Assert.All(Enumerable.Range(0, 4), i => Assert.False(BubbleJoins.IsJoined(middleGone, i)));
        Assert.Equal(run.Select(b => b.Shape), middleGone.Select(b => b.Shape)); // nobody moved
    }

    [Fact]
    public void Deleting_the_middle_of_three_leaves_the_other_two_joined()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60), Bubble(110, 110)];
        var run = BubbleJoining.Join(bubbles, [0, 1, 2]).Value;

        var left = BubbleJoining.Without(run, [1]);

        Assert.Equal(2, left.Count);
        Assert.Equal([0, 1], BubbleJoins.Group(left, 0));
    }

    [Fact]
    public void Deleting_one_of_a_pair_leaves_a_bubble_on_its_own_with_nothing_stray_in_its_file()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60)];
        var pair = BubbleJoining.Join(bubbles, [0, 1]).Value;

        Assert.Null(Assert.Single(BubbleJoining.Without(pair, [0])).JoinedTo);
        Assert.Null(Assert.Single(BubbleJoining.Without(pair, [1])).JoinedTo);
        Assert.Same(pair, BubbleJoining.Without(pair, []));
    }

    [Fact]
    public void A_lone_copy_isnt_joined_to_its_originals_partner()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60)];
        var pair = BubbleJoining.Join(bubbles, [0, 1]).Value;

        Assert.Null(Clippings.Copy(pair[1]).JoinedTo);
    }

    [Fact]
    public void Copies_made_together_are_joined_to_each_other_not_to_the_originals()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60), Bubble(110, 110)];
        var run = BubbleJoining.Join(bubbles, [0, 1, 2]).Value;
        var clipping = new SelectionClipping(PanelId.New(), new Rect2D(0, 0, 200, 200), [run[0], run[1]], [], [], []);

        var copies = Clippings.Copy(clipping).Bubbles;

        Assert.Equal(2, copies.Count);
        Assert.DoesNotContain(copies, c => run.Any(b => b.Id == c.Id));
        Assert.Equal([0, 1], BubbleJoins.Group(copies, 0));
        // And together with the originals in one panel, the two runs stay apart.
        IReadOnlyList<Bubble> all = [.. run, .. copies];
        Assert.Equal([0, 1, 2], BubbleJoins.Group(all, 0));
        Assert.Equal([3, 4], BubbleJoins.Group(all, 3));
    }

    [Fact]
    public void A_copied_panel_keeps_its_joins_among_its_own_new_bubbles()
    {
        Bubble[] bubbles = [Bubble(10, 10), Bubble(60, 60)];
        var panel = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 200, 200)), null, [], BubbleJoining.Join(bubbles, [0, 1]).Value);

        var copy = Clippings.Copy(panel);

        Assert.Equal(copy.Bubbles[0].Id, copy.Bubbles[1].JoinedTo);
        Assert.NotEqual(panel.Bubbles[0].Id, copy.Bubbles[0].Id);
    }

    [Theory]
    [InlineData(BubbleStylePreset.Radio, TailKind.Lightning)]
    [InlineData(BubbleStylePreset.Caption, TailKind.SmoothTriangle)]
    [InlineData(BubbleStylePreset.Burst, TailKind.SmoothTriangle)]
    [InlineData(BubbleStylePreset.Wobbly, TailKind.SmoothTriangle)]
    public void Switching_to_a_new_style_keeps_the_box_and_restyles_the_tails(BubbleStylePreset style, TailKind kind)
    {
        var bubble = BubbleEditing.AddTail(Bubble(20, 20), new Point2D(30, 90)).Value;
        var before = AnchorRing.BoundingBox(bubble.Shape.Anchors);

        var restyled = BubbleEditing.SetStyle(bubble, style).Value;
        var back = BubbleEditing.SetStyle(restyled, BubbleStylePreset.Speech).Value;

        var after = AnchorRing.BoundingBox(restyled.Shape.Anchors);
        Assert.Equal(before.Left, after.Left, 6);
        Assert.Equal(before.Bottom, after.Bottom, 6);
        Assert.Equal(kind, Assert.Single(restyled.Tails).Kind);
        Assert.Equal(bubble.Tails[0].Target, restyled.Tails[0].Target);
        Assert.Equal(before.Width, AnchorRing.BoundingBox(back.Shape.Anchors).Width, 6);
        Assert.Equal(TailKind.SmoothTriangle, back.Tails[0].Kind);
    }
}

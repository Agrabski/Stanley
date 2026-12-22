using Stanley.ProjectModel.Geometry;
using Xunit;

namespace Stanley.Editing.Tests;

public class AlignmentTests
{
    private static readonly Rect2D Panel = new(0, 0, 200, 100);
    private static readonly Rect2D A = new(10, 10, 20, 10);
    private static readonly Rect2D B = new(50, 40, 40, 30);
    private static readonly Rect2D C = new(120, 20, 10, 50);

    private static Rect2D Moved(Rect2D box, Point2D by) => box with { X = box.X + by.X, Y = box.Y + by.Y };

    private static Rect2D[] Aligned(AlignTo to, params Rect2D[] boxes)
    {
        var offsets = Alignment.Align(boxes, to, Panel).Value;
        return boxes.Select((box, i) => Moved(box, offsets[i])).ToArray();
    }

    [Theory]
    [InlineData(AlignTo.Left)]
    [InlineData(AlignTo.Centre)]
    [InlineData(AlignTo.Right)]
    [InlineData(AlignTo.Top)]
    [InlineData(AlignTo.Middle)]
    [InlineData(AlignTo.Bottom)]
    public void Several_things_line_up_within_the_box_around_them_all(AlignTo to)
    {
        var around = Rect2D.Union([A, B, C]);
        var aligned = Aligned(to, A, B, C);

        Func<Rect2D, double> line = to switch
        {
            AlignTo.Left => r => r.Left,
            AlignTo.Centre => r => r.MidX,
            AlignTo.Right => r => r.Right,
            AlignTo.Top => r => r.Top,
            AlignTo.Middle => r => r.MidY,
            _ => r => r.Bottom
        };
        Assert.All(aligned, box => Assert.Equal(line(around), line(box), 9));
        // Nothing grows or leaves the box they were in, and only one axis moves.
        Assert.Equal(around, Rect2D.Union([.. aligned, around]));
        var sideways = to is AlignTo.Left or AlignTo.Centre or AlignTo.Right;
        Assert.All(aligned.Zip([A, B, C]), pair =>
        {
            Assert.Equal(sideways ? pair.Second.Y : pair.Second.X, sideways ? pair.First.Y : pair.First.X);
            Assert.Equal(pair.Second.Width, pair.First.Width);
            Assert.Equal(pair.Second.Height, pair.First.Height);
        });
    }

    [Fact]
    public void The_outermost_thing_stays_where_it_is()
    {
        var offsets = Alignment.Align([A, B, C], AlignTo.Left, Panel).Value;

        Assert.Equal(default, offsets[0]); // A is the leftmost
        Assert.Equal(new Point2D(-40, 0), offsets[1]);
        Assert.Equal(new Point2D(-110, 0), offsets[2]);
    }

    [Theory]
    [InlineData(AlignTo.Left, 0, 40)]
    [InlineData(AlignTo.Centre, 80, 40)]
    [InlineData(AlignTo.Right, 160, 40)]
    [InlineData(AlignTo.Top, 50, 0)]
    [InlineData(AlignTo.Middle, 50, 35)]
    [InlineData(AlignTo.Bottom, 50, 70)]
    public void One_thing_alone_lines_up_with_its_panel(AlignTo to, double x, double y)
    {
        var aligned = Aligned(to, B);

        Assert.Equal(new Rect2D(x, y, B.Width, B.Height), aligned[0]);
    }

    [Fact]
    public void A_panel_away_from_the_page_corner_is_what_one_thing_lines_up_with()
    {
        var panel = new Rect2D(100, 200, 80, 60);
        var box = new Rect2D(110, 210, 20, 10);

        var offsets = Alignment.Align([box], AlignTo.Right, panel).Value;

        Assert.Equal(panel.Right, Moved(box, offsets[0]).Right);
    }

    [Fact]
    public void Things_already_lined_up_have_nothing_to_do()
    {
        var beside = A with { Y = 60 };

        Assert.False(Alignment.Align([A, beside], AlignTo.Left, Panel).IsValid);
        Assert.True(Alignment.Align([A, beside], AlignTo.Top, Panel).IsValid);
        Assert.False(Alignment.Align([new Rect2D(0, 30, 20, 20)], AlignTo.Left, Panel).IsValid);
    }

    [Fact]
    public void Nothing_selected_has_nothing_to_line_up()
    {
        var result = Alignment.Align([], AlignTo.Left, Panel);

        Assert.False(result.IsValid);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void Distributing_gives_every_neighbour_the_same_gap_and_leaves_the_outermost_alone()
    {
        // Left to right: A (20 wide) at 10, C (10 wide) at 35, B (40 wide) at 150 - given out of order.
        var a = new Rect2D(10, 0, 20, 10);
        var b = new Rect2D(150, 30, 40, 10);
        var c = new Rect2D(35, 60, 10, 10);

        var offsets = Alignment.Distribute([a, b, c], horizontally: true).Value;

        Assert.Equal(default, offsets[0]);
        Assert.Equal(default, offsets[1]);
        // 180 across, 70 of it boxes: two gaps of 55. C goes to 30 + 55 = 85.
        Assert.Equal(new Point2D(50, 0), offsets[2]);
    }

    [Fact]
    public void Distributing_top_to_bottom_moves_things_up_and_down_only()
    {
        var top = new Rect2D(0, 0, 10, 10);
        var between = new Rect2D(40, 12, 10, 20);
        var alsoBetween = new Rect2D(80, 70, 10, 10);
        var bottom = new Rect2D(20, 90, 10, 10);

        var offsets = Alignment.Distribute([top, between, alsoBetween, bottom], horizontally: false).Value;
        var moved = new[] { top, between, alsoBetween, bottom }.Select((box, i) => Moved(box, offsets[i])).ToArray();

        Assert.All(offsets, offset => Assert.Equal(0, offset.X));
        Assert.Equal(top, moved[0]);
        Assert.Equal(bottom, moved[3]);
        // 100 high, 50 of it boxes: three gaps of 50/3.
        Assert.Equal(moved[1].Top - moved[0].Bottom, moved[2].Top - moved[1].Bottom, 9);
        Assert.Equal(moved[2].Top - moved[1].Bottom, moved[3].Top - moved[2].Bottom, 9);
    }

    [Fact]
    public void Things_too_big_for_a_gap_overlap_by_the_same_amount()
    {
        var first = new Rect2D(0, 0, 40, 10);
        var middle = new Rect2D(5, 0, 40, 10);
        var last = new Rect2D(60, 0, 40, 10);

        var offsets = Alignment.Distribute([first, middle, last], horizontally: true).Value;

        Assert.Equal(30, Moved(middle, offsets[1]).Left); // 100 across, 120 of boxes: each overlaps the next by 10
    }

    [Fact]
    public void Two_things_or_evenly_spaced_ones_have_nothing_to_distribute()
    {
        Assert.False(Alignment.Distribute([A, B], horizontally: true).IsValid);
        Assert.False(Alignment.Distribute([new Rect2D(0, 0, 10, 10), new Rect2D(20, 5, 10, 10), new Rect2D(40, 0, 10, 10)], horizontally: true).IsValid);
    }
}

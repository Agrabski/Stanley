using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Editing.Tests;

/// <summary>A text box that's kept as big as its words (#79).</summary>
public class FitToTextTests
{
    private static readonly Rect2D Panel = new(10, 10, 100, 80);

    private static TextElement Text(Rect2D bounds, TextAlign align) =>
        new(ElementId.New(), ElementLayer.Foreground, bounds, "Hi", new TextStyle(10, TextStylePresets.Ink, Align: align));

    [Theory]
    [InlineData(TextAlign.Left, 40)]
    [InlineData(TextAlign.Center, 50)]
    [InlineData(TextAlign.Right, 60)]
    public void It_shrinks_towards_the_edge_the_text_is_aligned_to_and_keeps_its_top(TextAlign align, double left)
    {
        var fitted = TextEditing.FitToText(Text(new Rect2D(40, 30, 40, 20), align), 20, 6, Panel);

        Assert.Equal(new Rect2D(left, 30, 20, 6), fitted.Bounds);
        Assert.True(fitted.FitToText);
    }

    [Fact]
    public void Growing_past_the_panels_edge_slides_it_back_in_but_one_hung_over_the_edge_stays_there()
    {
        Assert.Equal(new Rect2D(60, 70, 50, 20), TextEditing.FitToText(Text(new Rect2D(90, 80, 10, 5), TextAlign.Left), 50, 20, Panel).Bounds);
        Assert.Equal(new Rect2D(90, 30, 50, 6), TextEditing.FitToText(Text(new Rect2D(90, 30, 40, 5), TextAlign.Left), 50, 6, Panel).Bounds);
    }

    [Fact]
    public void Sizing_it_by_hand_ends_it_and_moving_it_does_not()
    {
        var fitted = Text(new Rect2D(40, 30, 40, 20), TextAlign.Left) with { FitToText = true };

        Assert.True(TextEditing.Move(fitted, 5, 5).FitToText);
        Assert.True(TextEditing.Resize(fitted, fitted.Bounds).Value.FitToText);
        Assert.False(TextEditing.Resize(fitted, fitted.Bounds with { Width = 60 }).Value.FitToText);
    }
}

using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Rendering.Tests;

/// <summary>3D shapes on the page: shaded from one fill, see-through without one, turned like anything else.</summary>
public class SolidRenderingTests
{
    private static SolidElement Cube(string? fill, bool inked = true) => new(ElementId.New(), ElementLayer.Background, new Rect2D(10, 10, 80, 80), SolidKind.Box, SolidView.AboveRight,
        new ShapeStyle(inked ? ColorValue.FromHex("#000000") : null, fill is null ? null : ColorValue.FromHex(fill), 1));

    private static SKBitmap Render(PanelElement element)
    {
        var bitmap = new SKBitmap(100, 100);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        ElementRenderer.Draw(canvas, element);
        return bitmap;
    }

    [Fact]
    public void A_filled_cube_is_lighter_on_top_and_darker_at_the_side_than_in_front()
    {
        using var bitmap = Render(Cube("#4a90d9"));

        var (front, top, side) = (bitmap.GetPixel(35, 60), bitmap.GetPixel(50, 20), bitmap.GetPixel(80, 50));
        Assert.Equal(new SKColor(0x4a, 0x90, 0xd9), front);
        Assert.True(top.Red > front.Red && side.Red < front.Red, $"{top} {front} {side}");
    }

    [Fact]
    public void Without_an_outline_no_background_shows_between_the_faces()
    {
        using var bitmap = Render(Cube("#204060", inked: false));

        // Across the front-to-side edge, and down across the top-to-front one.
        for (var i = 20; i < 88; i++)
        {
            Assert.True(bitmap.GetPixel(i, 55).Red < 0x90, $"across at {i}");
            Assert.True(bitmap.GetPixel(45, i).Red < 0x90, $"down at {i}");
        }
    }

    [Fact]
    public void An_unfilled_cube_is_hit_on_its_lines_and_a_filled_one_anywhere_on_it()
    {
        var middleOfTheFront = new Point2D(35, 60);

        Assert.True(ElementRenderer.Hits(Cube("#4a90d9"), middleOfTheFront, 1));
        Assert.False(ElementRenderer.Hits(Cube(null), middleOfTheFront, 1));
        Assert.True(ElementRenderer.Hits(Cube(null), new Point2D(35, 10 + 0.26 * 80), 1)); // the edge between front and top
        Assert.False(ElementRenderer.Hits(Cube("#4a90d9"), new Point2D(12, 12), 0.5)); // the empty corner of its box
        Assert.True(ElementRenderer.Hits(Cube("#4a90d9") with { Rotation = 90 }, new Point2D(12, 12), 0.5)); // turned, a full corner is there
    }
}

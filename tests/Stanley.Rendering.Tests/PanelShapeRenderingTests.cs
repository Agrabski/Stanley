using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>Panels that aren't rectangles (docs/panel-shapes.md): what's in one is clipped to its outline, and its border follows it - on screen and in an export alike, both drawing through <see cref="PageRenderer"/>.</summary>
public class PanelShapeRenderingTests
{
    private static readonly Rect2D Page = new(0, 0, 100, 100);
    private static readonly Rect2D Bounds = new(10, 10, 80, 80);
    private static readonly ColorValue Blue = ColorValue.FromHex("#2266cc");
    private static readonly ColorValue Red = ColorValue.FromHex("#dd2222");

    private static SKBitmap Render(params Panel[] panels)
    {
        const float scale = 4;
        var bitmap = new SKBitmap((int)(Page.Width * scale), (int)(Page.Height * scale));
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(scale);
        PageRenderer.Draw(canvas, Page, panels);
        return bitmap;
    }

    private static SKColor Pixel(SKBitmap bitmap, double xMm, double yMm) => bitmap.GetPixel((int)(xMm * 4), (int)(yMm * 4));

    private static bool IsBlue(SKColor c) => c.Blue > 150 && c.Red < 100;
    private static bool IsRed(SKColor c) => c.Red > 150 && c.Blue < 100;
    private static bool IsInk(SKColor c) => c.Red < 90 && c.Green < 90 && c.Blue < 90;

    private static ShapeElement Slab(Rect2D bounds, ColorValue fill) =>
        new(ElementId.New(), ElementLayer.Foreground, PanelShapes.Rectangle(bounds).Anchors, Closed: true, new ShapeStyle(Stroke: null, fill, 0));

    [Fact]
    public void An_ellipse_panel_clips_its_background_and_what_is_in_it_to_the_ellipse()
    {
        // A red slab across the whole top of the box: only what's inside the ellipse shows.
        var panel = new Panel(PanelId.New(), new PanelShape(AnchorRing.Ellipse(Bounds)), new ColorBackground(Blue), [], [],
            [Slab(new Rect2D(10, 10, 80, 20), Red)], Kind: PanelKind.Ellipse);

        using var bitmap = Render(panel);

        Assert.True(IsBlue(Pixel(bitmap, 50, 60)), "the background fills the middle");
        Assert.True(IsRed(Pixel(bitmap, 50, 20)), "the slab shows inside the ellipse");
        Assert.Equal(SKColors.White, Pixel(bitmap, 13, 13)); // the box's corner: neither background nor slab
        Assert.Equal(SKColors.White, Pixel(bitmap, 87, 13));
    }

    [Fact]
    public void The_border_follows_the_outline_in_its_own_style()
    {
        var panel = new Panel(PanelId.New(), PanelShapes.Diamond(Bounds), null, [], [], Kind: PanelKind.Diamond,
            BorderStyle: new PanelBorderStyle(Red, 1.5));

        using var bitmap = Render(panel);

        Assert.True(IsRed(Pixel(bitmap, 30, 30)), $"the diamond's upper left side runs through (30, 30), was {Pixel(bitmap, 30, 30)}");
        Assert.Equal(SKColors.White, Pixel(bitmap, 10.5, 30)); // where a rectangle's left border would be
        Assert.Equal(SKColors.White, Pixel(bitmap, 50, 50));
    }

    [Fact]
    public void A_borderless_shaped_panel_draws_no_border()
    {
        var panel = new Panel(PanelId.New(), PanelShapes.Diamond(Bounds), null, [], [], Kind: PanelKind.Diamond, Borderless: true);

        using var bitmap = Render(panel);

        Assert.Equal(SKColors.White, Pixel(bitmap, 30, 30));
    }

    [Fact]
    public void Two_slanted_halves_each_show_their_own_side_and_leave_the_gutter_bare()
    {
        // Split along the line from (60, 10) to (40, 90), 4mm of gutter along the edges.
        PanelShape Quad(params (double X, double Y)[] corners) => new(corners.Select(c => AnchorRing.Corner(new Point2D(c.X, c.Y))).ToList());
        var left = new Panel(PanelId.New(), Quad((10, 10), (58, 10), (38, 90), (10, 90)), new ColorBackground(Blue), [], [], Kind: PanelKind.Slanted);
        var right = new Panel(PanelId.New(), Quad((62, 10), (90, 10), (90, 90), (42, 90)), new ColorBackground(Red), [], [], Kind: PanelKind.Slanted);

        using var bitmap = Render(left, right);

        // (50, 20) is in the left half and (50, 80) in the right - though both are inside both boxes.
        Assert.True(IsBlue(Pixel(bitmap, 50, 20)), $"was {Pixel(bitmap, 50, 20)}");
        Assert.True(IsRed(Pixel(bitmap, 50, 80)), $"was {Pixel(bitmap, 50, 80)}");
        Assert.Equal(SKColors.White, Pixel(bitmap, 50, 50)); // the gutter, down the middle of the slant
        Assert.True(IsInk(Pixel(bitmap, 48, 50)), $"the left half's border runs along the slant, was {Pixel(bitmap, 48, 50)}");
    }

    [Fact]
    public void A_shaped_page_exports_to_pdf()
    {
        var panel = new Panel(PanelId.New(), PanelShapes.Burst(Bounds), new ColorBackground(Blue), [], [], Kind: PanelKind.Burst);
        using var stream = new MemoryStream();

        PageRenderer.ExportPdf(stream, Page, [panel]);

        Assert.True(stream.Length > 200);
    }
}

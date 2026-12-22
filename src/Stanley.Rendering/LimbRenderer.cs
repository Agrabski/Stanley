using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Rendering;

/// <summary>Draws an arm or a leg on its own (<see cref="LimbElement"/>, docs/faces-and-limbs.md): one filled, outlined shape, hand and all.</summary>
public static class LimbRenderer
{
    public static void Draw(SKCanvas canvas, LimbElement limb)
    {
        using var path = Outline(limb);
        if (limb.Style.Fill is { } fill)
        {
            using var paint = new SKPaint { Color = FigureGeometry.ToSk(fill), Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(path, paint);
        }
        if (limb.Style.Stroke is { } stroke && limb.Style.StrokeWidthMm > 0)
        {
            using var ink = Ink((float)limb.Style.StrokeWidthMm);
            ink.Color = FigureGeometry.ToSk(stroke);
            using var dash = LinePatterns.Apply(ink, limb.Style.Dash);
            canvas.DrawPath(path, ink);
        }
    }

    /// <summary>Whether <paramref name="point"/> (in the limb's own, unturned frame) is on the limb, or within <paramref name="tolerance"/> of it.</summary>
    public static bool Hits(LimbElement limb, Point2D point, double tolerance)
    {
        using var path = Outline(limb);
        var (x, y) = ((float)point.X, (float)point.Y);
        if (path.Contains(x, y))
            return true;
        var width = 2 * tolerance + (limb.Style.Stroke is null ? 0 : limb.Style.StrokeWidthMm);
        if (width <= 0)
            return false; // no outline to hit, and Skia makes no path of a line with no width
        using var paint = Ink((float)width);
        using var band = paint.GetFillPath(path);
        return band.Contains(x, y);
    }

    /// <summary>The whole limb as one outline. The caller disposes it.</summary>
    public static SKPath Outline(LimbElement limb) => FigureGeometry.LayerSkin(limb.Figure().Layer);

    private static SKPaint Ink(float width) => new()
    {
        Style = SKPaintStyle.Stroke,
        StrokeWidth = width,
        IsAntialias = true,
        StrokeCap = SKStrokeCap.Round,
        StrokeJoin = SKStrokeJoin.Round
    };
}

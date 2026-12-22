using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.ProjectModel.Issues;

/// <summary>A <see cref="SolidElement"/> as the ordinary flat shapes it's made of - both what the renderer draws and what "Convert to shapes" leaves, so the two can't differ.</summary>
public static class SolidElements
{
    /// <summary>
    /// The shapes, back to front, as the solid lies unturned: with a fill, the whole silhouette in
    /// the front's colour and each lighter or darker face over it; with an outline, the silhouette's
    /// line and each edge inside it.
    /// </summary>
    public static IReadOnlyList<ShapeElement> Shapes(SolidElement solid)
    {
        var drawing = SolidShapes.Draw(solid.Shape, solid.View, solid.Bounds);
        var ink = solid.Style with { Fill = null };
        var shapes = new List<ShapeElement>();
        ShapeElement Shape(IReadOnlyList<ShapeAnchor> anchors, bool closed, ShapeStyle style) => new(ElementId.New(), solid.Layer, anchors, closed, style);

        if (solid.Style.Fill is { } fill)
        {
            var paint = new ShapeStyle(Stroke: null, fill, solid.Style.StrokeWidthMm);
            shapes.Add(Shape(drawing.Outline, true, paint));
            shapes.AddRange(drawing.Faces.Select(face => Shape(face.Anchors, true, paint with { Fill = Shaded(fill, face.Shade) })));
        }
        // With neither fill nor outline there's still something there to convert, if nothing to see.
        if (ink.Stroke is not null || shapes.Count == 0)
        {
            shapes.Add(Shape(drawing.Outline, true, ink));
            shapes.AddRange(drawing.Edges.Select(edge => Shape(edge, false, ink)));
        }
        return shapes;
    }

    /// <summary><paramref name="color"/> mixed with white by <paramref name="shade"/> (up to 1), or with black (down to -1); its transparency is kept.</summary>
    public static ColorValue Shaded(ColorValue color, double shade)
    {
        var hex = color.Hex;
        string Channel(int at)
        {
            var value = Convert.ToInt32(hex[at..(at + 2)], 16);
            return ((int)Math.Round(shade >= 0 ? value + (255 - value) * shade : value * (1 + shade))).ToString("x2");
        }
        return shade == 0 ? color : ColorValue.FromHex($"#{Channel(1)}{Channel(3)}{Channel(5)}{hex[7..]}");
    }
}

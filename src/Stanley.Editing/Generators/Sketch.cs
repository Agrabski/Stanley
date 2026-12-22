using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing;

/// <summary>How a piece of a <see cref="Sketch"/> is inked.</summary>
internal enum Ink
{
    None,

    /// <summary>The drawing's outline.</summary>
    Line,

    /// <summary>Detail inside it: bark, bricks, glazing bars.</summary>
    Fine
}

/// <summary>
/// The paper a generator draws on, back to front, in units of its own with the ground at y = 0 (up
/// is negative). <see cref="ToShapes"/> then fits the finished drawing into a box on the page as
/// ordinary shapes.
/// </summary>
internal sealed class Sketch
{
    public static readonly ColorValue InkColor = ColorValue.FromHex("#1c1c1c");

    /// <summary>Shade: see-through, so it darkens whatever colour is under it and leaves the ink it overlaps black.</summary>
    public static readonly ColorValue Shade = ColorValue.FromHex("#1b1f4a38");

    /// <summary>Where light falls: a little white over the colour under it.</summary>
    public static readonly ColorValue Light = ColorValue.FromHex("#ffffff4d");

    private sealed record Piece(IReadOnlyList<ShapeAnchor> Anchors, bool Closed, ColorValue? Fill, Ink Ink);

    private readonly List<Piece> _pieces = [];

    /// <summary>The box around everything drawn so far.</summary>
    public Rect2D Bounds => Rect2D.Union(_pieces.Select(p => AnchorRing.CurveBounds(p.Anchors, p.Closed)));

    public void Closed(IReadOnlyList<ShapeAnchor> anchors, ColorValue? fill, Ink ink = Ink.Line)
    {
        if (anchors.Count > 2)
            _pieces.Add(new Piece(anchors, true, fill, ink));
    }

    public void Open(IReadOnlyList<ShapeAnchor> anchors, Ink ink = Ink.Fine)
    {
        if (anchors.Count > 1)
            _pieces.Add(new Piece(anchors, false, null, ink));
    }

    public void Polygon(ColorValue? fill, Ink ink, params Point2D[] corners) => Closed(corners.Select(AnchorRing.Corner).ToList(), fill, ink);

    public void Polyline(Ink ink, params Point2D[] points) => Open(points.Select(AnchorRing.Corner).ToList(), ink);

    public void Rect(double left, double top, double right, double bottom, ColorValue? fill, Ink ink = Ink.Line) =>
        Closed(AnchorRing.Rectangle(Rect2D.FromEdges(left, top, right, bottom)), fill, ink);

    public void Ellipse(double x, double y, double rx, double ry, ColorValue? fill, Ink ink = Ink.Line) =>
        Closed(AnchorRing.Ellipse(new Rect2D(x - rx, y - ry, 2 * rx, 2 * ry)), fill, ink);

    /// <summary>The drawing's pen at a given height on the page: a character's line (0.45 mm) for something as tall as one, finer when small and bolder when big, but never as much as the drawing itself changes.</summary>
    public static double PenMm(double heightMm) => Math.Clamp(0.45 * Math.Sqrt(Math.Max(heightMm, 0) / 60), 0.16, 0.8);

    /// <summary>The finished drawing stretched to fill <paramref name="box"/> (page millimetres), as ordinary shapes with ids that follow from <paramref name="group"/>'s, so redrawing it changes only the lines that differ.</summary>
    public IReadOnlyList<PanelElement> ToShapes(Rect2D box, ElementLayer layer, ElementId group)
    {
        var from = Bounds;
        var (sx, sy) = (box.Width / Math.Max(from.Width, 1e-9), box.Height / Math.Max(from.Height, 1e-9));
        var pen = PenMm(box.Height);
        // A hundredth of a millimetre is far finer than any printer, and keeps the file readable.
        Point2D Map(Point2D p) => new(Math.Round(box.Left + (p.X - from.Left) * sx, 2), Math.Round(box.Top + (p.Y - from.Top) * sy, 2));
        return _pieces.Select((piece, i) => (PanelElement)new ShapeElement(
            ElementId.FromValue($"{group.Value}_{i}"),
            layer,
            piece.Anchors.Select(a => a with { Point = Map(a.Point), InHandle = Map(a.InHandle), OutHandle = Map(a.OutHandle) }).ToList(),
            piece.Closed,
            new ShapeStyle(piece.Ink == Ink.None ? null : InkColor, piece.Fill, Math.Round(piece.Ink == Ink.Fine ? pen * 0.6 : pen, 3)))).ToList();
    }

    // ---------------------------------------------------------------- colours

    /// <summary><paramref name="a"/> with <paramref name="amount"/> (0..1) of <paramref name="b"/> mixed in.</summary>
    public static ColorValue Mix(ColorValue a, ColorValue b, double amount)
    {
        int Channel(int at)
        {
            var (from, to) = (Convert.ToInt32(a.Hex[at..(at + 2)], 16), Convert.ToInt32(b.Hex[at..(at + 2)], 16));
            return (int)Math.Round(from + (to - from) * amount);
        }
        return ColorValue.FromHex($"#{Channel(1):x2}{Channel(3):x2}{Channel(5):x2}");
    }

    public static ColorValue Darker(ColorValue color, double amount = 0.2) => Mix(color, ColorValue.FromHex("#10142e"), amount);

    public static ColorValue Lighter(ColorValue color, double amount = 0.3) => Mix(color, ColorValue.FromHex("#fffdf0"), amount);
}

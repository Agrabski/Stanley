namespace Stanley.ProjectModel.Geometry;

/// <summary>
/// A rectangle turned <paramref name="Rotation"/> degrees clockwise about its own centre - the
/// frame of anything on a page that can be rotated (docs/rotation.md). <paramref name="Rect"/>
/// is the frame as it would lie unturned; <see cref="ToLocal"/> takes a page point into it, so
/// everything written for upright boxes (hit tests, resizing by an edge) works on a turned one.
/// </summary>
public readonly record struct RotatedRect(Rect2D Rect, double Rotation)
{
    public Point2D Centre => new(Rect.MidX, Rect.MidY);

    /// <summary>A point of the unturned frame, where the turn puts it.</summary>
    public Point2D ToPage(Point2D local) => Rotate(local, Centre, Rotation);

    /// <summary>A page point in the unturned frame - the inverse of <see cref="ToPage"/>.</summary>
    public Point2D ToLocal(Point2D page) => Rotate(page, Centre, -Rotation);

    /// <summary>The smallest upright rectangle the turned one fits in.</summary>
    public Rect2D Bounds => BoundsAbout(Rect, Centre, Rotation);

    /// <summary>The smallest upright rectangle around <paramref name="rect"/> turned about <paramref name="centre"/>.</summary>
    public static Rect2D BoundsAbout(Rect2D rect, Point2D centre, double degrees)
    {
        if (degrees == 0)
            return rect;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var corner in (ReadOnlySpan<Point2D>)[new(rect.Left, rect.Top), new(rect.Right, rect.Top), new(rect.Right, rect.Bottom), new(rect.Left, rect.Bottom)])
        {
            var p = Rotate(corner, centre, degrees);
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return Rect2D.FromEdges(minX, minY, maxX, maxY);
    }

    /// <summary><paramref name="point"/> turned clockwise (as seen on the page, where y runs down) about <paramref name="centre"/>.</summary>
    public static Point2D Rotate(Point2D point, Point2D centre, double degrees)
    {
        if (degrees == 0)
            return point;
        var (sin, cos) = SinCos(degrees);
        var (x, y) = (point.X - centre.X, point.Y - centre.Y);
        return new Point2D(centre.X + x * cos - y * sin, centre.Y + x * sin + y * cos);
    }

    /// <summary>The sine and cosine of an angle in degrees, exact at the right angles, so a quarter turn leaves no rounding dust.</summary>
    public static (double Sin, double Cos) SinCos(double degrees) => (degrees % 360) switch
    {
        0 => (0, 1),
        90 or -270 => (1, 0),
        180 or -180 => (0, -1),
        270 or -90 => (-1, 0),
        _ => Math.SinCos(degrees * Math.PI / 180)
    };

    /// <summary>An angle as it's stored: from -180 to 180, without rounding dust. Anything that isn't a number is no turn at all.</summary>
    public static double Normalize(double degrees)
    {
        if (!double.IsFinite(degrees))
            return 0;
        var turned = Math.Round(degrees % 360, 4);
        return turned > 180 ? turned - 360 : turned < -180 ? turned + 360 : turned == 0 ? 0 : turned;
    }
}

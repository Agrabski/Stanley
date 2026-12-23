using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Rendering;

/// <summary>
/// Draws a panel's free elements - shapes, text and pictures - in page space
/// (millimetres), and answers "is this point on it" for the editor. No data ownership, no
/// mutable state.
/// </summary>
public static class ElementRenderer
{
    /// <summary>Space between a text box's edge and its text, as a fraction of the letter size (boxed text only - bare text runs to its bounds).</summary>
    public const double BoxPaddingFraction = 0.45;

    /// <summary>A sound effect's letter outline, as a fraction of the letter size.</summary>
    public const float OutlineFraction = 0.16f;

    /// <param name="pictures">The comic's pictures by file name (<see cref="PictureElement.ArtFileName"/>); a picture missing from them draws as a placeholder.</param>
    /// <param name="panelBounds">The box of the panel the element is in: how far speed lines reach, so they're at full thickness where they leave the panel. Null measures the canvas's clip instead.</param>
    public static void Draw(SKCanvas canvas, PanelElement element, bool drawText = true, IReadOnlyDictionary<string, ArtFile>? pictures = null, Rect2D? panelBounds = null)
    {
        if (element.Rotation == 0)
        {
            DrawUnturned(canvas, element, drawText, pictures, panelBounds);
            return;
        }
        var middle = PanelElements.Frame(element).Centre;
        canvas.Save();
        canvas.RotateDegrees((float)element.Rotation, (float)middle.X, (float)middle.Y);
        // The panel as the turned element sees it: speed lines in a turned group still reach its edges.
        DrawUnturned(canvas, element, drawText, pictures, panelBounds is { } panel ? RotatedRect.BoundsAbout(panel, middle, -element.Rotation) : null);
        canvas.Restore();
    }

    private static void DrawUnturned(SKCanvas canvas, PanelElement element, bool drawText, IReadOnlyDictionary<string, ArtFile>? pictures, Rect2D? panelBounds)
    {
        switch (element)
        {
            case ShapeElement shape:
                DrawShape(canvas, shape);
                break;
            case TextElement text:
                DrawText(canvas, text, drawText);
                break;
            case PictureElement picture:
                PictureRenderer.Draw(canvas, pictures?.GetValueOrDefault(picture.ArtFileName), picture.Bounds, cover: false);
                break;
            case SpeedLinesElement speedLines:
                DrawSpeedLines(canvas, speedLines, panelBounds);
                break;
            case SolidElement solid:
                foreach (var part in SolidElements.Shapes(solid))
                    DrawShape(canvas, part);
                break;
            case GroupElement group:
                foreach (var child in group.Children)
                    Draw(canvas, child, drawText, pictures, panelBounds);
                break;
            case FaceElement face:
                FaceRenderer.Draw(canvas, face);
                break;
            case LimbElement limb:
                LimbRenderer.Draw(canvas, limb);
                break;
        }
    }

    // ---------------------------------------------------------------- shapes

    /// <summary>A shape's path: a closed ring, or an open line from the first anchor to the last (a single anchor is a dot).</summary>
    public static SKPath ShapePath(ShapeElement shape)
    {
        var anchors = shape.Anchors;
        if (anchors.Count == 0)
            return new SKPath();
        if (shape.Closed && anchors.Count > 2)
            return AnchorRingPath.ToSkPath(anchors);

        using var builder = new SKPathBuilder();
        builder.MoveTo(AnchorRingPath.ToSk(anchors[0].Point));
        if (anchors.Count == 1)
            builder.LineTo(AnchorRingPath.ToSk(anchors[0].Point));
        for (var i = 0; i + 1 < anchors.Count; i++)
            builder.CubicTo(AnchorRingPath.ToSk(anchors[i].OutHandle), AnchorRingPath.ToSk(anchors[i + 1].InHandle), AnchorRingPath.ToSk(anchors[i + 1].Point));
        return builder.Detach();
    }

    public static void DrawShape(SKCanvas canvas, ShapeElement shape)
    {
        using var path = ShapePath(shape);
        if (shape.Closed && shape.Style.Fill is { } fill)
        {
            using var fillPaint = new SKPaint { Color = FigureGeometry.ToSk(fill), Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(path, fillPaint);
        }
        if (shape.Style.Stroke is { } stroke && shape.Style.StrokeWidthMm > 0)
        {
            using var strokePaint = StrokePaint(shape, (float)shape.Style.StrokeWidthMm);
            strokePaint.Color = FigureGeometry.ToSk(stroke);
            using var dash = LinePatterns.Apply(strokePaint, shape.Style.Dash);
            canvas.DrawPath(path, strokePaint);
        }
    }

    /// <summary>Lines and freehand strokes end round, like ink; closed shapes keep crisp corners.</summary>
    private static SKPaint StrokePaint(ShapeElement shape, float width) => new()
    {
        Style = SKPaintStyle.Stroke,
        StrokeWidth = width,
        IsAntialias = true,
        StrokeCap = shape.Closed ? SKStrokeCap.Butt : SKStrokeCap.Round,
        StrokeJoin = shape.Closed ? SKStrokeJoin.Miter : SKStrokeJoin.Round
    };

    // ---------------------------------------------------------------- text

    /// <summary>Space between the box's edge and the text: some for a boxed caption, none for bare text.</summary>
    public static double Padding(TextElement text) =>
        text.Style.BoxFill is null && text.Style.BoxStroke is null ? 0 : text.Style.FontSizeMm * BoxPaddingFraction;

    /// <summary>Where the lettering is laid out (the bounds less padding), so an editor can put a text box exactly where it goes.</summary>
    public static Rect2D TextArea(TextElement text)
    {
        var b = text.Bounds;
        var pad = Math.Min(Padding(text), Math.Min(b.Width, b.Height) / 2);
        return new Rect2D(b.Left + pad, b.Top + pad, b.Width - 2 * pad, b.Height - 2 * pad);
    }

    /// <summary>How tall the element's bounds must be to fit its text, at its width and letter size, without shrinking.</summary>
    public static double NeededHeight(TextElement text)
    {
        var area = TextArea(text);
        using var font = Lettering.Font((float)text.Style.FontSizeMm, text.Style.Bold, text.Style.Italic, text.Style.FontFamily);
        using var paint = new SKPaint { IsAntialias = true };
        using var styled = Styled(text, (float)text.Style.FontSizeMm);
        if (styled is not null)
            return Math.Max(1, styled.Wrap(paint, (float)Math.Max(area.Width, 0.1)).Count) * styled.Spacing + 2 * Padding(text);
        var lines = Lettering.Wrap(text.Text, font, paint, (float)Math.Max(area.Width, 0.1));
        return Math.Max(1, lines.Count) * font.Spacing + 2 * Padding(text);
    }

    /// <summary>
    /// The smallest box that holds the text at its letter size with only the line breaks typed
    /// into it - or, where a line is longer than <paramref name="maxWidth"/> (its panel's), with
    /// that line wrapped. Its box's own width isn't looked at.
    /// </summary>
    public static (double Width, double Height) NeededSize(TextElement text, double maxWidth)
    {
        // A hair to spare (and half a percent, as for a bubble), so neither this renderer nor the
        // inline editor can round the widest line over the edge - docs/inline-text-editing.md §3.
        const double slack = 0.05;
        var padding = 2 * Padding(text);
        using var font = Lettering.Font((float)text.Style.FontSizeMm, text.Style.Bold, text.Style.Italic, text.Style.FontFamily);
        using var paint = new SKPaint { IsAntialias = true };
        using var measurer = new Lettering.Measurer(font);
        using var styled = Styled(text, (float)text.Style.FontSizeMm);
        if (styled is not null)
        {
            var styledLines = styled.Wrap(paint, (float)Math.Max((maxWidth - padding - slack) / 1.005, 0.1));
            return (styledLines.Max(line => line.Width) * 1.005 + padding + slack, Math.Max(1, styledLines.Count) * styled.Spacing + padding);
        }
        var lines = Lettering.Wrap(text.Text, font, paint, (float)Math.Max((maxWidth - padding - slack) / 1.005, 0.1));
        var widest = lines.Count == 0 ? 0 : lines.Max(line => measurer.Width(line, paint));
        return (widest * 1.005 + padding + slack, Math.Max(1, lines.Count) * font.Spacing + padding);
    }

    /// <summary>The text's lettering when a word in it is stressed (<see cref="TextElement.Emphasis"/>); null when it's all one face.</summary>
    private static StyledLettering? Styled(TextElement text, float fontSize) =>
        StyledLettering.For(text.Text, text.Emphasis, fontSize, text.Style.Bold, text.Style.Italic, text.Style.FontFamily);

    public static void DrawText(SKCanvas canvas, TextElement text, bool drawText = true)
    {
        var bounds = ToSk(text.Bounds);
        if (text.Style.BoxFill is { } boxFill)
        {
            using var fill = new SKPaint { Color = FigureGeometry.ToSk(boxFill), Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawRect(bounds, fill);
        }
        if (text.Style.BoxStroke is { } boxStroke && text.Style.BoxStrokeWidthMm > 0)
        {
            using var stroke = new SKPaint { Color = FigureGeometry.ToSk(boxStroke), Style = SKPaintStyle.Stroke, StrokeWidth = (float)text.Style.BoxStrokeWidthMm, IsAntialias = true };
            using var dash = LinePatterns.Apply(stroke, text.Style.BoxDash);
            canvas.DrawRect(bounds, stroke);
        }

        if (!drawText || string.IsNullOrWhiteSpace(text.Text))
            return;

        var area = TextArea(text);
        if (area.Width <= 0 || area.Height <= 0)
            return;

        var fontSize = (float)text.Style.FontSizeMm;
        using var font = Lettering.Font(fontSize, text.Style.Bold, text.Style.Italic, text.Style.FontFamily);
        // Hollow letters (no fill) still need a paint to measure with; they just aren't filled.
        using var paint = new SKPaint { Color = text.Style.Color is { } letters ? FigureGeometry.ToSk(letters) : SKColors.Transparent, IsAntialias = true };
        var maxWidth = (float)area.Width;
        if (Styled(text, fontSize) is { } styled)
        {
            DrawStyledText(canvas, text, styled, area, paint);
            return;
        }
        var lines = Lettering.Wrap(text.Text, font, paint, maxWidth);

        // Shrink to fit rather than spill out of the box: typing normally grows the box first
        // (TextEditing.GrowToFit), so this only bites when a box was dragged smaller than its
        // text by hand. A bubble, by contrast, never shrinks its lettering - see BubbleEditing.GrowToFit.
        var totalHeight = font.Spacing * lines.Count;
        if (totalHeight > area.Height && lines.Count > 0)
        {
            font.Size = Math.Max(fontSize * (float)area.Height / totalHeight, fontSize / 3);
            lines = Lettering.Wrap(text.Text, font, paint, maxWidth);
            totalHeight = font.Spacing * lines.Count;
        }

        var (x, align) = text.Style.Align switch
        {
            TextAlign.Left => ((float)area.Left, SKTextAlign.Left),
            TextAlign.Right => ((float)area.Right, SKTextAlign.Right),
            _ => ((float)area.MidX, SKTextAlign.Center)
        };
        var startY = (float)area.MidY - totalHeight / 2 - font.Metrics.Ascent;

        using var outline = text.Style.Outline is { } outlineColor
            ? new SKPaint
            {
                Color = FigureGeometry.ToSk(outlineColor),
                Style = SKPaintStyle.Stroke,
                // In proportion to the letters unless a weight was picked; shrunk along with them when the text shrinks to fit.
                StrokeWidth = (float)(text.Style.OutlineWidthMm ?? fontSize * OutlineFraction) * font.Size / fontSize,
                StrokeJoin = SKStrokeJoin.Round,
                IsAntialias = true
            }
            : null;
        if (text.Style.Bend != 0)
        {
            BentText.Draw(canvas, lines, font, text.Style.Color is null ? null : paint, outline, area, startY, text.Style.Align, text.Style.Bend);
            return;
        }
        for (var i = 0; i < lines.Count; i++)
        {
            var y = startY + font.Spacing * i;
            if (outline != null)
                canvas.DrawText(lines[i], x, y, align, font, outline);
            if (text.Style.Color is not null)
                canvas.DrawText(lines[i], x, y, align, font, paint);
        }
    }

    /// <summary><see cref="DrawText"/>'s lettering for a text with a stressed word in it: the same shrink-to-fit, line-up and outline, each line a row of runs in their own faces.</summary>
    private static void DrawStyledText(SKCanvas canvas, TextElement text, StyledLettering styled, Rect2D area, SKPaint paint)
    {
        var fontSize = styled.Size;
        var maxWidth = (float)area.Width;
        try
        {
            var lines = styled.Wrap(paint, maxWidth);
            var totalHeight = styled.Spacing * lines.Count;
            if (totalHeight > area.Height && lines.Count > 0)
            {
                var shrunk = styled.Resized(Math.Max(fontSize * (float)area.Height / totalHeight, fontSize / 3));
                styled.Dispose();
                styled = shrunk;
                lines = styled.Wrap(paint, maxWidth);
                totalHeight = styled.Spacing * lines.Count;
            }

            var (x, align) = text.Style.Align switch
            {
                TextAlign.Left => ((float)area.Left, SKTextAlign.Left),
                TextAlign.Right => ((float)area.Right, SKTextAlign.Right),
                _ => ((float)area.MidX, SKTextAlign.Center)
            };
            var startY = (float)area.MidY - totalHeight / 2 - styled.Ascent;

            using var outline = text.Style.Outline is { } outlineColor
                ? new SKPaint
                {
                    Color = FigureGeometry.ToSk(outlineColor),
                    Style = SKPaintStyle.Stroke,
                    StrokeWidth = (float)(text.Style.OutlineWidthMm ?? fontSize * OutlineFraction) * styled.Size / fontSize,
                    StrokeJoin = SKStrokeJoin.Round,
                    IsAntialias = true
                }
                : null;
            for (var i = 0; i < lines.Count; i++)
            {
                var y = startY + styled.Spacing * i;
                if (outline != null)
                    styled.Draw(canvas, lines[i], x, y, align, outline);
                if (text.Style.Color is not null)
                    styled.Draw(canvas, lines[i], x, y, align, paint);
            }
        }
        finally
        {
            styled.Dispose();
        }
    }

    // ---------------------------------------------------------------- speed lines

    /// <summary>How far past the focus ellipse a wedge's tip sits at minimum, and how much further <see cref="SpeedLinesStyle.Jitter"/> can push it - a fraction of the ellipse's own radius in that direction.</summary>
    private const double SpeedLinesMinGapFraction = 0.04;
    private const double SpeedLinesJitterGapFraction = 0.5;

    /// <summary>How far a wedge's wide end reaches, as a multiple of the focus ellipse's own size - the floor for when the canvas has no clip to measure against (a bare test canvas, say).</summary>
    private const double SpeedLinesReachMultiplier = 30;

    /// <summary>Slack past the clip's farthest corner, so a wedge clears the panel edge with room to spare rather than exactly grazing it.</summary>
    private const double SpeedLinesClipSlack = 1.15;

    /// <summary>
    /// A burst of filled, tapered wedges: each one's tip sits just outside the focus ellipse
    /// at its angle, its wide end far enough out to clear every edge of the panel (the
    /// panel's own clip, already on <paramref name="canvas"/>, then cuts it off there). Angles,
    /// gaps and widths are jittered, but deterministically from <see cref="SpeedLinesStyle.Seed"/> -
    /// a hand-rolled hash, not <see cref="Random"/>, so the same seed draws the same burst on
    /// every platform.
    /// </summary>
    public static void DrawSpeedLines(SKCanvas canvas, SpeedLinesElement speedLines, Rect2D? panelBounds = null)
    {
        var style = speedLines.Style;
        var count = Math.Max(0, style.Count);
        if (count == 0)
            return;

        var cx = speedLines.Focus.MidX;
        var cy = speedLines.Focus.MidY;
        var rx = Math.Max(speedLines.Focus.Width / 2, 1e-6);
        var ry = Math.Max(speedLines.Focus.Height / 2, 1e-6);
        var jitter = Math.Clamp(style.Jitter, 0, 1);
        var halfWidth = Math.Max(style.WidthMm, 0) / 2;
        var outer = panelBounds is { Width: > 0, Height: > 0 } box
            ? FarthestCorner(cx, cy, box.Left, box.Top, box.Right, box.Bottom) * SpeedLinesPanelSlack
            : SpeedLinesOuterReach(canvas, cx, cy, Math.Max(rx, ry));
        var spacing = 2 * Math.PI / count;

        using var paint = new SKPaint { Color = FigureGeometry.ToSk(style.Color), Style = SKPaintStyle.Fill, IsAntialias = true };
        using var builder = new SKPathBuilder();
        for (var i = 0; i < count; i++)
        {
            var angle = i * spacing + (SpeedLinesHash01(style.Seed, i, 0) - 0.5) * spacing * jitter;
            var dx = Math.Cos(angle);
            var dy = Math.Sin(angle);

            // The ellipse's own radius in this direction: the wedge's tip never sits inside it.
            var radius = rx * ry / Math.Sqrt(ry * ry * dx * dx + rx * rx * dy * dy);
            var gap = radius * (SpeedLinesMinGapFraction + SpeedLinesJitterGapFraction * jitter * SpeedLinesHash01(style.Seed, i, 1));
            var inner = radius + gap;

            var half = Math.Max(halfWidth * (1 + jitter * (SpeedLinesHash01(style.Seed, i, 2) - 0.5)), 0);
            var px = -dy;
            var py = dx;
            var baseX = cx + dx * outer;
            var baseY = cy + dy * outer;

            builder.MoveTo((float)(cx + dx * inner), (float)(cy + dy * inner));
            builder.LineTo((float)(baseX + px * half), (float)(baseY + py * half));
            builder.LineTo((float)(baseX - px * half), (float)(baseY - py * half));
            builder.Close();
        }
        using var path = builder.Detach();
        canvas.DrawPath(path, paint);
    }

    /// <summary>How far out a wedge needs to reach from (<paramref name="cx"/>, <paramref name="cy"/>) to clear whatever's clipping <paramref name="canvas"/> - its farthest clip corner, with slack - or a generous multiple of <paramref name="focusRadius"/> when there's no usable clip to measure.</summary>
    private static double SpeedLinesOuterReach(SKCanvas canvas, double cx, double cy, double focusRadius)
    {
        var clip = canvas.LocalClipBounds;
        return clip is { Width: > 0, Height: > 0 } && clip.Width < 1e6 && clip.Height < 1e6
            ? FarthestCorner(cx, cy, clip.Left, clip.Top, clip.Right, clip.Bottom) * SpeedLinesClipSlack
            : focusRadius * SpeedLinesReachMultiplier;
    }

    /// <summary>How far (from its centre) a wedge's wide end sits past the panel's farthest corner: just outside, so each line is at full thickness where it leaves the frame.</summary>
    private const double SpeedLinesPanelSlack = 1.02;

    private static double FarthestCorner(double cx, double cy, double left, double top, double right, double bottom)
    {
        var dx = Math.Max(Math.Abs(cx - left), Math.Abs(cx - right));
        var dy = Math.Max(Math.Abs(cy - top), Math.Abs(cy - bottom));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>A deterministic pseudo-random number in [0, 1) - a small hash/mix, not <see cref="Random"/>, so the same (seed, index, salt) always gives the same value, identically on every platform.</summary>
    private static double SpeedLinesHash01(int seed, int index, int salt)
    {
        unchecked
        {
            var h = (uint)(seed * 374761393 + index * 668265263 + salt * 2654435761 + 1);
            h = (h ^ (h >> 15)) * 2246822519;
            h = (h ^ (h >> 13)) * 3266489917;
            h ^= h >> 16;
            return h / 4294967296.0;
        }
    }

    // ---------------------------------------------------------------- hit testing

    /// <summary>
    /// Whether <paramref name="point"/> (page mm) is on the element, within
    /// <paramref name="tolerance"/> (mm) of its outline: a filled shape anywhere inside, an
    /// unfilled one or a line only along its stroke (you can see - and click - through it),
    /// text and pictures anywhere in their box.
    /// </summary>
    public static bool Hits(PanelElement element, Point2D point, double tolerance)
    {
        if (element.Rotation != 0)
            point = PanelElements.Frame(element).ToLocal(point);
        switch (element)
        {
            case ShapeElement shape:
                using (var path = ShapePath(shape))
                {
                    if (shape.Closed && shape.Style.Fill is not null && path.Contains((float)point.X, (float)point.Y))
                        return true;
                    var width = (shape.Style.Stroke is null ? 0 : shape.Style.StrokeWidthMm) + 2 * tolerance;
                    if (width <= 0)
                        return false; // no outline to hit, and Skia makes no path of a line with no width
                    using var paint = StrokePaint(shape, (float)width);
                    paint.StrokeCap = SKStrokeCap.Round;
                    paint.StrokeJoin = SKStrokeJoin.Round;
                    using var band = paint.GetFillPath(path);
                    return band.Contains((float)point.X, (float)point.Y);
                }
            case SolidElement solid:
                return SolidElements.Shapes(solid).Any(part => Hits(part, point, tolerance));
            case LimbElement limb:
                return LimbRenderer.Hits(limb, point, tolerance);
            case TextElement or PictureElement or FaceElement:
                var b = PanelElements.Bounds(element);
                return point.X >= b.Left - tolerance && point.X <= b.Right + tolerance && point.Y >= b.Top - tolerance && point.Y <= b.Bottom + tolerance;
            case GroupElement:
                var gb = PanelElements.Bounds(element);
                return point.X >= gb.Left - tolerance && point.X <= gb.Right + tolerance && point.Y >= gb.Top - tolerance && point.Y <= gb.Bottom + tolerance;
            case SpeedLinesElement speedLines:
                // Only the clear ellipse in the middle is clickable - the lines themselves cover
                // the whole panel, and would otherwise swallow clicks meant for what's under them.
                var rx = speedLines.Focus.Width / 2 + tolerance;
                var ry = speedLines.Focus.Height / 2 + tolerance;
                if (rx <= 0 || ry <= 0)
                    return false;
                var nx = (point.X - speedLines.Focus.MidX) / rx;
                var ny = (point.Y - speedLines.Focus.MidY) / ry;
                return nx * nx + ny * ny <= 1;
            default:
                return false;
        }
    }

    private static SKRect ToSk(Rect2D r) => new((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom);
}

/// <summary>Word's line "Dashes" as Skia dash patterns, scaled to the line's thickness so a thick dotted line has fat, round dots.</summary>
public static class LinePatterns
{
    /// <summary>The on/off lengths of <paramref name="dash"/> for a line <paramref name="width"/> thick, or null for a solid line.</summary>
    public static float[]? Intervals(LineDash dash, float width) => dash switch
    {
        // A zero-length "on" with round caps draws a dot the line's width across.
        LineDash.RoundDot => [0.001f, 2 * width],
        LineDash.SquareDot => [width, width],
        LineDash.Dash => [4 * width, 3 * width],
        LineDash.DashDot => [4 * width, 3 * width, width, 3 * width],
        LineDash.LongDash => [8 * width, 3 * width],
        LineDash.LongDashDot => [8 * width, 3 * width, width, 3 * width],
        _ => null
    };

    /// <summary>Gives <paramref name="paint"/> the dash pattern - with round caps for round dots, flat ones for everything else so round ends don't eat into the gaps, as in Word; the returned effect must outlive the drawing - dispose it after.</summary>
    public static SKPathEffect? Apply(SKPaint paint, LineDash dash)
    {
        if (Intervals(dash, Math.Max(paint.StrokeWidth, 0.01f)) is not { } intervals)
            return null;
        paint.StrokeCap = dash == LineDash.RoundDot ? SKStrokeCap.Round : SKStrokeCap.Butt;
        var effect = SKPathEffect.CreateDash(intervals, 0);
        paint.PathEffect = effect;
        return effect;
    }
}

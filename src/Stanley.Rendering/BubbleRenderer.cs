using SkiaSharp;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;

namespace Stanley.Rendering;

/// <summary>Turns a <see cref="Bubble"/> into pixels: outline unioned with every tail's own polygon, then fill/stroke/text. No data ownership, no mutable state.</summary>
public static class BubbleRenderer
{
    /// <param name="tailBaseHalfWidth">In the same units as the bubble's coordinates - the default suits pixel-space bubbles; a page in millimetres wants a few units.</param>
    public static SKPath BuildRenderPath(Bubble bubble, float tailBaseHalfWidth = 16f)
    {
        var current = AnchorRingPath.ToSkPath(bubble.Shape.Anchors);
        foreach (var tail in bubble.Tails)
        {
            using var tailPath = TailPath.Generate(tail, bubble.Shape, tailBaseHalfWidth);
            var next = current.Op(tailPath, SKPathOp.Union);
            current.Dispose();
            current = next;
        }
        return current;
    }

    /// <summary>
    /// The one outline of a run of joined bubbles (<see cref="Bubble.JoinedTo"/>): every member's
    /// own outline and tails, and the necks between them, unioned - so no line crosses a neck
    /// or the overlap of two bubbles pushed together.
    /// </summary>
    public static SKPath BuildJoinedPath(IReadOnlyList<Bubble> bubbles, IReadOnlyList<int> group, float tailBaseHalfWidth = 16f)
    {
        var current = new SKPath();
        void Add(SKPath part)
        {
            var next = current.Op(part, SKPathOp.Union);
            // A union Skia can't work out leaves what there was, rather than nothing at all.
            if (next is null)
                return;
            current.Dispose();
            current = next;
        }

        foreach (var index in group)
        {
            using var own = BuildRenderPath(bubbles[index], tailBaseHalfWidth);
            Add(own);
        }
        foreach (var (from, to) in BubbleJoins.Necks(bubbles, group))
        {
            var neck = BubbleJoins.Neck(bubbles[from], bubbles[to]);
            if (neck.Count == 0)
                continue;
            using var builder = new SKPathBuilder();
            builder.MoveTo(AnchorRingPath.ToSk(neck[0]));
            for (var i = 1; i < neck.Count; i++)
                builder.LineTo(AnchorRingPath.ToSk(neck[i]));
            builder.Close();
            using var band = builder.Detach();
            Add(band);
        }
        return current;
    }

    /// <summary>
    /// Draws the bubble at <paramref name="index"/> of a panel's <paramref name="bubbles"/> as
    /// its place in the panel's stack comes up. One on its own is just <see cref="Draw"/>. A run
    /// of joined ones (docs/bubble-styles.md §4) is drawn whole - one outline, in the first
    /// one's fill and line, then everyone's words - when its first bubble comes up, and not
    /// again for the others.
    /// </summary>
    public static void DrawInPanel(
        SKCanvas canvas,
        IReadOnlyList<Bubble> bubbles,
        int index,
        SKColor strokeColor,
        float strokeWidth = 3f,
        float fontSize = 18f,
        float tailBaseHalfWidth = 16f)
    {
        var group = BubbleJoins.Group(bubbles, index);
        if (group.Count <= 1)
        {
            Draw(canvas, bubbles[index], FillOf(bubbles[index]), strokeColor, strokeWidth, fontSize, tailBaseHalfWidth);
            return;
        }
        if (group[0] != index)
            return;

        var lead = bubbles[index];
        using var path = BuildJoinedPath(bubbles, group, tailBaseHalfWidth);
        DrawOutline(canvas, path, lead.Style, FillOf(lead), strokeColor, strokeWidth);
        foreach (var member in group)
        {
            if (!string.IsNullOrWhiteSpace(bubbles[member].Text))
                BubbleTextRenderer.Draw(canvas, bubbles[member], fontSize);
        }
    }

    /// <summary>The colour inside a bubble: its own, or its style's (white; a caption's pale yellow).</summary>
    public static SKColor FillOf(Bubble bubble) => FigureGeometry.ToSk(bubble.Fill ?? BubbleStylePresets.DefaultFill(bubble.Style));

    private static void DrawOutline(SKCanvas canvas, SKPath path, BubbleStylePreset style, SKColor fillColor, SKColor strokeColor, float strokeWidth)
    {
        using var fillPaint = new SKPaint { Color = fillColor, Style = SKPaintStyle.Fill, IsAntialias = true };
        using var strokePaint = new SKPaint
        {
            Color = strokeColor,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeWidth,
            IsAntialias = true
        };
        if (BubbleStylePresets.UsesDashedStroke(style))
            strokePaint.PathEffect = SKPathEffect.CreateDash([strokeWidth * 3.3f, strokeWidth * 2.7f], 0);

        canvas.DrawPath(path, fillPaint);
        canvas.DrawPath(path, strokePaint);
    }

    /// <summary>Stroke width, font size and tail width are all in the bubble's own coordinate units, so a millimetre-space page passes millimetre values and lets the canvas transform handle zoom.</summary>
    public static void Draw(
        SKCanvas canvas,
        Bubble bubble,
        SKColor fillColor,
        SKColor strokeColor,
        float strokeWidth = 3f,
        float fontSize = 18f,
        float tailBaseHalfWidth = 16f)
    {
        using var path = BuildRenderPath(bubble, tailBaseHalfWidth);
        DrawOutline(canvas, path, bubble.Style, fillColor, strokeColor, strokeWidth);

        if (!string.IsNullOrWhiteSpace(bubble.Text))
            BubbleTextRenderer.Draw(canvas, bubble, fontSize);
    }
}

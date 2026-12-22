using System.Globalization;
using SkiaSharp;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Rendering;

/// <summary>
/// Lettering arched along a curve - a sound effect's BOOM (<see cref="TextStyle.Bend"/>,
/// docs/bubble-styles.md §5). It only places letters: <see cref="ElementRenderer.DrawText"/>
/// has already wrapped the lines, sized the font and worked out where the straight text would
/// sit, and hands all of that over, so bent and straight text break and measure the same.
/// <para>
/// Every line runs along a circle's arc, the lines sharing one centre so they stay the same
/// distance apart all the way along. The arc is the one through the ends of the text area's
/// width that rises <c>bend x width</c> in the middle; the block's middle line keeps its
/// middle half that much above where it was straight and its ends half that much below, so
/// the lettering stays centred on its box as it bends. Each letter stands square on the arc,
/// as far along it from the middle as it was from the middle of the straight line.
/// </para>
/// </summary>
public static class BentText
{
    /// <summary>Where one letter (or other piece of a line drawn in one go) goes: the middle of its baseline, and how far it's turned, clockwise in degrees.</summary>
    public readonly record struct Placed(string Text, SKPoint At, float Degrees);

    /// <summary>
    /// Draws <paramref name="lines"/> along their arcs. <paramref name="startY"/> is the first
    /// line's baseline were it straight, <paramref name="area"/> the box the text is laid out
    /// in. The outline goes under the fill, letter by letter, as for straight text.
    /// </summary>
    public static void Draw(SKCanvas canvas, IReadOnlyList<string> lines, SKFont font, SKPaint? fill, SKPaint? outline, Rect2D area, float startY, TextAlign align, double bend)
    {
        using var measurePaint = new SKPaint { IsAntialias = true };
        var placed = Layout(lines, font, measurePaint, area, startY, align, bend);
        // All the outlines first: a heavy one would otherwise cover the letter before it.
        foreach (var paint in new[] { outline, fill })
        {
            if (paint is null)
                continue;
            foreach (var letter in placed)
            {
                canvas.Save();
                canvas.Translate(letter.At);
                canvas.RotateDegrees(letter.Degrees);
                canvas.DrawText(letter.Text, 0, 0, SKTextAlign.Center, font, paint);
                canvas.Restore();
            }
        }
    }

    /// <summary>Every letter of <paramref name="lines"/> with its place on its line's arc (spaces left out).</summary>
    public static IReadOnlyList<Placed> Layout(IReadOnlyList<string> lines, SKFont font, SKPaint paint, Rect2D area, float startY, TextAlign align, double bend)
    {
        var placed = new List<Placed>();
        var width = area.Width;
        var rise = Math.Clamp(bend, -TextStyle.MaxBend, TextStyle.MaxBend) * width;
        if (width <= 0 || Math.Abs(rise) < 1e-9)
            return placed;

        // The circle through the chord's ends and a point `rise` off its middle.
        var radius = (width * width / 4 + rise * rise) / (2 * Math.Abs(rise));
        var up = rise > 0 ? 1 : -1;
        // The straight baseline of the block's middle; its arc's top is rise/2 above it (or below, sagging).
        var middleY = startY + font.Spacing * (lines.Count - 1) / 2.0;
        var centre = new Point2D(area.MidX, middleY - rise / 2 + up * radius);

        using var measurer = new Lettering.Measurer(font);
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0)
                continue;
            // Lines further from the centre run along bigger circles: an arched block's top line, a sagging one's bottom.
            var lineRadius = Math.Max(radius - up * (startY + font.Spacing * i - middleY), font.Size * 0.5);
            var lineWidth = measurer.Width(line, paint);
            var start = align switch
            {
                TextAlign.Left => area.Left,
                TextAlign.Right => area.Right - lineWidth,
                _ => area.MidX - lineWidth / 2.0
            };

            var before = 0f;
            var letters = StringInfo.GetTextElementEnumerator(line);
            var consumed = 0;
            while (letters.MoveNext())
            {
                var letter = letters.GetTextElement();
                consumed += letter.Length;
                // Measured as part of the line so far, so pairs of letters keep their kerning.
                var after = measurer.Width(line[..consumed], paint);
                var along = start + (before + after) / 2.0 - area.MidX;
                before = after;
                if (string.IsNullOrWhiteSpace(letter))
                    continue;
                var angle = along / lineRadius;
                placed.Add(new Placed(
                    letter,
                    new SKPoint((float)(centre.X + lineRadius * Math.Sin(angle)), (float)(centre.Y - up * lineRadius * Math.Cos(angle))),
                    (float)(up * angle * 180 / Math.PI)));
            }
        }
        return placed;
    }
}

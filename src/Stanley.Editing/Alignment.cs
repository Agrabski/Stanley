using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>Which edge or middle line things are lined up on.</summary>
public enum AlignTo
{
    Left,

    /// <summary>The middles, left to right - on one upright line.</summary>
    Centre,
    Right,
    Top,

    /// <summary>The middles, top to bottom - on one level line.</summary>
    Middle,
    Bottom
}

/// <summary>
/// Align and distribute (docs/align-and-guides.md): lining up the boxes of whatever is
/// selected - bubbles, characters, drawings, a mix - and spacing them out evenly. Pure geometry
/// over each thing's box as it's seen on the page (turned things by the upright box around
/// them); the answer is how far each has to move, in the order the boxes came, for the caller
/// to move each thing its own way. A failure says why there's nothing to do, which is what
/// keeps a button that would do nothing switched off.
/// </summary>
public static class Alignment
{
    /// <summary>Less than this (mm) isn't a move worth an undo step.</summary>
    private const double Epsilon = 1e-6;

    /// <summary>
    /// Lines <paramref name="boxes"/> up on <paramref name="to"/>. Several line up with each
    /// other - on the edge of the box around them all, so the outermost one stays put; one
    /// alone lines up with <paramref name="panel"/>, the panel it's in.
    /// </summary>
    public static EditResult<IReadOnlyList<Point2D>> Align(IReadOnlyList<Rect2D> boxes, AlignTo to, Rect2D panel)
    {
        if (boxes.Count == 0)
            return EditResult<IReadOnlyList<Point2D>>.Failure(T("Select something to line up."));

        var within = boxes.Count == 1 ? panel : Rect2D.Union(boxes);
        var offsets = new Point2D[boxes.Count];
        for (var i = 0; i < boxes.Count; i++)
        {
            var box = boxes[i];
            offsets[i] = to switch
            {
                AlignTo.Left => new Point2D(within.Left - box.Left, 0),
                AlignTo.Centre => new Point2D(within.MidX - box.MidX, 0),
                AlignTo.Right => new Point2D(within.Right - box.Right, 0),
                AlignTo.Top => new Point2D(0, within.Top - box.Top),
                AlignTo.Middle => new Point2D(0, within.MidY - box.MidY),
                AlignTo.Bottom => new Point2D(0, within.Bottom - box.Bottom),
                _ => throw new ArgumentOutOfRangeException(nameof(to))
            };
        }
        return MovesAnything(offsets)
            ? EditResult<IReadOnlyList<Point2D>>.Success(offsets)
            : EditResult<IReadOnlyList<Point2D>>.Failure(boxes.Count == 1 ? T("It's already there.") : T("They're already lined up."));
    }

    /// <summary>
    /// Spaces <paramref name="boxes"/> out evenly, left to right (<paramref name="horizontally"/>)
    /// or top to bottom: the two outermost stay where they are and the ones between get the same
    /// gap between each and the next - the same overlap, when there isn't room for a gap. Takes
    /// three or more.
    /// </summary>
    public static EditResult<IReadOnlyList<Point2D>> Distribute(IReadOnlyList<Rect2D> boxes, bool horizontally)
    {
        if (boxes.Count < 3)
            return EditResult<IReadOnlyList<Point2D>>.Failure(T("Select three or more things to space out."));

        double Start(Rect2D box) => horizontally ? box.Left : box.Top;
        double Size(Rect2D box) => horizontally ? box.Width : box.Height;

        // In the order they stand now, by their middles; equal middles keep the order they came in.
        var order = Enumerable.Range(0, boxes.Count).OrderBy(i => Start(boxes[i]) + Size(boxes[i]) / 2).ToList();
        var first = boxes[order[0]];
        var last = boxes[order[^1]];
        var gap = (Start(last) + Size(last) - Start(first) - boxes.Sum(Size)) / (boxes.Count - 1);

        var offsets = new Point2D[boxes.Count];
        var at = Start(first);
        foreach (var i in order)
        {
            var by = i == order[^1] ? 0 : at - Start(boxes[i]); // the last is where the sums end up, give or take rounding: it stays exactly put
            offsets[i] = horizontally ? new Point2D(by, 0) : new Point2D(0, by);
            at += Size(boxes[i]) + gap;
        }
        return MovesAnything(offsets)
            ? EditResult<IReadOnlyList<Point2D>>.Success(offsets)
            : EditResult<IReadOnlyList<Point2D>>.Failure(T("They're already evenly spaced."));
    }

    private static bool MovesAnything(IEnumerable<Point2D> offsets) =>
        offsets.Any(offset => Math.Abs(offset.X) > Epsilon || Math.Abs(offset.Y) > Epsilon);
}

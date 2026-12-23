using Stanley.ProjectModel.Geometry;

namespace Stanley.ProjectModel.Bubbles;

/// <summary>
/// Reads the joins between a panel's bubbles (<see cref="Bubble.JoinedTo"/>): which bubbles
/// hang together as one balloon, and where the neck between two of them runs. Every reader -
/// the renderer, the editor, the Layers pane - goes through this, so they agree on what a
/// stray or circular <see cref="Bubble.JoinedTo"/> means: one naming a bubble the panel
/// doesn't have, or the bubble itself, joins nothing, and the direction of a join never
/// matters. Changing joins is <c>Stanley.Editing.BubbleJoining</c>'s job.
/// </summary>
public static class BubbleJoins
{
    /// <summary>The index of the bubble <paramref name="index"/> is joined to, or -1.</summary>
    public static int Partner(IReadOnlyList<Bubble> bubbles, int index)
    {
        if (index < 0 || index >= bubbles.Count || bubbles[index].JoinedTo is not { } id)
            return -1;
        for (var i = 0; i < bubbles.Count; i++)
        {
            if (i != index && bubbles[i].Id.Equals(id))
                return i;
        }
        return -1;
    }

    /// <summary>Whether the bubble is joined to another, either way round.</summary>
    public static bool IsJoined(IReadOnlyList<Bubble> bubbles, int index) => Group(bubbles, index).Count > 1;

    /// <summary>
    /// Every bubble joined to <paramref name="index"/>, directly or through others, itself
    /// included, in list order - just itself when it's on its own.
    /// </summary>
    public static IReadOnlyList<int> Group(IReadOnlyList<Bubble> bubbles, int index)
    {
        if (index < 0 || index >= bubbles.Count)
            return [];
        var leads = Leads(bubbles);
        if (leads is null)
            return [index];
        var group = new List<int>();
        for (var i = 0; i < bubbles.Count; i++)
        {
            if (leads[i] == leads[index])
                group.Add(i);
        }
        return group;
    }

    /// <summary>
    /// For each bubble, the first bubble (by list index) of the group it's joined into - its
    /// own index when it's on its own. A group is drawn once, as one outline, where its lead
    /// comes in the panel's stack. Null when nothing in the panel is joined, the usual case.
    /// </summary>
    public static int[]? Leads(IReadOnlyList<Bubble> bubbles)
    {
        int[]? lead = null;
        for (var i = 0; i < bubbles.Count; i++)
        {
            var partner = Partner(bubbles, i);
            if (partner < 0)
                continue;
            lead ??= [.. Enumerable.Range(0, bubbles.Count)];
            var (a, b) = (Find(lead, i), Find(lead, partner));
            if (a != b)
                lead[Math.Max(a, b)] = Math.Min(a, b);
        }
        if (lead is null)
            return null;
        for (var i = 0; i < lead.Length; i++)
            lead[i] = Find(lead, i);
        return lead;

        static int Find(int[] lead, int i)
        {
            while (lead[i] != i)
                i = lead[i];
            return i;
        }
    }

    /// <summary>The joins inside the group <paramref name="index"/> belongs to, each as the two bubbles' indices (the one holding <see cref="Bubble.JoinedTo"/> first).</summary>
    public static IReadOnlyList<(int From, int To)> Necks(IReadOnlyList<Bubble> bubbles, IReadOnlyList<int> group)
    {
        var necks = new List<(int, int)>();
        foreach (var i in group)
        {
            var partner = Partner(bubbles, i);
            // Two bubbles naming each other are one neck, not two.
            if (partner >= 0 && !(Partner(bubbles, partner) == i && partner < i))
                necks.Add((i, partner));
        }
        return necks;
    }

    /// <summary>How wide a neck is, as a fraction of the smaller bubble's smaller side.</summary>
    public const double NeckWidthFraction = 0.3;

    /// <summary>
    /// The neck between two joined bubbles: a straight band from the middle of one to the
    /// middle of the other, a little narrower than either. Unioned with both outlines only the
    /// stretch between them shows - nothing at all while they overlap, a longer neck as they're
    /// dragged apart - and it needs no upkeep when either moves or is resized.
    /// </summary>
    public static IReadOnlyList<Point2D> Neck(Bubble a, Bubble b)
    {
        var (boxA, boxB) = (AnchorRing.BoundingBox(a.Shape.Anchors), AnchorRing.BoundingBox(b.Shape.Anchors));
        var (dx, dy) = (boxB.MidX - boxA.MidX, boxB.MidY - boxA.MidY);
        var length = Math.Sqrt(dx * dx + dy * dy);
        if (length < 1e-9)
            return [];
        var half = Math.Min(Math.Min(boxA.Width, boxA.Height), Math.Min(boxB.Width, boxB.Height)) * NeckWidthFraction / 2;
        var (nx, ny) = (-dy / length * half, dx / length * half);
        return
        [
            new Point2D(boxA.MidX + nx, boxA.MidY + ny),
            new Point2D(boxB.MidX + nx, boxB.MidY + ny),
            new Point2D(boxB.MidX - nx, boxB.MidY - ny),
            new Point2D(boxA.MidX - nx, boxA.MidY - ny)
        ];
    }
}

using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Joining a panel's bubbles into one balloon and taking them apart again
/// (<see cref="Bubble.JoinedTo"/>, docs/bubble-styles.md §4) - pure functions over the panel's
/// bubble list, like <see cref="BubbleEditing"/> over one bubble. Reading joins is
/// <see cref="BubbleJoins"/>'s job.
/// </summary>
public static class BubbleJoining
{
    /// <summary>
    /// Joins the bubbles at <paramref name="indices"/> into one run, in reading order (top to
    /// bottom, then left to right), each to the one before it. Joins they already have to each
    /// other are replaced, ones to bubbles outside the pick are kept.
    /// </summary>
    public static EditResult<IReadOnlyList<Bubble>> Join(IReadOnlyList<Bubble> bubbles, IReadOnlyCollection<int> indices)
    {
        var picked = indices.Distinct().ToList();
        if (picked.Count < 2 || picked.Any(i => i < 0 || i >= bubbles.Count))
            return EditResult<IReadOnlyList<Bubble>>.Failure(T("Pick two or more bubbles to join."));

        var ordered = picked
            .OrderBy(i => AnchorRing.BoundingBox(bubbles[i].Shape.Anchors).MidY)
            .ThenBy(i => AnchorRing.BoundingBox(bubbles[i].Shape.Anchors).MidX)
            .ToList();
        var result = bubbles.ToList();
        var ids = ordered.Select(i => bubbles[i].Id).ToHashSet();
        foreach (var i in ordered)
        {
            if (result[i].JoinedTo is { } to && ids.Contains(to))
                result[i] = result[i] with { JoinedTo = null };
        }
        for (var k = 1; k < ordered.Count; k++)
        {
            // Already hanging together through bubbles outside the pick: one more neck would close a ring.
            if (BubbleJoins.Group(result, ordered[k]).Contains(ordered[k - 1]))
                continue;
            // A bubble holds one join, so one that has its own already is joined from the other end.
            var (from, to) = BubbleJoins.Partner(result, ordered[k]) < 0 ? (ordered[k], ordered[k - 1]) : (ordered[k - 1], ordered[k]);
            if (BubbleJoins.Partner(result, from) >= 0)
                continue;
            result[from] = result[from] with { JoinedTo = result[to].Id };
        }
        return EditResult<IReadOnlyList<Bubble>>.Success(result);
    }

    /// <summary>
    /// Takes the bubbles at <paramref name="indices"/> out of whatever they're joined into:
    /// each loses its own join and every join to it. What's left of the run on either side of
    /// one stays joined among itself.
    /// </summary>
    public static IReadOnlyList<Bubble> Separate(IReadOnlyList<Bubble> bubbles, IReadOnlyCollection<int> indices)
    {
        var ids = indices.Where(i => i >= 0 && i < bubbles.Count).Select(i => bubbles[i].Id).ToHashSet();
        return bubbles.Select(b => b.JoinedTo is { } to && (ids.Contains(b.Id) || ids.Contains(to)) ? b with { JoinedTo = null } : b).ToList();
    }

    /// <summary>
    /// The list without the bubbles at <paramref name="indices"/>, the run they were part of
    /// closed up behind them: a bubble that was joined to a removed one is joined on to what
    /// that one was joined to, so deleting the middle of three leaves the other two joined.
    /// </summary>
    public static IReadOnlyList<Bubble> Without(IReadOnlyList<Bubble> bubbles, IReadOnlyCollection<int> indices)
    {
        var removed = indices.Where(i => i >= 0 && i < bubbles.Count).ToHashSet();
        if (removed.Count == 0)
            return bubbles;
        var byId = new Dictionary<BubbleId, int>();
        for (var i = 0; i < bubbles.Count; i++)
            byId.TryAdd(bubbles[i].Id, i);

        var result = new List<Bubble>(bubbles.Count - removed.Count);
        for (var i = 0; i < bubbles.Count; i++)
        {
            if (removed.Contains(i))
                continue;
            var bubble = bubbles[i];
            var to = bubble.JoinedTo;
            // Follow the removed bubbles' own joins to the first one that stays.
            for (var steps = 0; steps <= bubbles.Count && to is { } id && byId.TryGetValue(id, out var at) && removed.Contains(at); steps++)
                to = bubbles[at].JoinedTo;
            if (to is { } target && (!byId.TryGetValue(target, out var kept) || removed.Contains(kept) || kept == i))
                to = null;
            result.Add(to == bubble.JoinedTo ? bubble : bubble with { JoinedTo = to });
        }
        return result;
    }

    /// <summary>
    /// Gives copies made together (<paramref name="copies"/>[i] of <paramref name="originals"/>[i],
    /// each with a new id) the joins their originals had among themselves; a join to a bubble
    /// that wasn't copied along is dropped, so a copy never hangs off the original's partner.
    /// </summary>
    public static IReadOnlyList<Bubble> Rejoined(IReadOnlyList<Bubble> originals, IReadOnlyList<Bubble> copies)
    {
        if (originals.All(b => b.JoinedTo is null))
            return copies;
        var renamed = new Dictionary<BubbleId, BubbleId>();
        for (var i = 0; i < originals.Count && i < copies.Count; i++)
            renamed.TryAdd(originals[i].Id, copies[i].Id);
        return copies.Select((copy, i) => i < originals.Count && originals[i].JoinedTo is { } to && renamed.TryGetValue(to, out var now)
            ? copy with { JoinedTo = now }
            : copy with { JoinedTo = null }).ToList();
    }
}

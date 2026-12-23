using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Editing operations for a page's panel layout. Everything here works on a panel's box -
/// the box of its outline's points - whatever its outline is: a resize gives the panel its
/// outline at the new box (<see cref="PanelShapeEditing.Resized"/>: a fresh
/// <see cref="PanelShapes.Rectangle"/> for the usual panel, the same shape made again for a
/// cloud or a gallery shape, a slanted or hand-edited outline following its box -
/// docs/panel-shapes.md).
///
/// A panel's bubbles, characters and elements belong to it: a move or resize carries them
/// along as one picture, scaled with the panel (<see cref="PanelContentScale"/>), and keeps
/// bubbles inside its new bounds; a split leaves each where it was on the page.
/// </summary>
public static class PanelLayoutEditing
{
    public const double MinPanelSizeMm = 20;

    public static EditResult<Panel> Resize(Panel panel, Rect2D newBounds, Rect2D pageBounds)
    {
        if (newBounds.Width < MinPanelSizeMm - 1e-9 || newBounds.Height < MinPanelSizeMm - 1e-9)
            return EditResult<Panel>.Failure(T("A panel must be at least {0}x{0}mm.", MinPanelSizeMm));

        const double epsilon = 0.01;
        if (newBounds.Left < pageBounds.Left - epsilon || newBounds.Top < pageBounds.Top - epsilon ||
            newBounds.Right > pageBounds.Right + epsilon || newBounds.Bottom > pageBounds.Bottom + epsilon)
            return EditResult<Panel>.Failure(T("A panel can't extend past the page."));

        var contents = PanelContentScale.Between(AnchorRing.BoundingBox(panel.Shape.Anchors), newBounds);
        return EditResult<Panel>.Success(panel with
        {
            // A thought cloud regenerates its scallops at the new bounds instead of stretching
            // them into ovals (PanelShapes.Cloud is deterministic, so this is exactly what
            // drawing a fresh cloud at newBounds would give) - as does every other shape made
            // from its box; a slanted or hand-edited outline follows it (docs/panel-shapes.md).
            Shape = PanelShapeEditing.Resized(panel, AnchorRing.BoundingBox(panel.Shape.Anchors), newBounds),
            CharacterInstances = panel.CharacterInstances.Select(c => CharacterPlacementEditing.Scale(c, contents)).ToList(),
            Bubbles = panel.Bubbles.Select(b => BubbleEditing.KeepInside(BubbleEditing.Scale(b, contents), newBounds)).ToList(),
            Elements = panel.Elements.Select(e => ElementEditing.KeepReachable(ElementEditing.Scale(e, contents), newBounds)).ToList(),
            Trail = ThoughtCloudEditing.ScaleTrail(panel.Trail, contents)
        });
    }

    /// <summary>Translates a panel and everything in it, clamped so it never leaves the page (dragging past the edge just stops at the edge rather than failing).</summary>
    public static EditResult<Panel> Move(Panel panel, double dx, double dy, Rect2D pageBounds)
    {
        var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
        var left = Math.Clamp(bounds.Left + dx, pageBounds.Left, Math.Max(pageBounds.Left, pageBounds.Right - bounds.Width));
        var top = Math.Clamp(bounds.Top + dy, pageBounds.Top, Math.Max(pageBounds.Top, pageBounds.Bottom - bounds.Height));
        return Resize(panel, bounds with { X = left, Y = top }, pageBounds);
    }

    /// <summary>
    /// Divides one panel into two rectangles along <paramref name="orientation"/>, at
    /// <paramref name="fraction"/> of its current bounds, leaving <paramref name="gutter"/>
    /// between them. Each bubble goes to whichever half its centre lies in (clamped inside
    /// it), each character to the half its feet are in and each element to the half its
    /// centre is in (both staying where they were on the page). A colour or gradient
    /// background fills both halves, as does the border (or its absence); any other background
    /// stays with the first, which keeps the original id.
    /// </summary>
    public static EditResult<(Panel First, Panel Second)> Split(Panel panel, BoundaryOrientation orientation, double fraction, double gutter = 0)
    {
        if (panel.Kind == PanelKind.Cloud)
            return EditResult<(Panel, Panel)>.Failure(T("A thought cloud can't be split."));
        // A shape made from its box splits into two of the same; a slant or an outline drawn by hand has no two halves to make.
        if (!PanelShapes.IsGenerated(panel.Kind))
            return EditResult<(Panel, Panel)>.Failure(T("This panel's outline can't be split - make it a rectangle first (Panel › Shape)."));

        if (fraction <= 0 || fraction >= 1)
            return EditResult<(Panel, Panel)>.Failure(T("Split fraction must be strictly between 0 and 1."));

        var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
        var halfGutter = gutter / 2;
        Rect2D firstBounds, secondBounds;
        if (orientation == BoundaryOrientation.Vertical)
        {
            var splitX = bounds.Left + bounds.Width * fraction;
            firstBounds = Rect2D.FromEdges(bounds.Left, bounds.Top, splitX - halfGutter, bounds.Bottom);
            secondBounds = Rect2D.FromEdges(splitX + halfGutter, bounds.Top, bounds.Right, bounds.Bottom);
        }
        else
        {
            var splitY = bounds.Top + bounds.Height * fraction;
            firstBounds = Rect2D.FromEdges(bounds.Left, bounds.Top, bounds.Right, splitY - halfGutter);
            secondBounds = Rect2D.FromEdges(bounds.Left, splitY + halfGutter, bounds.Right, bounds.Bottom);
        }

        if (firstBounds.Width < MinPanelSizeMm || firstBounds.Height < MinPanelSizeMm ||
            secondBounds.Width < MinPanelSizeMm || secondBounds.Height < MinPanelSizeMm)
            return EditResult<(Panel, Panel)>.Failure(T("Split would leave a panel under {0}x{0}mm.", MinPanelSizeMm));

        bool InSecond(Bubble b)
        {
            var bb = AnchorRing.BoundingBox(b.Shape.Anchors);
            return orientation == BoundaryOrientation.Vertical ? bb.MidX >= secondBounds.Left - halfGutter : bb.MidY >= secondBounds.Top - halfGutter;
        }

        bool CharacterInSecond(CharacterInstance c) =>
            orientation == BoundaryOrientation.Vertical
                ? c.Placement.Ground.X >= secondBounds.Left - halfGutter
                : c.Placement.Ground.Y >= secondBounds.Top - halfGutter;

        bool ElementInSecond(PanelElement e)
        {
            var box = PanelElements.Bounds(e);
            return orientation == BoundaryOrientation.Vertical ? box.MidX >= secondBounds.Left - halfGutter : box.MidY >= secondBounds.Top - halfGutter;
        }

        var first = panel with
        {
            Shape = PanelShapes.For(panel.Kind, firstBounds)!,
            CharacterInstances = panel.CharacterInstances.Where(c => !CharacterInSecond(c)).ToList(),
            Bubbles = panel.Bubbles.Where(b => !InSecond(b)).Select(b => BubbleEditing.KeepInside(b, firstBounds)).ToList(),
            Elements = panel.Elements.Where(e => !ElementInSecond(e)).Select(e => ElementEditing.KeepReachable(e, firstBounds)).ToList()
        };
        var second = new Panel(
            PanelId.New(),
            PanelShapes.For(panel.Kind, secondBounds)!,
            Background: panel.Background is ColorBackground or GradientBackground ? panel.Background : null,
            CharacterInstances: panel.CharacterInstances.Where(CharacterInSecond).ToList(),
            Bubbles: panel.Bubbles.Where(InSecond).Select(b => BubbleEditing.KeepInside(b, secondBounds)).ToList(),
            Elements: panel.Elements.Where(ElementInSecond).Select(e => ElementEditing.KeepReachable(e, secondBounds)).ToList(),
            Borderless: panel.Borderless,
            BorderStyle: panel.BorderStyle,
            Kind: panel.Kind,
            // Whatever moved over keeps its id, so the same list orders it here too; the tokens of what stayed behind are simply ignored.
            Stack: panel.Stack);
        return EditResult<(Panel, Panel)>.Success((first, second));
    }

    /// <summary>Moves a shared boundary, resizing every panel on both sides to meet it: the "before" panels' edge lands on <paramref name="newPosition"/> (an X for a vertical boundary, a Y for a horizontal one), the "after" panels' edge one <see cref="PanelBoundaryDrag.Gap"/> further on.</summary>
    public static EditResult<IReadOnlyDictionary<PanelId, Panel>> DragBoundary(
        IReadOnlyDictionary<PanelId, Panel> panels,
        PanelBoundaryDrag boundary,
        double newPosition,
        Rect2D pageBounds)
    {
        var affected = boundary.PanelsBefore.Concat(boundary.PanelsAfter).ToList();
        foreach (var id in affected)
        {
            if (!panels.ContainsKey(id))
                return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Failure(T("Unknown panel '{0}'.", id));
        }

        var updated = new Dictionary<PanelId, Panel>(panels);

        foreach (var id in boundary.PanelsBefore)
        {
            var bounds = AnchorRing.BoundingBox(panels[id].Shape.Anchors);
            var newBounds = boundary.Orientation == BoundaryOrientation.Vertical
                ? Rect2D.FromEdges(bounds.Left, bounds.Top, newPosition, bounds.Bottom)
                : Rect2D.FromEdges(bounds.Left, bounds.Top, bounds.Right, newPosition);
            var result = Resize(panels[id], newBounds, pageBounds);
            if (!result.IsValid)
                return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Failure(result.Error!);
            updated[id] = result.Value;
        }

        var afterPosition = newPosition + boundary.Gap;
        foreach (var id in boundary.PanelsAfter)
        {
            var bounds = AnchorRing.BoundingBox(panels[id].Shape.Anchors);
            var newBounds = boundary.Orientation == BoundaryOrientation.Vertical
                ? Rect2D.FromEdges(afterPosition, bounds.Top, bounds.Right, bounds.Bottom)
                : Rect2D.FromEdges(bounds.Left, afterPosition, bounds.Right, bounds.Bottom);
            var result = Resize(panels[id], newBounds, pageBounds);
            if (!result.IsValid)
                return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Failure(result.Error!);
            updated[id] = result.Value;
        }

        return EditResult<IReadOnlyDictionary<PanelId, Panel>>.Success(updated);
    }

    /// <summary>
    /// Tiles the page's live area (page minus <see cref="PanelGrid.MarginMm"/>) into rows
    /// of equal height, row <c>i</c> holding <paramref name="columnsPerRow"/>[i] equal-width
    /// panels, with <see cref="PanelGrid.GutterMm"/> between every neighbour. Returned in
    /// reading order (left-to-right, top-to-bottom).
    /// </summary>
    public static EditResult<IReadOnlyList<Rect2D>> GridLayout(Rect2D pageBounds, PanelGrid grid, IReadOnlyList<int> columnsPerRow)
    {
        if (columnsPerRow.Count == 0 || columnsPerRow.Any(c => c < 1))
            return EditResult<IReadOnlyList<Rect2D>>.Failure(T("A layout needs at least one row, each with at least one panel."));

        var live = grid.LiveArea(pageBounds);
        var rows = columnsPerRow.Count;
        var rowHeight = (live.Height - grid.GutterMm * (rows - 1)) / rows;
        var rects = new List<Rect2D>();
        for (var row = 0; row < rows; row++)
        {
            var cols = columnsPerRow[row];
            var colWidth = (live.Width - grid.GutterMm * (cols - 1)) / cols;
            var top = live.Top + row * (rowHeight + grid.GutterMm);
            for (var col = 0; col < cols; col++)
                rects.Add(new Rect2D(live.Left + col * (colWidth + grid.GutterMm), top, colWidth, rowHeight));
        }

        if (rects.Any(r => r.Width < MinPanelSizeMm || r.Height < MinPanelSizeMm))
            return EditResult<IReadOnlyList<Rect2D>>.Failure(T("That layout would leave panels under {0}x{0}mm.", MinPanelSizeMm));

        return EditResult<IReadOnlyList<Rect2D>>.Success(rects);
    }

    /// <summary>
    /// A new page margin, applied to the layout: every panel edge lying on the old margin
    /// line moves onto the new one, the panel and what's in it resized along, so the
    /// layout keeps hugging the margin. Edges anywhere else - gutters, a panel bleeding to
    /// the page edge - stay put, and a panel that would end up too small is left alone.
    /// Returns <paramref name="panels"/> itself when nothing moved.
    /// </summary>
    public static IReadOnlyDictionary<PanelId, Panel> MoveMargin(IReadOnlyDictionary<PanelId, Panel> panels, Rect2D pageBounds, double oldMarginMm, double newMarginMm)
    {
        const double onLine = 0.5;
        var oldLive = new PanelGrid(oldMarginMm, 0).LiveArea(pageBounds);
        var newLive = new PanelGrid(newMarginMm, 0).LiveArea(pageBounds);
        if (Math.Abs(newMarginMm - oldMarginMm) < 1e-9)
            return panels;

        Dictionary<PanelId, Panel>? moved = null;
        foreach (var (id, panel) in panels)
        {
            var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
            var follows = false;
            double Follow(double edge, double oldLine, double newLine)
            {
                if (Math.Abs(edge - oldLine) >= onLine)
                    return edge;
                follows = true;
                return newLine;
            }
            var target = Rect2D.FromEdges(
                Follow(bounds.Left, oldLive.Left, newLive.Left),
                Follow(bounds.Top, oldLive.Top, newLive.Top),
                Follow(bounds.Right, oldLive.Right, newLive.Right),
                Follow(bounds.Bottom, oldLive.Bottom, newLive.Bottom));
            if (!follows || Resize(panel, target, pageBounds) is not { IsValid: true } resized)
                continue;
            moved ??= new Dictionary<PanelId, Panel>(panels);
            moved[id] = resized.Value;
        }
        return moved ?? panels;
    }
}

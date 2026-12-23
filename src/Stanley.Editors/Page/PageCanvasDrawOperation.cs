using Avalonia;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors;

/// <summary>An immutable snapshot of everything one frame draws - the draw operation runs on the render thread, so it must not read the live view model.</summary>
public sealed record PageCanvasScene(
    PageDocument Document,
    Rect2D PageBounds,
    PanelGrid Grid,
    double Zoom,
    Point2D Offset,
    PanelId? SelectedPanelId,
    int SelectedBubbleIndex,
    PanelId? HoverPanelId,
    GutterHit? HighlightGutter,
    IReadOnlyList<SnapGuide> Guides,
    Rect2D? RubberBand,
    bool RubberBandIsBubble,
    bool ShowMarginGuides = true,
    PageFolio? Folio = null,
    bool DarkChrome = false,
    IReadOnlyDictionary<CharacterId, CharacterDefinition>? Characters = null,
    IReadOnlyDictionary<CharacterId, CharacterRevisionId>? IssueLooks = null,
    int SelectedCharacterIndex = -1,
    RotatedRect? SelectedCharacterFrame = null,
    IReadOnlyList<Point2D>? LimbHandles = null,
    IReadOnlyList<Point2D>? BendHandles = null,
    IReadOnlyList<Point2D>? TrunkHandles = null,
    EditingBubble? EditingBubble = null,
    int SelectedElementIndex = -1,
    ElementId? EditingText = null,
    IReadOnlyDictionary<string, ArtFile>? Pictures = null,
    TextFields? Fields = null,
    /// <summary>The page-space bounding box of every extra item a Shift+click multi-selection added, beyond the primary selection drawn above - a plain outline, no handles (those stay on the primary).</summary>
    IReadOnlyList<Rect2D>? ExtraSelectionBounds = null,
    /// <summary>The text element being typed into, as it will be once the words typed so far are kept (its box grown to fit them) - drawn in place of the stored one, so the box is the size Enter will leave it.</summary>
    TextElement? EditingTextDraft = null,
    /// <summary>The selected shape's points are being edited: it shows them (and the selected one's curve handles) instead of a box to resize.</summary>
    bool EditingPoints = false,
    int SelectedPointIndex = -1,
    /// <summary>Where on the edited shape's outline a click would add a point - the spot under the pointer.</summary>
    Point2D? PointGhost = null,
    /// <summary>The Freeform tool's shape so far, drawn as it will be kept, its points showing.</summary>
    ShapeElement? FreeformDraft = null,
    /// <summary>The panel the Freeform shape is going into, which it's clipped to as it will be.</summary>
    Rect2D? FreeformPanelBounds = null,
    /// <summary>Where the pointer is while the Freeform tool waits for the next point: the edge to it previews what a click adds.</summary>
    Point2D? FreeformPointer = null,
    /// <summary>The selected bubble's tail Remove tail would take off - ringed when the bubble has more than one, so it's clear which.</summary>
    int CurrentTailIndex = -1,
    /// <summary>The selected character or element can be turned: it shows the round handle over its box.</summary>
    bool CanRotate = false,
    /// <summary>The lines the thing being dragged has come into line with (smart guides, docs/align-and-guides.md).</summary>
    IReadOnlyList<GuideLine>? AlignGuides = null,
    /// <summary>Where the dot that bends the selected text sits (page mm), if it has one (docs/bubble-styles.md §5).</summary>
    Point2D? TextBendHandle = null);

/// <summary>
/// The bubble whose text is being typed in the inline editor: drawn without its lettering
/// (the text box shows it) and without handles, so nothing covers it. <paramref name="Draft"/>
/// is the bubble as it will be once the words typed so far are kept - grown to fit them - and
/// is drawn in place of the stored one, so the outline is the size Enter will leave it.
/// </summary>
public readonly record struct EditingBubble(PanelId Panel, BubbleId Bubble, ProjectModel.Bubbles.Bubble? Draft = null);

/// <summary>
/// Draws the page in two passes: the artwork in page space (millimetres, under the
/// zoom transform, so it scales like print), then editor chrome - selection, handles,
/// guides - in screen space, so handles stay a constant, grabbable size at any zoom.
/// </summary>
public sealed class PageCanvasDrawOperation : ICustomDrawOperation
{
    public const float FontSizeMm = PageRenderer.FontSizeMm;
    public const float TailBaseHalfWidthMm = PageRenderer.TailBaseHalfWidthMm;

    private static readonly SKColor Pasteboard = new(0xDD, 0xDF, 0xE3);

    /// <summary>The desk around the page in dark mode. The page itself stays white - it's paper, and the print is what's being judged.</summary>
    private static readonly SKColor DarkPasteboard = new(0x2B, 0x2D, 0x31);
    private static readonly SKColor Accent = new(0x25, 0x7A, 0xE8);
    private static readonly SKColor TailHandle = new(0xF5, 0x8A, 0x07);
    private static readonly SKColor PoseHandle = new(0x2E, 0x9E, 0x5B);
    private static readonly SKColor GuideColor = new(0xE0, 0x2F, 0x8C);
    private static readonly SKColor MarginColor = new(0x5B, 0xC0, 0xDE);

    /// <summary>Half the size of a shape's point marker, in screen px.</summary>
    private const float PointHalfPx = 4f;

    private readonly Rect _bounds;
    private readonly PageCanvasScene _scene;

    public PageCanvasDrawOperation(Rect bounds, PageCanvasScene scene)
    {
        _bounds = bounds;
        _scene = scene;
    }

    public Rect Bounds => _bounds;

    public void Dispose() { }

    public bool Equals(ICustomDrawOperation? other) => false;

    public bool HitTest(Point p) => _bounds.Contains(p);

    public void Render(ImmediateDrawingContext context)
    {
        var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
        if (feature == null)
            return;

        using var lease = feature.Lease();
        var canvas = lease.SkCanvas;

        canvas.Save();
        canvas.ClipRect(new SKRect(0, 0, (float)_bounds.Width, (float)_bounds.Height));
        canvas.DrawColor(_scene.DarkChrome ? DarkPasteboard : Pasteboard);

        canvas.Save();
        canvas.Translate((float)_scene.Offset.X, (float)_scene.Offset.Y);
        canvas.Scale((float)_scene.Zoom);
        DrawPage(canvas);
        canvas.Restore();

        DrawChrome(canvas);
        canvas.Restore();
    }

    // ---------------------------------------------------------------- page space (mm)

    private void DrawPage(SKCanvas canvas)
    {
        var page = ToSk(_scene.PageBounds);
        var px = 1f / (float)_scene.Zoom; // one screen pixel, in mm

        using (var shadow = new SKPaint { Color = new SKColor(0, 0, 0, 60), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 6 * px), IsAntialias = true })
            canvas.DrawRect(SKRect.Create(page.Left + 2 * px, page.Top + 3 * px, page.Width, page.Height), shadow);
        PageRenderer.DrawPaper(canvas, _scene.PageBounds);
        if (_scene.ShowMarginGuides)
        {
            // Margin guide: where the live area (and the snap grid) starts. Drawn under
            // the panels, so it only shows where the page isn't covered yet.
            using var margin = new SKPaint
            {
                Color = MarginColor,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = px,
                PathEffect = SKPathEffect.CreateDash([4 * px, 4 * px], 0),
                IsAntialias = true
            };
            canvas.DrawRect(ToSk(_scene.Grid.LiveArea(_scene.PageBounds)), margin);
        }

        PageRenderer.DrawPanels(canvas, _scene.Document.PanelOrder
            .Where(_scene.Document.Panels.ContainsKey)
            .Select(id => WithoutEditedText(_scene.Document.Panels[id]))
            .ToList(), _scene.Characters, _scene.IssueLooks, _scene.EditingText, _scene.Pictures, _scene.Fields);
        if (_scene.Folio != null)
            PageRenderer.DrawFolio(canvas, _scene.PageBounds, _scene.Folio);

        if (_scene.FreeformDraft is { } draft)
        {
            canvas.Save();
            if (_scene.FreeformPanelBounds is { } panel)
                canvas.ClipRect(ToSk(panel));
            ElementRenderer.DrawShape(canvas, draft);
            canvas.Restore();
        }
    }

    /// <summary>The inline text editor draws the edited bubble's text itself; drawing it here too would show it twice. The bubble (or text box) itself is drawn as it will be once the typed words are kept, grown to fit them.</summary>
    private ProjectModel.Issues.Panel WithoutEditedText(ProjectModel.Issues.Panel panel)
    {
        if (_scene.EditingBubble is { } editing && editing.Panel.Equals(panel.Id))
        {
            panel = panel with
            {
                Bubbles = panel.Bubbles.Select(b => b.Id.Equals(editing.Bubble) ? (editing.Draft ?? b) with { Text = "" } : b).ToList()
            };
        }
        if (_scene.EditingTextDraft is { } draft && panel.Elements.Any(e => e.Id == draft.Id))
            panel = panel with { Elements = panel.Elements.Select(e => e.Id == draft.Id ? draft : e).ToList() };
        return panel;
    }

    // ---------------------------------------------------------------- screen space (px)

    private void DrawChrome(SKCanvas canvas)
    {
        var doc = _scene.Document;

        if (_scene.HoverPanelId is { } hoverId && !hoverId.Equals(_scene.SelectedPanelId) && doc.Panels.TryGetValue(hoverId, out var hovered))
        {
            using var hover = Stroke(Accent.WithAlpha(110), 1.5f);
            DrawPanelFrame(canvas, hovered, hover);
        }

        if (_scene.HighlightGutter is { } gutter)
            DrawGutter(canvas, gutter);

        DrawBorderlessPanelOutlines(canvas);
        DrawEmptyTextOutlines(canvas);
        DrawExtraSelectionOutlines(canvas);

        if (_scene.SelectedPanelId is { } selectedId && doc.Panels.TryGetValue(selectedId, out var selectedPanel))
        {
            var panelRect = Screen(AnchorRing.BoundingBox(selectedPanel.Shape.Anchors));
            var hasBubble = _scene.SelectedBubbleIndex >= 0 && _scene.SelectedBubbleIndex < selectedPanel.Bubbles.Count;
            var hasCharacter = !hasBubble && _scene.SelectedCharacterIndex >= 0
                && _scene.SelectedCharacterIndex < selectedPanel.CharacterInstances.Count && _scene.SelectedCharacterFrame is not null;
            var hasElement = !hasBubble && !hasCharacter && _scene.SelectedElementIndex >= 0 && _scene.SelectedElementIndex < selectedPanel.Elements.Count;

            // The outline shows whether or not the layout is locked - a locked panel can
            // still be selected, only its resize handles below are hidden.
            using (var outline = Stroke(Accent.WithAlpha(hasBubble || hasCharacter || hasElement ? (byte)120 : (byte)255), 2f))
                canvas.DrawRect(panelRect, outline);
            var isEditing = hasBubble && _scene.EditingBubble is { } editing && editing.Panel.Equals(selectedId)
                && editing.Bubble.Equals(selectedPanel.Bubbles[_scene.SelectedBubbleIndex].Id);
            if (isEditing)
            {
                // Typing into it: no box or handles over the bubble.
            }
            else if (hasBubble)
            {
                DrawBubbleSelection(canvas, selectedPanel.Bubbles[_scene.SelectedBubbleIndex]);
            }
            else if (hasCharacter)
            {
                DrawCharacterSelection(canvas, selectedPanel.CharacterInstances[_scene.SelectedCharacterIndex], _scene.SelectedCharacterFrame!.Value);
            }
            else if (hasElement)
            {
                // Typing into it: no box or handles over the text.
                var element = selectedPanel.Elements[_scene.SelectedElementIndex];
                if (_scene.EditingPoints && element is ShapeElement shape)
                    DrawPointEditing(canvas, ElementRotation.Baked(shape));
                else if (element.Id != _scene.EditingText)
                {
                    DrawElementSelection(canvas, element);
                    if (_scene.TextBendHandle is { } bend)
                        DrawTextBendHandle(canvas, bend);
                }
            }
            else if (_scene.EditingPoints)
            {
                // Panel › Edit Outline: the panel's own outline is the shape whose points show.
                DrawPointEditing(canvas, PanelShapeEditing.Outline(selectedPanel));
            }
            else if (!doc.LayoutLocked)
            {
                foreach (var (corner, _) in PanelShapeHits.CornerHandles(doc.Panels.Values, selectedPanel))
                    DrawSquareHandle(canvas, Screen(corner), Accent);
                DrawSlantHandles(canvas, selectedId);
                if (selectedPanel.Trail is { } trail)
                    DrawTrailHandles(canvas, trail, selectedPanel.Shape);
            }
        }

        if (_scene.Guides.Count > 0)
        {
            using var guide = Stroke(GuideColor, 1f);
            var page = Screen(_scene.PageBounds);
            foreach (var g in _scene.Guides)
            {
                if (g.Orientation == BoundaryOrientation.Vertical)
                {
                    var x = ScreenX(g.Position);
                    canvas.DrawLine(x, page.Top - 12, x, page.Bottom + 12, guide);
                }
                else
                {
                    var y = ScreenY(g.Position);
                    canvas.DrawLine(page.Left - 12, y, page.Right + 12, y, guide);
                }
            }
        }

        if (_scene.AlignGuides is { Count: > 0 } alignGuides)
        {
            // Each a little past what lines up at both ends, so it reads as a line through them.
            using var guide = Stroke(GuideColor, 1f);
            foreach (var g in alignGuides)
            {
                var (alongX, alongY) = g.IsVertical ? (0f, 6f) : (6f, 0f);
                canvas.DrawLine(ScreenX(g.From.X) - alongX, ScreenY(g.From.Y) - alongY, ScreenX(g.To.X) + alongX, ScreenY(g.To.Y) + alongY, guide);
            }
        }

        if (_scene.FreeformDraft is { } draft)
            DrawFreeform(canvas, draft);

        if (_scene.RubberBand is { } band)
        {
            using var dashed = Stroke(Accent, 1.5f);
            dashed.PathEffect = SKPathEffect.CreateDash([6, 4], 0);
            var rect = Screen(band);
            if (_scene.RubberBandIsBubble)
                canvas.DrawOval(rect, dashed);
            else
                canvas.DrawRect(rect, dashed);
        }
    }

    private void DrawBubbleSelection(SKCanvas canvas, ProjectModel.Bubbles.Bubble bubble)
    {
        var rect = Screen(AnchorRing.BoundingBox(bubble.Shape.Anchors));
        using (var box = Stroke(Accent, 1f))
        {
            box.PathEffect = SKPathEffect.CreateDash([4, 3], 0);
            canvas.DrawRect(rect, box);
        }

        foreach (var corner in Corners(rect))
            DrawSquareHandle(canvas, corner, Accent);
        foreach (var mid in new[] { new SKPoint(rect.MidX, rect.Top), new SKPoint(rect.Right, rect.MidY), new SKPoint(rect.MidX, rect.Bottom), new SKPoint(rect.Left, rect.MidY) })
            DrawSquareHandle(canvas, mid, Accent, 3.5f);

        using var fill = new SKPaint { Color = TailHandle, IsAntialias = true };
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var ring = Stroke(TailHandle, 2f);
        using var outline = Stroke(SKColors.White, 1.5f);
        for (var t = 0; t < bubble.Tails.Count; t++)
        {
            var tail = bubble.Tails[t];
            var baseScreen = Screen(AnchorRing.PointAt(bubble.Shape.Anchors, tail.AttachmentT));
            canvas.DrawCircle(baseScreen, 4.5f, white);
            canvas.DrawCircle(baseScreen, 4.5f, ring);

            var tip = Screen(tail.Target);
            canvas.DrawCircle(tip, 6f, fill);
            canvas.DrawCircle(tip, 6f, outline);

            // Its middle: smaller, so it reads as "bend here" rather than as another end.
            if (TailBendHandle(bubble, t, _scene.Zoom) is { } middle)
            {
                canvas.DrawCircle(Screen(middle), 3.5f, fill);
                canvas.DrawCircle(Screen(middle), 3.5f, outline);
            }

            // With several tails, the one Remove tail takes off wears a ring, base and tip.
            if (t == _scene.CurrentTailIndex && bubble.Tails.Count > 1)
            {
                using var current = Stroke(Accent, 2f);
                canvas.DrawCircle(tip, 10f, current);
                canvas.DrawCircle(baseScreen, 8f, current);
            }
        }
    }

    /// <summary>The dot that arches a text's lines: the same small orange one that curves a tail, since it does the same thing.</summary>
    private void DrawTextBendHandle(SKCanvas canvas, Point2D at)
    {
        using var fill = new SKPaint { Color = TailHandle, IsAntialias = true };
        using var outline = Stroke(SKColors.White, 1.5f);
        canvas.DrawCircle(Screen(at), 4.5f, fill);
        canvas.DrawCircle(Screen(at), 4.5f, outline);
    }

    /// <summary>The shortest a tail can be on screen, in pixels, and still have a middle dot: any shorter and it would crowd the ones at its ends.</summary>
    private const double MinBendableTailPx = 44;

    /// <summary>Where the dot that curves a bubble's tail sits (page mm): the middle of its centre line - or null for a tail too short on screen to have one.</summary>
    public static Point2D? TailBendHandle(ProjectModel.Bubbles.Bubble bubble, int tail, double zoom)
    {
        var from = AnchorRing.PointAt(bubble.Shape.Anchors, bubble.Tails[tail].AttachmentT);
        var tip = bubble.Tails[tail].Target;
        var length = Math.Sqrt((tip.X - from.X) * (tip.X - from.X) + (tip.Y - from.Y) * (tip.Y - from.Y));
        return length * zoom >= MinBendableTailPx ? bubble.Tails[tail].PointOn(from, 0.5) : null;
    }

    /// <summary>A thought cloud's trail handles, the same two dots a bubble tail's base and tip get.</summary>
    private void DrawTrailHandles(SKCanvas canvas, ProjectModel.Geometry.ThoughtTrail trail, ProjectModel.Geometry.PanelShape shape)
    {
        using var fill = new SKPaint { Color = TailHandle, IsAntialias = true };
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var ring = Stroke(TailHandle, 2f);
        using var outline = Stroke(SKColors.White, 1.5f);

        var baseScreen = Screen(AnchorRing.PointAt(shape.Anchors, trail.AttachmentT));
        canvas.DrawCircle(baseScreen, 4.5f, white);
        canvas.DrawCircle(baseScreen, 4.5f, ring);

        var tip = Screen(trail.Target);
        canvas.DrawCircle(tip, 6f, fill);
        canvas.DrawCircle(tip, 6f, outline);
    }

    /// <summary>
    /// A dashed outline around the element with eight resize handles, like a bubble's - an
    /// ellipse with a centre marker for speed lines (its focus is round, not boxy; the
    /// marker shows exactly where the lines radiate from), a rectangle for everything else.
    /// </summary>
    private void DrawElementSelection(SKCanvas canvas, PanelElement element)
    {
        var frame = PanelElements.Frame(element);
        var rect = Screen(frame.Rect);
        var upright = canvas.Save();
        Turn(canvas, frame);
        using (var box = Stroke(Accent, 1f))
        {
            box.PathEffect = SKPathEffect.CreateDash([4, 3], 0);
            if (element is SpeedLinesElement)
                canvas.DrawOval(rect, box);
            else
                canvas.DrawRect(rect, box);
        }
        if (element is SpeedLinesElement)
        {
            using var mark = Stroke(Accent, 1.5f);
            canvas.DrawLine(rect.MidX - 5, rect.MidY, rect.MidX + 5, rect.MidY, mark);
            canvas.DrawLine(rect.MidX, rect.MidY - 5, rect.MidX, rect.MidY + 5, mark);
        }
        foreach (var corner in Corners(rect))
            DrawSquareHandle(canvas, corner, Accent);
        foreach (var mid in new[] { new SKPoint(rect.MidX, rect.Top), new SKPoint(rect.Right, rect.MidY), new SKPoint(rect.MidX, rect.Bottom), new SKPoint(rect.Left, rect.MidY) })
            DrawSquareHandle(canvas, mid, Accent, 3.5f);
        DrawRotateHandle(canvas, frame.Rect);
        canvas.RestoreToCount(upright);
        if (element is LimbElement)
            DrawLimbHandles(canvas); // where they are on the page, the turn already worked in
    }

    /// <summary>How far over the box the handle that turns it floats, in screen px.</summary>
    private const double RotateHandlePx = 24;

    /// <summary>Where the round handle that turns a selection is, in its box's own unturned frame: over the middle of its top edge.</summary>
    internal static Point2D RotateHandle(Rect2D box, double zoom) => new(box.MidX, box.Top - RotateHandlePx / zoom);

    /// <summary>Turns what's drawn next as <paramref name="frame"/> is, so its box and handles can be drawn as if it were upright.</summary>
    private void Turn(SKCanvas canvas, RotatedRect frame)
    {
        if (frame.Rotation == 0)
            return;
        var middle = Screen(frame.Centre);
        canvas.RotateDegrees((float)frame.Rotation, middle.X, middle.Y);
    }

    /// <summary>The handle that turns the selection: a ring on a stalk with an arrow going round in it, as in Word.</summary>
    private void DrawRotateHandle(SKCanvas canvas, Rect2D box)
    {
        if (!_scene.CanRotate)
            return;
        var at = Screen(RotateHandle(box, _scene.Zoom));
        using var line = Stroke(Accent, 1f);
        canvas.DrawLine(at.X, at.Y + 7, at.X, ScreenY(box.Top) - 4, line);
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var ring = Stroke(Accent, 1.5f);
        canvas.DrawCircle(at, 7f, fill);
        canvas.DrawCircle(at, 7f, ring);
        // Three quarters of the way round, ending at three o'clock in an arrowhead pointing down.
        canvas.DrawArc(new SKRect(at.X - 3.2f, at.Y - 3.2f, at.X + 3.2f, at.Y + 3.2f), 100, 260, false, ring);
        using var arrow = new SKPaint { Color = Accent, IsAntialias = true };
        using var head = new SKPathBuilder();
        head.MoveTo(at.X + 0.9f, at.Y - 0.4f);
        head.LineTo(at.X + 5.5f, at.Y - 0.4f);
        head.LineTo(at.X + 3.2f, at.Y + 2.6f);
        head.Close();
        using var path = head.Detach();
        canvas.DrawPath(path, arrow);
    }

    /// <summary>
    /// Edit Points: the shape's outline traced thin (so its points read as lying on it, whatever
    /// its own colours), each point a marker - a square for a corner, a circle for a smooth
    /// point, filled in for the selected one - the selected point's curve handles on stalks, and
    /// a hollow dot where a click on the outline would add a point.
    /// </summary>
    private void DrawPointEditing(SKCanvas canvas, ShapeElement shape)
    {
        DrawOutline(canvas, shape);
        if (_scene.SelectedPointIndex >= 0 && _scene.SelectedPointIndex < shape.Anchors.Count)
            DrawHandles(canvas, shape.Anchors[_scene.SelectedPointIndex], ShapePointEditing.VisibleHandles(shape, _scene.SelectedPointIndex));
        for (var i = 0; i < shape.Anchors.Count; i++)
            DrawPoint(canvas, shape.Anchors[i], i == _scene.SelectedPointIndex);

        if (_scene.PointGhost is { } ghost)
        {
            using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var ring = Stroke(Accent, 1.5f);
            var at = Screen(ghost);
            canvas.DrawCircle(at, 3.5f, fill);
            canvas.DrawCircle(at, 3.5f, ring);
        }
    }

    /// <summary>
    /// The Freeform tool's shape so far: its outline and points, the handles of a point being
    /// dragged out into a curve, the edge the next click would add (dashed, out to the pointer)
    /// and - when the pointer is on it - the first point ringed, a click there closing the shape.
    /// </summary>
    private void DrawFreeform(SKCanvas canvas, ShapeElement draft)
    {
        DrawOutline(canvas, draft);
        var last = draft.Anchors[^1];
        if (_scene.FreeformPointer is { } pointer && !draft.Closed)
        {
            using var builder = new SKPathBuilder();
            builder.MoveTo(Screen(last.Point));
            builder.CubicTo(Screen(last.OutHandle), Screen(pointer), Screen(pointer));
            using var next = builder.Detach();
            using var dashed = Stroke(Accent, 1f);
            dashed.PathEffect = SKPathEffect.CreateDash([4, 3], 0);
            canvas.DrawPath(next, dashed);
        }
        if (last.HandleKind == AnchorHandleKind.Smooth)
            DrawHandles(canvas, last, [(HandleSide.In, last.InHandle), (HandleSide.Out, last.OutHandle)]);
        for (var i = 0; i < draft.Anchors.Count; i++)
            DrawPoint(canvas, draft.Anchors[i], selected: i == draft.Anchors.Count - 1);
        if (draft.Closed)
        {
            using var ring = Stroke(Accent, 2f);
            canvas.DrawCircle(Screen(draft.Anchors[0].Point), PointHalfPx + 4, ring);
        }
    }

    /// <summary>A shape's outline as a thin accent line, a constant pixel wide at any zoom.</summary>
    private void DrawOutline(SKCanvas canvas, ShapeElement shape)
    {
        using var path = ElementRenderer.ShapePath(shape);
        canvas.Save();
        canvas.Translate((float)_scene.Offset.X, (float)_scene.Offset.Y);
        canvas.Scale((float)_scene.Zoom);
        using var line = Stroke(Accent, 1f / (float)_scene.Zoom);
        canvas.DrawPath(path, line);
        canvas.Restore();
    }

    private void DrawHandles(SKCanvas canvas, ShapeAnchor anchor, IEnumerable<(HandleSide Side, Point2D Point)> handles)
    {
        using var stalk = Stroke(Accent, 1f);
        using var fill = new SKPaint { Color = Accent, IsAntialias = true };
        using var ring = Stroke(SKColors.White, 1.5f);
        var from = Screen(anchor.Point);
        foreach (var (_, handle) in handles)
        {
            var to = Screen(handle);
            canvas.DrawLine(from, to, stalk);
            canvas.DrawCircle(to, 4f, fill);
            canvas.DrawCircle(to, 4f, ring);
        }
    }

    private static void DrawPoint(SKCanvas canvas, SKPoint at, AnchorHandleKind kind, bool selected)
    {
        using var fill = new SKPaint { Color = selected ? Accent : SKColors.White, IsAntialias = true };
        using var stroke = Stroke(selected ? SKColors.White : Accent, 1.5f);
        if (kind == AnchorHandleKind.Smooth)
        {
            canvas.DrawCircle(at, PointHalfPx + 0.5f, fill);
            canvas.DrawCircle(at, PointHalfPx + 0.5f, stroke);
        }
        else
        {
            var rect = new SKRect(at.X - PointHalfPx, at.Y - PointHalfPx, at.X + PointHalfPx, at.Y + PointHalfPx);
            canvas.DrawRect(rect, fill);
            canvas.DrawRect(rect, stroke);
        }
    }

    private void DrawPoint(SKCanvas canvas, ShapeAnchor anchor, bool selected) => DrawPoint(canvas, Screen(anchor.Point), anchor.HandleKind, selected);

    /// <summary>A panel's frame in screen space: its box for a rectangle (and a cloud, picked by its box), its outline for any other shape - two slanted halves' boxes overlap.</summary>
    private void DrawPanelFrame(SKCanvas canvas, Panel panel, SKPaint paint)
    {
        if (!PanelShapeHits.IsShaped(panel))
        {
            canvas.DrawRect(Screen(AnchorRing.BoundingBox(panel.Shape.Anchors)), paint);
            return;
        }
        using var outline = PanelRenderer.ToSkPath(panel.Shape);
        using var onScreen = new SKPath();
        outline.Transform(SKMatrix.CreateScaleTranslation((float)_scene.Zoom, (float)_scene.Zoom, (float)_scene.Offset.X, (float)_scene.Offset.Y), onScreen);
        canvas.DrawPath(onScreen, paint);
    }

    /// <summary>The dots at the ends of the slants the selected half shares: drag one to lean the slant, both halves following (docs/panel-shapes.md).</summary>
    private void DrawSlantHandles(SKCanvas canvas, PanelId selectedId)
    {
        if (!_scene.Document.Panels.TryGetValue(selectedId, out var panel) || panel.Kind != PanelKind.Slanted)
            return;
        using var fill = new SKPaint { Color = TailHandle, IsAntialias = true };
        using var ring = Stroke(SKColors.White, 1.5f);
        foreach (var slant in PanelSlants.Of(_scene.Document.Panels.Values, selectedId))
        {
            foreach (var end in new[] { slant.StartPoint, slant.EndPoint })
            {
                canvas.DrawCircle(Screen(end), 5.5f, fill);
                canvas.DrawCircle(Screen(end), 5.5f, ring);
            }
        }
    }

    /// <summary>A panel without a border only shows through what's in it; a faint outline shows where it is, so it can still be found, filled or selected. Not printed.</summary>
    private void DrawBorderlessPanelOutlines(SKCanvas canvas)
    {
        using var faint = Stroke(Accent.WithAlpha(70), 1f);
        faint.PathEffect = SKPathEffect.CreateDash([2, 4], 0);
        foreach (var panel in _scene.Document.Panels.Values)
        {
            if (panel.Borderless)
                DrawPanelFrame(canvas, panel, faint);
        }
    }

    /// <summary>Every item a Shift+click multi-selection added beyond the primary: a plain dashed outline, matching the primary's own box but with no handles - those stay on the primary.</summary>
    private void DrawExtraSelectionOutlines(SKCanvas canvas)
    {
        if (_scene.ExtraSelectionBounds is not { Count: > 0 } extras)
            return;
        using var box = Stroke(Accent, 1f);
        box.PathEffect = SKPathEffect.CreateDash([4, 3], 0);
        foreach (var bounds in extras)
            canvas.DrawRect(Screen(bounds), box);
    }

    /// <summary>Bare text with nothing typed in it draws nothing on the page; a faint outline shows where it is, so it can still be found, filled in or deleted. Not printed.</summary>
    private void DrawEmptyTextOutlines(SKCanvas canvas)
    {
        using var faint = Stroke(Accent.WithAlpha(90), 1f);
        faint.PathEffect = SKPathEffect.CreateDash([3, 3], 0);
        foreach (var panel in _scene.Document.Panels.Values)
        {
            foreach (var element in panel.Elements)
            {
                if (element is TextElement { Style: { BoxFill: null, BoxStroke: null } } text && string.IsNullOrWhiteSpace(text.Text) && text.Id != _scene.EditingText)
                {
                    using var turned = new SKAutoCanvasRestore(canvas);
                    Turn(canvas, PanelElements.Frame(text));
                    canvas.DrawRect(Screen(text.Bounds), faint);
                }
            }
        }
    }

    /// <summary>A dashed box around the figure, resize handles on its two top corners (it scales about its feet) and a marker on the ground point.</summary>
    private void DrawCharacterSelection(SKCanvas canvas, ProjectModel.Issues.CharacterInstance instance, RotatedRect frame)
    {
        var rect = Screen(frame.Rect);
        using (var turned = new SKAutoCanvasRestore(canvas))
        using (var box = Stroke(Accent, 1f))
        {
            Turn(canvas, frame);
            box.PathEffect = SKPathEffect.CreateDash([4, 3], 0);
            canvas.DrawRect(rect, box);
            DrawSquareHandle(canvas, new SKPoint(rect.Left, rect.Top), Accent);
            DrawSquareHandle(canvas, new SKPoint(rect.Right, rect.Top), Accent);
            DrawRotateHandle(canvas, frame.Rect);
        }

        DrawLimbHandles(canvas);

        // Hips, chest, head: hollow rings, so they read apart from the hand/foot dots.
        using (var trunkFill = new SKPaint { Color = SKColors.White, IsAntialias = true })
        using (var trunkRing = Stroke(PoseHandle, 2.5f))
        {
            foreach (var handle in _scene.TrunkHandles ?? [])
            {
                var p = Screen(handle);
                canvas.DrawCircle(p, 5.5f, trunkFill);
                canvas.DrawCircle(p, 5.5f, trunkRing);
            }
        }

        var ground = Screen(instance.Placement.Ground);
        using var fill = new SKPaint { Color = TailHandle, IsAntialias = true };
        using var outline = Stroke(SKColors.White, 1.5f);
        using var diamond = new SKPathBuilder();
        diamond.MoveTo(ground.X, ground.Y - 5);
        diamond.LineTo(ground.X + 5, ground.Y);
        diamond.LineTo(ground.X, ground.Y + 5);
        diamond.LineTo(ground.X - 5, ground.Y);
        diamond.Close();
        using var path = diamond.Detach();
        canvas.DrawPath(path, fill);
        canvas.DrawPath(path, outline);
    }

    /// <summary>The dots that pose limbs - the selected character's, or a selected arm or leg of its own.</summary>
    private void DrawLimbHandles(SKCanvas canvas)
    {
        // Hands and feet: drag one to pose that limb.
        using (var limbFill = new SKPaint { Color = PoseHandle, IsAntialias = true })
        using (var limbRing = Stroke(SKColors.White, 1.5f))
        {
            foreach (var handle in _scene.LimbHandles ?? [])
            {
                var p = Screen(handle);
                canvas.DrawCircle(p, 5.5f, limbFill);
                canvas.DrawCircle(p, 5.5f, limbRing);
            }
        }

        // Elbows and knees: smaller squares in the same green, so they read apart from the hand/foot dots but stay in the same family.
        foreach (var handle in _scene.BendHandles ?? [])
            DrawSquareHandle(canvas, Screen(handle), PoseHandle, 3.5f);
    }

    private void DrawGutter(SKCanvas canvas, GutterHit gutter)
    {
        var vertical = gutter.Drag.Orientation == BoundaryOrientation.Vertical;
        var gap = Math.Max(gutter.Drag.Gap, 0);
        var mm = vertical
            ? Rect2D.FromEdges(gutter.Position, gutter.SpanStart, gutter.Position + gap, gutter.SpanEnd)
            : Rect2D.FromEdges(gutter.SpanStart, gutter.Position, gutter.SpanEnd, gutter.Position + gap);
        var rect = Screen(mm);
        // Always at least a few pixels thick, so a zero-width boundary still shows.
        if (vertical && rect.Width < 4) rect.Inflate((4 - rect.Width) / 2, 0);
        if (!vertical && rect.Height < 4) rect.Inflate(0, (4 - rect.Height) / 2);

        using var fill = new SKPaint { Color = TailHandle.WithAlpha(150), IsAntialias = true };
        canvas.DrawRect(rect, fill);
    }

    private static void DrawSquareHandle(SKCanvas canvas, SKPoint center, SKColor color, float half = 4.5f)
    {
        var rect = new SKRect(center.X - half, center.Y - half, center.X + half, center.Y + half);
        using var fill = new SKPaint { Color = SKColors.White, IsAntialias = true };
        using var stroke = Stroke(color, 1.5f);
        canvas.DrawRect(rect, fill);
        canvas.DrawRect(rect, stroke);
    }

    private static SKPaint Stroke(SKColor color, float width) =>
        new() { Color = color, Style = SKPaintStyle.Stroke, StrokeWidth = width, IsAntialias = true };

    private static SKPoint[] Corners(SKRect r) =>
        [new(r.Left, r.Top), new(r.Right, r.Top), new(r.Right, r.Bottom), new(r.Left, r.Bottom)];

    private float ScreenX(double x) => (float)(_scene.Offset.X + x * _scene.Zoom);
    private float ScreenY(double y) => (float)(_scene.Offset.Y + y * _scene.Zoom);
    private SKPoint Screen(Point2D p) => new(ScreenX(p.X), ScreenY(p.Y));
    private SKRect Screen(Rect2D r) => new(ScreenX(r.Left), ScreenY(r.Top), ScreenX(r.Right), ScreenY(r.Bottom));

    private static SKRect ToSk(Rect2D r) => new((float)r.Left, (float)r.Top, (float)r.Right, (float)r.Bottom);
}

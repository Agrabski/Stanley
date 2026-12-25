using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Stanley.Editing;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.Rendering;
using Stanley.EditorFramework;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// The page itself: draws the document at the current zoom and turns pointer input
/// into editor gestures. The document is in millimetres; this control owns the
/// millimetre-to-screen transform (<see cref="Zoom"/> pixels per mm plus a pan offset),
/// so every handle and hit radius is a constant size on screen whatever the zoom.
/// </summary>
public sealed partial class PageCanvasControl : Control
{
    /// <summary>Pixels per millimetre at 100% - the page on screen at its real printed size on a standard 96 DPI display.</summary>
    public const double ActualSizeZoom = 96.0 / 25.4;
    public const double MinZoom = ActualSizeZoom * 0.1;
    public const double MaxZoom = ActualSizeZoom * 16;

    private const double HitRadiusPx = 9;

    /// <summary>How near (screen px) the outline of a shape whose points are being edited a press must be to add a point there.</summary>
    private const double OutlineHitPx = 6;
    private const double EdgeBandPx = 6;
    private const double SnapDistancePx = 8;
    private const double DragThresholdPx = 4;
    private const double FitPaddingPx = 28;

    /// <summary>How far (screen px) a smoothed pen stroke may stray from the pointer's path, and how near its start (px) it must end to close into a shape.</summary>
    private const double FreehandTolerancePx = 0.8;
    private const double CloseDistancePx = 12;

    private PageEditorViewModel? _viewModel;
    private double _zoom = 2;
    private Vector _offset;
    private bool _fitMode = true;
    private bool _spaceHeld;

    private DragKind _drag = DragKind.None;
    private Point _pressScreen;
    private Point2D _pressPage;
    private PanelId? _dragPanelId;
    private int _dragBubbleIndex = -1;
    private int _dragCharacterIndex = -1;
    private int _dragElementIndex = -1;
    private readonly List<Point2D> _trail = [];
    private bool _dragMoved;
    private double _dragStartUnit;
    private Limb _dragLimb;
    private TrunkPart _dragTrunk;
    private double _dragStartGroundY;
    private int _dragTailIndex = -1;
    private RectEdges _dragEdges;
    private Rect2D _dragStartBounds;

    /// <summary>The box, turned as it is, of the character or element being resized or rotated, as the drag began.</summary>
    private RotatedRect _dragStartFrame;
    private GutterHit? _dragGutter;
    private Vector _panStartOffset;
    private Rect2D? _rubberBand;

    private GutterHit? _hoverGutter;
    private PanelId? _hoverPanelId;
    private Hit? _hoverHit;
    private bool _altHeld;

    /// <summary>The drag is moving a copy (Alt+drag) rather than the thing itself.</summary>
    private bool _duplicating;

    // Edit Points: the point (or one of its handles) being dragged, where it was when the drag
    // began, and the spot on the outline under the pointer, where a click would add a point.
    private int _dragPointIndex = -1;
    private HandleSide _dragHandleSide;
    private Point2D _dragStartPoint;
    private Point2D _dragAnchorPoint;
    private Point2D? _pointGhost;

    /// <summary>The point the last click on the outline added - the second click of a double-click lands on it, and mustn't then flip it smooth or sharp.</summary>
    private int _pointAddedByLastClick = -1;

    // The Freeform tool's shape so far: the points placed, the panel it's going into and where
    // the pointer is, for the edge the next click would add.
    private readonly List<ShapeAnchor> _freeform = [];
    private PanelId? _freeformPanel;
    private Point2D? _freeformPointer;

    private readonly Dictionary<StandardCursorType, Cursor> _cursors = new();

    public PageCanvasControl()
    {
        ClipToBounds = true;
        Focusable = true;
        ActualThemeVariantChanged += (_, _) => InvalidateVisual();

        // A character dragged out of the Characters pane, or a picture file dragged in from
        // outside the app, is placed where it's dropped.
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragOverHandler(this, OnDragOver);
        DragDrop.AddDropHandler(this, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (AssetSharing.DroppedFile(e.DataTransfer) != null)
            return; // the window's: it opens in My Assets wherever it's dropped
        var vm = _viewModel;
        var page = ControlToPage(e.GetPosition(this));
        e.DragEffects = vm != null && PanelAt(page) != null
            && (e.DataTransfer.Contains(CharacterDrag.Format) || (vm.CanImportPictures && e.DataTransfer.Contains(DataFormat.File)))
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e) => Guarded.Run(() => OnDropAsync(e), N("add what was dropped"), message => _viewModel?.ShowProblem(message));

    private async Task OnDropAsync(DragEventArgs e)
    {
        if (_viewModel is not { } vm || AssetSharing.DroppedFile(e.DataTransfer) != null)
            return;
        var page = ControlToPage(e.GetPosition(this));

        if (e.DataTransfer.TryGetValue(CharacterDrag.Format) is { } characterId
            && ProjectModel.Ids.CharacterId.TryParse(characterId, null, out var id))
        {
            if (PanelAt(page) is { } panelId)
            {
                vm.InsertCharacter(id, panelId, page);
                Focus();
            }
            e.Handled = true;
            return;
        }

        // A picture dragged in from the OS (a file manager, a browser download) lands in the
        // panel under the pointer, just like Insert > Picture would place it.
        if (!vm.CanImportPictures || PanelAt(page) is not { } dropPanel || e.DataTransfer.TryGetFiles() is not { Length: > 0 } files)
            return;
        e.Handled = true;

        var request = new PictureImportRequest(dropPanel, AsBackground: false);
        foreach (var item in files)
        {
            if (item is not IStorageFile file)
                continue;
            try
            {
                await using var stream = await file.OpenReadAsync();
                using var memory = new MemoryStream();
                await stream.CopyToAsync(memory);
                await vm.ImportPictureAsync(request, file.Name, memory.ToArray());
            }
            catch (IOException)
            {
            }
        }
        Focus();
    }

    /// <summary>Raised when zoom or pan changes, so the ribbon's zoom readout and any overlay (the inline text editor) can follow.</summary>
    public event Action? ViewChanged;

    public PageEditorViewModel? ViewModel
    {
        get => _viewModel;
        set
        {
            if (_viewModel != null)
                _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            ClearFreeform();
            _viewModel = value;
            if (_viewModel != null)
                _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _fitMode = true;
            InvalidateArrange();
            InvalidateVisual();
            Speak(null);
        }
    }

    /// <summary>The bubble the inline text editor is open over, if any: the canvas leaves its lettering and handles off so the editor sits on a clean bubble.</summary>
    public EditingBubble? EditingBubble
    {
        get => _editingBubble;
        set
        {
            if (_editingBubble == value)
                return;
            _editingBubble = value;
            InvalidateVisual();
        }
    }

    private EditingBubble? _editingBubble;

    /// <summary>The text element the inline text editor is open over, if any: the canvas leaves its lettering (not its box) and handles off.</summary>
    public ElementId? EditingText
    {
        get => _editingText;
        set
        {
            if (_editingText == value)
                return;
            _editingText = value;
            InvalidateVisual();
        }
    }

    private ElementId? _editingText;

    /// <summary>The text being typed into as it will be once its words are kept (box grown to fit them), drawn in place of the stored element while the editor is open.</summary>
    public ProjectModel.Issues.TextElement? EditingTextDraft
    {
        get => _editingTextDraft;
        set
        {
            if (Equals(_editingTextDraft, value))
                return;
            _editingTextDraft = value;
            InvalidateVisual();
        }
    }

    private ProjectModel.Issues.TextElement? _editingTextDraft;

    // ---------------------------------------------------------------- view transform

    public double Zoom => _zoom;

    /// <summary>Zoom relative to the page's real printed size (100% = actual size).</summary>
    public double ZoomPercent => _zoom / ActualSizeZoom * 100;

    public Point PageToControl(Point2D p) => new(_offset.X + p.X * _zoom, _offset.Y + p.Y * _zoom);

    public Point2D ControlToPage(Point p) => new((p.X - _offset.X) / _zoom, (p.Y - _offset.Y) / _zoom);

    public Rect PageToControl(Rect2D r) => new(PageToControl(new Point2D(r.Left, r.Top)), PageToControl(new Point2D(r.Right, r.Bottom)));

    public void ZoomIn() => ZoomAt(ViewCenter, _zoom * 1.25);

    public void ZoomOut() => ZoomAt(ViewCenter, _zoom / 1.25);

    public void ActualSize() => ZoomAt(ViewCenter, ActualSizeZoom);

    /// <summary>Keeps the page point under <paramref name="anchor"/> fixed while zooming, so Ctrl+scroll zooms towards the cursor.</summary>
    public void ZoomAt(Point anchor, double newZoom)
    {
        newZoom = Math.Clamp(newZoom, MinZoom, MaxZoom);
        var pagePoint = ControlToPage(anchor);
        _zoom = newZoom;
        _offset = new Vector(anchor.X - pagePoint.X * _zoom, anchor.Y - pagePoint.Y * _zoom);
        _fitMode = false;
        OnViewChanged();
    }

    /// <summary>Whole page visible and centred. Stays in effect (re-fitting as the pane resizes) until the user zooms or pans.</summary>
    public void FitPage()
    {
        _fitMode = true;
        FitTo(Bounds.Size);
        OnViewChanged();
    }

    private Point ViewCenter => new(Bounds.Width / 2, Bounds.Height / 2);

    private void FitTo(Size size)
    {
        if (_viewModel == null || size.Width <= 0 || size.Height <= 0)
            return;

        var page = _viewModel.PageBounds;
        var zoomX = (size.Width - FitPaddingPx * 2) / page.Width;
        var zoomY = (size.Height - FitPaddingPx * 2) / page.Height;
        _zoom = Math.Clamp(Math.Min(zoomX, zoomY), MinZoom, MaxZoom);
        _offset = new Vector(
            (size.Width - page.Width * _zoom) / 2 - page.Left * _zoom,
            (size.Height - page.Height * _zoom) / 2 - page.Top * _zoom);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var result = base.ArrangeOverride(finalSize);
        if (_fitMode)
        {
            FitTo(finalSize);
            OnViewChanged();
        }
        return result;
    }

    private void OnViewChanged()
    {
        InvalidateVisual();
        ViewChanged?.Invoke();
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        Speak(e.PropertyName);
        if (e.PropertyName is nameof(PageEditorViewModel.Working) or nameof(PageEditorViewModel.Committed)
            or nameof(PageEditorViewModel.SelectedPanelId) or nameof(PageEditorViewModel.SelectedBubbleIndex)
            or nameof(PageEditorViewModel.ActiveGuides) or nameof(PageEditorViewModel.ActiveAlignGuides) or nameof(PageEditorViewModel.Grid)
            or nameof(PageEditorViewModel.ShowMarginGuides) or nameof(PageEditorViewModel.Folio)
            or nameof(PageEditorViewModel.SelectedCharacterIndex) or nameof(PageEditorViewModel.CharacterSnapshot)
            or nameof(PageEditorViewModel.IssueLooks) or nameof(PageEditorViewModel.SelectedElementIndex)
            or nameof(PageEditorViewModel.PictureSnapshot) or nameof(PageEditorViewModel.Fields)
            or nameof(PageEditorViewModel.SelectionCount) or nameof(PageEditorViewModel.IsEditingPoints)
            or nameof(PageEditorViewModel.SelectedPointIndex) or nameof(PageEditorViewModel.CurrentTailIndex))
            InvalidateVisual();
        if (e.PropertyName == nameof(PageEditorViewModel.Tool))
        {
            // Switching tools mid-shape keeps what the Freeform tool placed so far.
            if (_freeform.Count > 0 && _viewModel?.Tool != PageEditorTool.Freeform)
                FinishFreeform(closed: false, select: false);
            UpdateCursor(null);
        }
    }

    // ---------------------------------------------------------------- rendering

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_viewModel == null)
            return;

        context.Custom(new PageCanvasDrawOperation(new Rect(Bounds.Size), new PageCanvasScene(
            _viewModel.Working,
            _viewModel.PageBounds,
            _viewModel.Grid,
            _zoom,
            new Point2D(_offset.X, _offset.Y),
            _viewModel.SelectedPanelId,
            _viewModel.SelectedBubbleIndex,
            _drag == DragKind.None ? _hoverPanelId : null,
            _drag == DragKind.DragGutter ? CurrentDragGutter() : _drag == DragKind.None ? _hoverGutter : null,
            _viewModel.ActiveGuides,
            _rubberBand,
            _drag == DragKind.CreateBubble,
            _viewModel.ShowMarginGuides,
            _viewModel.Folio,
            ActualThemeVariant == ThemeVariant.Dark,
            _viewModel.CharacterSnapshot,
            _viewModel.IssueLooks,
            _viewModel.SelectedCharacterIndex,
            _viewModel.SelectedCharacter is { } selectedCharacter ? _viewModel.CharacterFrame(selectedCharacter) : null,
            _viewModel.SelectedCharacter is { } posed ? _viewModel.LimbHandles(posed).Select(h => h.Point).ToList() : _viewModel.LimbElementHandles.Take(1).ToList(),
            _viewModel.SelectedCharacter is { } bent ? _viewModel.BendHandles(bent).Select(h => h.Point).ToList() : _viewModel.LimbElementHandles.Skip(1).ToList(),
            _viewModel.SelectedCharacter is { } trunk ? _viewModel.TrunkHandles(trunk).Select(h => h.Point).ToList() : null,
            _editingBubble,
            _viewModel.SelectedElementIndex,
            _editingText,
            _viewModel.PictureSnapshot,
            _viewModel.Fields,
            _viewModel.ExtraSelectionBounds,
            _editingTextDraft,
            _viewModel.IsEditingPoints,
            _viewModel.SelectedPointIndex,
            _drag == DragKind.None ? _pointGhost : null,
            FreeformDraft(),
            _freeformPanel is { } freeformPanel && _viewModel.Working.Panels.ContainsKey(freeformPanel) ? _viewModel.PanelBounds(freeformPanel) : null,
            _drag == DragKind.None ? _freeformPointer : null,
            _viewModel.CurrentTailIndex,
            _viewModel.CanRotate,
            _viewModel.ActiveAlignGuides,
            _editingText is null ? _viewModel.TextBendHandle : null)));
    }

    /// <summary>The Freeform tool's shape so far, in the current pen - closed (and filled) when the pointer is on the first point, where a click closes it.</summary>
    private ProjectModel.Issues.ShapeElement? FreeformDraft() =>
        _freeform.Count == 0 || _viewModel is not { } vm
            ? null
            : new ProjectModel.Issues.ShapeElement(default, vm.CurrentElementLayer, _freeform.ToList(), FreeformWouldClose(_freeformPointer), vm.CurrentShapeStyle);

    /// <summary>The gutter being dragged, re-read from the live document so the highlight follows it.</summary>
    private GutterHit? CurrentDragGutter()
    {
        if (_dragGutter == null || _viewModel == null || _dragGutter.Drag.PanelsBefore.Count == 0)
            return _dragGutter;
        var id = _dragGutter.Drag.PanelsBefore[0];
        if (!_viewModel.Working.Panels.ContainsKey(id))
            return _dragGutter;
        var bounds = _viewModel.PanelBounds(id);
        var position = _dragGutter.Drag.Orientation == BoundaryOrientation.Vertical ? bounds.Right : bounds.Bottom;
        return _dragGutter with { Position = position };
    }

    // ---------------------------------------------------------------- hit testing

    private enum HitKind
    {
        None,
        ShapePoint,
        ShapeHandle,
        ShapeOutline,
        TailTarget,
        TailBase,
        TailBend,
        TextBend,
        TrailTarget,
        TrailBase,
        BubbleHandle,
        LimbHandle,
        BendHandle,
        TrunkHandle,
        CharacterHandle,
        LimbElementTip,
        LimbElementJoint,
        ElementHandle,
        RotateHandle,
        PanelCorner,
        Gutter,
        SlantEnd,
        SlantBody,
        BubbleBody,
        ElementBody,
        CharacterBody,
        PanelEdge,
        PanelBody
    }

    private sealed record Hit(
        HitKind Kind,
        PanelId? PanelId = null,
        int BubbleIndex = -1,
        int TailIndex = -1,
        int CharacterIndex = -1,
        int ElementIndex = -1,
        Limb Limb = Limb.LeftArm,
        TrunkPart Trunk = TrunkPart.Hips,
        RectEdges Edges = RectEdges.None,
        GutterHit? Gutter = null,
        int PointIndex = -1,
        HandleSide Side = HandleSide.Out,
        int Segment = -1,
        double T = 0,
        PanelSlant? Slant = null,
        SlantGrip Grip = SlantGrip.Whole);

    /// <summary>
    /// What's under a point, in priority order: while a shape's points are being edited, the
    /// selected point's curve handles, its points and its outline come first (<see cref="PointAt"/>);
    /// then the selected bubble's own handles (they sit on top), then the selected character's
    /// pose handles (hand/foot, then elbow/knee, then trunk) and resize handles, the selected
    /// element's resize handles, the handle that turns either, panel corners and gutters, then bubble bodies (so a bubble
    /// flush against a panel edge is still grabbable), foreground elements, characters, panel edges, background
    /// elements (scenery covering a panel mustn't stop its edges being dragged), and last
    /// panel bodies - front to back, the way they're drawn.
    /// </summary>
    private Hit HitTest(Point2D p)
    {
        var vm = _viewModel!;
        var doc = vm.Working;
        var tol = HitRadiusPx / _zoom;

        if (vm.IsEditingPoints && vm.PointShape is { } edited && vm.SelectedPanelId is { } editedPanel && PointAt(edited, editedPanel, p, tol) is { } pointHit)
            return pointHit;

        if (vm.SelectedBubble is { } selected && vm.SelectedPanelId is { } selectedPanel)
        {
            for (var t = selected.Tails.Count - 1; t >= 0; t--)
            {
                if (Dist(selected.Tails[t].Target, p) <= tol)
                    return new Hit(HitKind.TailTarget, selectedPanel, vm.SelectedBubbleIndex, t);
            }
            for (var t = selected.Tails.Count - 1; t >= 0; t--)
            {
                if (Dist(AnchorRing.PointAt(selected.Shape.Anchors, selected.Tails[t].AttachmentT), p) <= tol)
                    return new Hit(HitKind.TailBase, selectedPanel, vm.SelectedBubbleIndex, t);
            }
            for (var t = selected.Tails.Count - 1; t >= 0; t--)
            {
                if (PageCanvasDrawOperation.TailBendHandle(selected, t, _zoom) is { } middle && Dist(middle, p) <= tol)
                    return new Hit(HitKind.TailBend, selectedPanel, vm.SelectedBubbleIndex, t);
            }
            var handleEdges = HitHandles(AnchorRing.BoundingBox(selected.Shape.Anchors), p, tol, includeMidpoints: true);
            if (handleEdges != RectEdges.None)
                return new Hit(HitKind.BubbleHandle, selectedPanel, vm.SelectedBubbleIndex, Edges: handleEdges);
        }

        if (vm.SelectedCharacter is { } character && vm.SelectedPanelId is { } characterPanel)
        {
            foreach (var (limb, point) in vm.LimbHandles(character))
            {
                if (Dist(point, p) <= tol)
                    return new Hit(HitKind.LimbHandle, characterPanel, CharacterIndex: vm.SelectedCharacterIndex, Limb: limb);
            }
            foreach (var (limb, point) in vm.BendHandles(character))
            {
                if (Dist(point, p) <= tol)
                    return new Hit(HitKind.BendHandle, characterPanel, CharacterIndex: vm.SelectedCharacterIndex, Limb: limb);
            }
            foreach (var (part, point) in vm.TrunkHandles(character))
            {
                if (Dist(point, p) <= tol)
                    return new Hit(HitKind.TrunkHandle, characterPanel, CharacterIndex: vm.SelectedCharacterIndex, Trunk: part);
            }
            var frame = vm.CharacterFrame(character);
            var edges = HitHandles(frame.Rect, frame.ToLocal(p), tol, includeMidpoints: false);
            if (edges.HasFlag(RectEdges.Top)) // the bottom corners have no handles: it's sized about its feet
                return new Hit(HitKind.CharacterHandle, characterPanel, CharacterIndex: vm.SelectedCharacterIndex, Edges: edges);
            if (OnRotateHandle(frame, p, tol))
                return new Hit(HitKind.RotateHandle, characterPanel, CharacterIndex: vm.SelectedCharacterIndex);
        }

        // A shape whose points are being edited has its points to grab instead of a box to resize.
        if (vm.SelectedElement is { } element && vm.SelectedPanelId is { } elementPanel && element.Id != _editingText && !vm.IsEditingPoints)
        {
            // Before the box's own handles: a text bent as far as it goes has its dot near one of them.
            if (vm.TextBendHandle is { } textBend && Dist(textBend, p) <= tol)
                return new Hit(HitKind.TextBend, elementPanel, ElementIndex: vm.SelectedElementIndex);
            if (vm.LimbElementHandles is [var limbTip, var limbJoint])
            {
                if (Dist(limbTip, p) <= tol)
                    return new Hit(HitKind.LimbElementTip, elementPanel, ElementIndex: vm.SelectedElementIndex);
                if (Dist(limbJoint, p) <= tol)
                    return new Hit(HitKind.LimbElementJoint, elementPanel, ElementIndex: vm.SelectedElementIndex);
            }
            var frame = ProjectModel.Issues.PanelElements.Frame(element);
            var handleEdges = HitHandles(frame.Rect, frame.ToLocal(p), tol, includeMidpoints: true);
            if (handleEdges != RectEdges.None)
                return new Hit(HitKind.ElementHandle, elementPanel, ElementIndex: vm.SelectedElementIndex, Edges: handleEdges);
            if (OnRotateHandle(frame, p, tol))
                return new Hit(HitKind.RotateHandle, elementPanel, ElementIndex: vm.SelectedElementIndex);
            // Selected speed lines keep their clear circle even where a character stands in it
            // (the usual place for one), so dragging there always moves where the lines radiate from.
            if (element is ProjectModel.Issues.SpeedLinesElement speedLines && InEllipse(speedLines.Focus, p))
                return new Hit(HitKind.ElementBody, elementPanel, ElementIndex: vm.SelectedElementIndex);
        }

        // A selected cloud's own trail - nothing more specific (bubble/character/element) is
        // selected in it by this point, or one of the blocks above would already have matched.
        if (vm.IsPanelContext && vm.SelectedPanel is { Kind: PanelKind.Cloud, Trail: { } trail } cloud && vm.SelectedPanelId is { } trailPanel)
        {
            if (Dist(trail.Target, p) <= tol)
                return new Hit(HitKind.TrailTarget, trailPanel);
            if (Dist(AnchorRing.PointAt(cloud.Shape.Anchors, trail.AttachmentT), p) <= tol)
                return new Hit(HitKind.TrailBase, trailPanel);
        }

        // The dots at the ends of the selected half's slants (docs/panel-shapes.md).
        if (SlantEndAt(p, tol) is { } slantEnd)
            return slantEnd;

        // A locked layout offers no panel handles, edges or gutters to grab.
        foreach (var id in doc.LayoutLocked ? [] : doc.PanelOrder)
        {
            if (!doc.Panels.TryGetValue(id, out var panel))
                continue;
            var edges = PanelCornerAt(panel, p, tol);
            if (edges != RectEdges.None)
                return new Hit(HitKind.PanelCorner, id, Edges: edges);
        }

        // What's in a panel wins over the gutter's grab band reaching into it, as over its edge
        // band below (#30: a character standing on the bottom of a panel couldn't be clicked by
        // her feet) - the gutter itself, between the panels, is still there to drag.
        if (StackedAt(p) is { } stacked)
            return stacked;

        // A slanted gutter is a gutter too, and comes first: its two halves' boxes can lie a gutter apart as well.
        if (SlantBodyAt(p) is { } slantBody)
            return slantBody;

        if (!doc.LayoutLocked && PanelGutters.FindAt(doc.Panels.Values, p, EdgeBandPx / _zoom) is { } gutter)
            return new Hit(HitKind.Gutter, Gutter: gutter);

        var band = EdgeBandPx / _zoom;
        for (var i = doc.PanelOrder.Count - 1; i >= 0; i--)
        {
            var id = doc.PanelOrder[i];
            if (!doc.Panels.TryGetValue(id, out var panel))
                continue;
            var bounds = AnchorRing.BoundingBox(panel.Shape.Anchors);
            if (!PanelShapeHits.Contains(panel, p))
                continue;

            if (!doc.LayoutLocked)
            {
                var edges = RectEdges.None;
                if (p.X - bounds.Left <= band) edges |= RectEdges.Left;
                if (bounds.Right - p.X <= band) edges |= RectEdges.Right;
                if (p.Y - bounds.Top <= band) edges |= RectEdges.Top;
                if (bounds.Bottom - p.Y <= band) edges |= RectEdges.Bottom;
                // A panel that isn't a rectangle is resized by its border too, where that runs inside its box.
                if (edges == RectEdges.None && PanelShapeHits.IsShaped(panel))
                    edges = PanelShapeHits.BorderEdges(panel, p, band);
                if (edges != RectEdges.None)
                    return new Hit(HitKind.PanelEdge, id, Edges: edges);
            }
            return SceneryAt(p, id, panel) ?? new Hit(HitKind.PanelBody, id);
        }

        return new Hit(HitKind.None);
    }

    /// <summary>Whether <paramref name="p"/> is on the round handle over the selection that turns it.</summary>
    private bool OnRotateHandle(RotatedRect frame, Point2D p, double tol) =>
        _viewModel!.CanRotate && Dist(PageCanvasDrawOperation.RotateHandle(frame.Rect, _zoom), frame.ToLocal(p)) <= tol;

    /// <summary>
    /// What of the shape being edited is under <paramref name="p"/>: one of the selected point's
    /// curve handles (they sit over everything), the nearest point, or the outline - where a
    /// press adds a point - else null.
    /// </summary>
    private Hit? PointAt(ProjectModel.Issues.ShapeElement shape, PanelId panelId, Point2D p, double tol)
    {
        var vm = _viewModel!;
        var element = vm.SelectedElementIndex;
        if (vm.SelectedPointIndex >= 0)
        {
            foreach (var (side, handle) in ShapePointEditing.VisibleHandles(shape, vm.SelectedPointIndex))
            {
                if (Dist(handle, p) <= tol)
                    return new Hit(HitKind.ShapeHandle, panelId, ElementIndex: element, PointIndex: vm.SelectedPointIndex, Side: side);
            }
        }

        var nearest = -1;
        var nearestDistance = tol;
        for (var i = 0; i < shape.Anchors.Count; i++)
        {
            var d = Dist(shape.Anchors[i].Point, p);
            if (d <= nearestDistance)
                (nearest, nearestDistance) = (i, d);
        }
        if (nearest >= 0)
            return new Hit(HitKind.ShapePoint, panelId, ElementIndex: element, PointIndex: nearest);

        return ShapePointEditing.Nearest(shape, p) is { } spot && spot.Distance <= OutlineHitPx / _zoom
            ? new Hit(HitKind.ShapeOutline, panelId, ElementIndex: element, Segment: spot.Segment, T: spot.T)
            : null;
    }

    /// <summary>
    /// The frontmost bubble, character or in-front drawing under <paramref name="p"/>: panel by
    /// panel from the top one down, and within a panel from the front of its stack
    /// (<see cref="PanelStack.Order"/>) to the back - the order they're drawn in, so what looks
    /// on top is what a click gets, wherever the stack has been arranged to put it. Drawings
    /// behind the characters are left for <see cref="SceneryAt"/>.
    /// </summary>
    private Hit? StackedAt(Point2D p)
    {
        var doc = _viewModel!.Working;
        var tol = HitRadiusPx / 2 / _zoom;
        for (var i = doc.PanelOrder.Count - 1; i >= 0; i--)
        {
            var id = doc.PanelOrder[i];
            if (!doc.Panels.TryGetValue(id, out var panel) || !PanelShapeHits.Contains(panel, p))
                continue;
            var order = ProjectModel.Issues.PanelStack.Order(panel);
            for (var s = order.Count - 1; s >= 0; s--)
            {
                var item = order[s];
                switch (item.Kind)
                {
                    case ProjectModel.Issues.StackKind.Bubble:
                        using (var path = BubbleRenderer.BuildRenderPath(panel.Bubbles[item.Index], PageCanvasDrawOperation.TailBaseHalfWidthMm))
                        {
                            if (path.Contains((float)p.X, (float)p.Y))
                                return new Hit(HitKind.BubbleBody, id, item.Index);
                        }
                        break;
                    case ProjectModel.Issues.StackKind.Character when HitsCharacter(panel.CharacterInstances[item.Index], p, ProjectModel.Issues.PanelStack.Division(order, item.Index), item.Part):
                        return new Hit(HitKind.CharacterBody, id, CharacterIndex: item.Index);
                    case ProjectModel.Issues.StackKind.Element when panel.Elements[item.Index].Layer == ProjectModel.Issues.ElementLayer.Foreground && ElementRenderer.Hits(panel.Elements[item.Index], p, tol):
                        return new Hit(HitKind.ElementBody, id, ElementIndex: item.Index);
                }
            }
        }
        return null;
    }

    /// <summary>The topmost drawing behind the characters under <paramref name="p"/> in one panel - only where it shows, inside the panel. It loses to the panel's edges, so scenery covering a panel never stops it being resized.</summary>
    private Hit? SceneryAt(Point2D p, PanelId id, ProjectModel.Issues.Panel panel)
    {
        var tol = HitRadiusPx / 2 / _zoom;
        for (var e = panel.Elements.Count - 1; e >= 0; e--)
        {
            if (panel.Elements[e].Layer == ProjectModel.Issues.ElementLayer.Background && ElementRenderer.Hits(panel.Elements[e], p, tol))
                return new Hit(HitKind.ElementBody, id, ElementIndex: e);
        }
        return null;
    }

    private static ProjectModel.Characters.BodyPart PartOf(Limb limb) => limb switch
    {
        Limb.LeftArm => ProjectModel.Characters.BodyPart.LeftArm,
        Limb.RightArm => ProjectModel.Characters.BodyPart.RightArm,
        Limb.LeftLeg => ProjectModel.Characters.BodyPart.LeftLeg,
        _ => ProjectModel.Characters.BodyPart.RightLeg
    };

    /// <summary>
    /// Right-clicking an arm (a leg, a head) that lies over or under something offers to change
    /// that, in as many words: "Near arm in front of the box". With several things there, a submenu
    /// names them, and everything at once. One that's been put somewhere can be put back.
    /// </summary>
    private static List<Control> LimbItems(PageEditorViewModel vm, PanelId panelId, int index, ProjectModel.Characters.BodyPart? limb)
    {
        var items = new List<Control>();
        if (limb is not { } part || vm.SelectedCharacter is not { } instance)
            return items;
        var label = T(ProjectModel.Characters.BodyParts.Label(part, instance.Pose.ViewAngle, instance.Placement.Mirrored));
        var neighbours = vm.LimbNeighbours(panelId, index, part);
        foreach (var inFront in new[] { true, false })
        {
            var choices = neighbours.Where(n => inFront ? !n.IsInFront : !n.IsBehind).ToList();
            if (neighbours.Count == 1 && choices.Count == 1)
                items.Add(Item(inFront ? T("{0} in front of {1}", label, choices[0].Name) : T("{0} behind {1}", label, choices[0].Name), () => vm.PutLimbNextTo(panelId, index, part, choices[0], inFront)));
            else if (choices.Count > 0)
            {
                var menu = new MenuItem { Header = inFront ? T("{0} in front of", label) : T("{0} behind", label) };
                menu.ItemsSource = new List<Control> { Item(T("Everything it touches"), () => vm.PutLimb(panelId, index, part, inFront)), new Separator() }
                    .Concat(choices.Select(n => Item(char.ToUpperInvariant(n.Name[0]) + n.Name[1..], () => vm.PutLimbNextTo(panelId, index, part, n, inFront)))).ToList();
                items.Add(menu);
            }
        }
        if (vm.IsLimbLifted(panelId, index, part))
            items.Add(Item(T("Put the {0} back with the body", char.ToLowerInvariant(label[0]) + label[1..]), () => vm.PutLimbBack(panelId, index, part)));
        return items;
    }

    /// <summary>
    /// Right-click › This panel only: take something off or put something on, change how
    /// something is worn (its style), recolour or re-pattern a colour slot - for this one
    /// panel (sunglasses for one shot) - or go back to the look.
    /// </summary>
    private MenuItem PanelOnlyMenu(PageEditorViewModel vm, ProjectModel.Ids.PanelId panelId, int index)
    {
        var menu = new MenuItem { Header = T("This panel only") };
        var items = new List<object>();
        if (vm.PanelView(panelId, index) is { } shown)
        {
            var worn = ProjectModel.Characters.CharacterLooks.Resolve(shown).Stickers;
            if (worn.Count > 0)
                items.Add(new MenuItem
                {
                    Header = T("Take off"),
                    ItemsSource = worn.Select(w => Item(T(w.Asset.Sticker.Name), () => vm.EditPanelLook(panelId, index, c => LookEditing.TakeOff(c, w.Asset.Id)))).ToList()
                });
            var spare = shown.Wardrobe.Stickers.Values.Where(a => worn.All(w => w.Asset.Id != a.Id)).OrderBy(a => a.Sticker.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (spare.Count > 0)
                items.Add(new MenuItem
                {
                    Header = T("Put on"),
                    ItemsSource = spare.Select(a => Item(T(a.Sticker.Name), () => vm.EditPanelLook(panelId, index, c => LookEditing.Wear(c, a)))).ToList()
                });
            // How things are worn: the hood up for this shot, the cap turned backwards.
            var styled = vm.PanelStyles(panelId, index);
            if (styled.Count > 0)
                items.Add(new MenuItem
                {
                    Header = T("Style"),
                    ItemsSource = styled.Select(s => new MenuItem
                    {
                        Header = s.Name,
                        ItemsSource = s.Styles.Select(style => Item((style.IsCurrent ? "✓ " : "") + style.Label,
                            () => vm.SetPanelStyle(panelId, index, s.Sticker, style.Variant))).ToList()
                    }).ToList()
                });
            // Each worn hair piece (and animal ears or tail) can take its own colour for this panel (a fringe that's purple
            // in one flashback), right after Hair; streaks are each coloured on their own, not here.
            var inUse = LookEditing.ColorSlotsInUse(shown).Where(slot => slot != ProjectModel.Characters.StickerSlots.StreakColor).ToList();
            var pieces = ProjectModel.Characters.StickerSlots.HairFollowers
                .Where(slot => shown.Stickers.TryGetValue(slot, out var ids) && ids.Count > 0 && !inUse.Contains(slot)).ToList();
            var hairAt = inUse.IndexOf(ProjectModel.Characters.StickerSlots.Hair);
            var slots = inUse.Take(hairAt + 1).Concat(pieces).Concat(inUse.Skip(hairAt + 1)).ToList();
            items.Add(new MenuItem
            {
                Header = T("Colour"),
                ItemsSource = slots.Select(slot => new MenuItem
                {
                    Header = T(CharacterEditorViewModel.ColorSlotLabel(slot)),
                    ItemsSource = CharacterEditorViewModel.Palette(slot)
                        .Select(p => Item(T(p.Name), () => vm.EditPanelLook(panelId, index, c => LookEditing.SetColor(c, slot, p.Color)))).ToList()
                }).ToList()
            });
            var fabricSlots = slots.Where(slot => slot is not (ProjectModel.Characters.CharacterDefinition.SkinSlot or "eyes")).ToList();
            if (fabricSlots.Count > 0)
                items.Add(new MenuItem
                {
                    Header = T("Pattern"),
                    ItemsSource = fabricSlots.Select(slot => new MenuItem
                    {
                        Header = T(CharacterEditorViewModel.ColorSlotLabel(slot)),
                        ItemsSource = PanelPatterns(slot)
                            .Select(p => Item(p.Name, () => vm.EditPanelLook(panelId, index, c => LookEditing.SetFabric(c, slot,
                                p.Kind is { } kind ? new ProjectModel.Characters.Fabric(new ProjectModel.Characters.PatternFill(kind, DyeColors(kind))) : new ProjectModel.Characters.Fabric()))))
                            .ToList()
                    }).ToList()
                });
        }
        var clear = Item(T("Back to the look"), () => vm.ClearPanelLook(panelId, index));
        clear.IsEnabled = vm.Working.Panels.TryGetValue(panelId, out var panel) && index < panel.CharacterInstances.Count && panel.CharacterInstances[index].Overrides is not null;
        items.Add(new Separator());
        items.Add(clear);
        menu.ItemsSource = items;
        return menu;
    }

    /// <summary>The patterns "This panel only" offers a colour slot: hair gets its dyes (docs: modular hair), clothes their patterns.</summary>
    private static (string Name, ProjectModel.Characters.PatternKind? Kind)[] PanelPatterns(string slot) =>
        slot == ProjectModel.Characters.StickerSlots.Hair || ProjectModel.Characters.StickerSlots.HairFollowers.Contains(slot)
            ?
            [
                (T("Plain"), null), (T("Streaks"), ProjectModel.Characters.PatternKind.Streaks), (T("Tips"), ProjectModel.Characters.PatternKind.Tips),
                (T("Roots"), ProjectModel.Characters.PatternKind.Roots), (T("Ombré"), ProjectModel.Characters.PatternKind.Ombre), (T("Rainbow"), ProjectModel.Characters.PatternKind.Rainbow),
            ]
            :
            [
                (T("Plain"), null), (T("Stripes"), ProjectModel.Characters.PatternKind.Stripes), (T("Checks"), ProjectModel.Characters.PatternKind.Checks),
                (T("Plaid"), ProjectModel.Characters.PatternKind.Plaid), (T("Dots"), ProjectModel.Characters.PatternKind.Dots),
            ];

    /// <summary>A dye picked from the menu comes in a vivid purple (Rainbow in its own six); a pattern takes its default colours.</summary>
    private static IReadOnlyList<ProjectModel.Geometry.ColorValue> DyeColors(ProjectModel.Characters.PatternKind kind) => kind switch
    {
        ProjectModel.Characters.PatternKind.Rainbow => ProjectModel.Characters.PatternFill.RainbowColors,
        _ when ProjectModel.Characters.PatternFill.IsDyeKind(kind) => [ProjectModel.Geometry.ColorValue.FromHex("#8e24aa")],
        _ => []
    };

    /// <summary>A gallery's choices as a menu, the current one ticked.</summary>
    private static MenuItem ChoiceMenu(string header, IReadOnlyList<ElementChoice> choices) => new()
    {
        Header = header,
        ItemsSource = choices.Select(c => Item((c.IsCurrent ? "✓ " : "") + c.Name, () => c.Apply.Execute(null))).ToList()
    };

    /// <summary>The figure's actual silhouette, not its box - characters stand close together and overlap. Only the piece asked for, of one with limbs lifted out of it.</summary>
    private bool HitsCharacter(ProjectModel.Issues.CharacterInstance instance, Point2D p, IReadOnlyList<ProjectModel.Characters.BodyPart?>? division, ProjectModel.Characters.BodyPart? part)
    {
        var vm = _viewModel!;
        if (!Contains(vm.CharacterBounds(instance), p))
            return false;
        if (!vm.CharacterSnapshot.TryGetValue(instance.CharacterId, out var character))
            return part is null; // a missing character's placeholder box
        using var path = CharacterRenderers.Default.BuildSilhouette(character, instance.Placement, instance.Pose.ViewAngle, instance.Pose, instance.Overrides, vm.LookOf(instance),
            division is null ? null : new FigurePiece(division, part));
        return path.Contains((float)p.X, (float)p.Y);
    }

    private PanelId? PanelAt(Point2D p)
    {
        var doc = _viewModel!.Working;
        for (var i = doc.PanelOrder.Count - 1; i >= 0; i--)
        {
            if (doc.Panels.TryGetValue(doc.PanelOrder[i], out var panel) && PanelShapeHits.Contains(panel, p))
                return doc.PanelOrder[i];
        }
        return null;
    }

    /// <summary>Which edges a handle at <paramref name="p"/> drags: two for a corner, one for an edge midpoint.</summary>
    private static RectEdges HitHandles(Rect2D r, Point2D p, double tol, bool includeMidpoints)
    {
        (Point2D Point, RectEdges Edges)[] handles =
        [
            (new(r.Left, r.Top), RectEdges.Left | RectEdges.Top),
            (new(r.Right, r.Top), RectEdges.Right | RectEdges.Top),
            (new(r.Right, r.Bottom), RectEdges.Right | RectEdges.Bottom),
            (new(r.Left, r.Bottom), RectEdges.Left | RectEdges.Bottom),
        ];
        foreach (var (point, edges) in handles)
        {
            if (Dist(point, p) <= tol)
                return edges;
        }

        if (includeMidpoints)
        {
            (Point2D Point, RectEdges Edges)[] mids =
            [
                (new(r.MidX, r.Top), RectEdges.Top),
                (new(r.Right, r.MidY), RectEdges.Right),
                (new(r.MidX, r.Bottom), RectEdges.Bottom),
                (new(r.Left, r.MidY), RectEdges.Left),
            ];
            foreach (var (point, edges) in mids)
            {
                if (Dist(point, p) <= tol)
                    return edges;
            }
        }
        return RectEdges.None;
    }

    // ---------------------------------------------------------------- pointer input

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        Focus();
        if (_viewModel == null || _drag != DragKind.None)
            return;

        var point = e.GetCurrentPoint(this);
        var pos = point.Position;
        var page = ControlToPage(pos);
        _pressScreen = pos;
        _pressPage = page;
        e.Handled = true;

        if (point.Properties.IsMiddleButtonPressed || _spaceHeld || (_viewModel.Tool == PageEditorTool.Pan && point.Properties.IsLeftButtonPressed))
        {
            StartDrag(e, DragKind.Pan);
            return;
        }

        if (point.Properties.IsRightButtonPressed)
        {
            // A right-click mid-way through a Freeform shape finishes it, like Enter.
            if (_freeform.Count > 0)
            {
                FinishFreeform(closed: false);
                return;
            }
            ShowContextMenu(page);
            return;
        }

        if (!point.Properties.IsLeftButtonPressed)
            return;

        switch (_viewModel.Tool)
        {
            case PageEditorTool.Panel:
                _viewModel.ClearSelection();
                _viewModel.BeginCreatePanel();
                _rubberBand = new Rect2D(page.X, page.Y, 0, 0);
                StartDrag(e, DragKind.CreatePanel);
                return;

            case PageEditorTool.Bubble:
                if (PanelAt(page) is { } targetPanel)
                {
                    _dragPanelId = targetPanel;
                    StartDrag(e, DragKind.CreateBubble);
                }
                return;

            case PageEditorTool.Draw or PageEditorTool.Line or PageEditorTool.Rectangle or PageEditorTool.Ellipse or PageEditorTool.Solid:
                if (PanelAt(page) is { } drawPanel)
                {
                    _viewModel.ClearSelection();
                    _dragPanelId = drawPanel;
                    _trail.Clear();
                    _trail.Add(page);
                    _viewModel.BeginDrawShape(drawPanel);
                    StartDrag(e, DragKind.DrawShape);
                }
                return;

            case PageEditorTool.Text:
                if (PanelAt(page) is { } textPanel)
                {
                    _dragPanelId = textPanel;
                    StartDrag(e, DragKind.CreateText);
                }
                return;

            case PageEditorTool.Freeform:
                PressWithFreeform(e, page);
                return;
        }

        PressWithSelectTool(e, page);
    }

    /// <summary>
    /// The Freeform tool: each press places a point (dragged before letting go, a smooth one -
    /// see <see cref="ShapePointEditing.Placed"/>); the first goes into the panel under it. A press
    /// back on the first point closes the shape, on the last point (or a double-click) finishes
    /// it as a line.
    /// </summary>
    private void PressWithFreeform(PointerPressedEventArgs e, Point2D page)
    {
        var vm = _viewModel!;
        if (_freeform.Count == 0)
        {
            if (PanelAt(page) is not { } panel)
                return;
            vm.ClearSelection();
            _freeformPanel = panel;
        }
        else
        {
            if (e.ClickCount >= 2 || Dist(_freeform[^1].Point, page) <= HitRadiusPx / _zoom)
            {
                FinishFreeform(closed: false);
                return;
            }
            if (FreeformWouldClose(page))
            {
                FinishFreeform(closed: true);
                return;
            }
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                page = ShapePointEditing.SnapAngle(_freeform[^1].Point, page);
        }

        _freeform.Add(ShapePointEditing.Placed(page));
        _pressPage = page;
        _freeformPointer = null;
        StartDrag(e, DragKind.PlaceFreeformPoint);
    }

    /// <summary>Whether a press at <paramref name="p"/> would close the Freeform shape: it's on the first point, with at least three placed.</summary>
    private bool FreeformWouldClose(Point2D? p) =>
        _freeform.Count >= ShapePointEditing.MinPoints(closed: true) && p is { } at && Dist(_freeform[0].Point, at) <= HitRadiusPx / _zoom;

    /// <summary>Keeps the Freeform shape placed so far (one undo step) - unless it's still a single point - and starts afresh.</summary>
    private void FinishFreeform(bool closed, bool select = true)
    {
        var (panel, anchors) = (_freeformPanel, _freeform.ToList());
        // Cleared first: keeping the shape switches back to the Select tool, which would otherwise finish it a second time.
        ClearFreeform();
        if (panel is { } panelId && _viewModel is { } vm)
            vm.AddFreeformShape(panelId, anchors, closed, select);
    }

    private void ClearFreeform()
    {
        _freeform.Clear();
        _freeformPanel = null;
        _freeformPointer = null;
        InvalidateVisual();
    }

    private void PressWithSelectTool(PointerPressedEventArgs e, Point2D page)
    {
        var vm = _viewModel!;
        var hit = HitTest(page);
        var justAdded = _pointAddedByLastClick;
        _pointAddedByLastClick = -1;

        if (e.ClickCount >= 2)
        {
            switch (hit.Kind)
            {
                case HitKind.BubbleBody or HitKind.BubbleHandle when hit.PanelId is { } bubblePanel:
                    vm.Select(bubblePanel, hit.BubbleIndex);
                    _viewModel!.RequestTextEdit(bubblePanel, hit.BubbleIndex);
                    return;
                case HitKind.ElementBody or HitKind.ElementHandle when hit.PanelId is { } textPanel
                                                                     && vm.Working.Panels[textPanel].Elements[hit.ElementIndex] is ProjectModel.Issues.TextElement:
                    vm.SelectElement(textPanel, hit.ElementIndex);
                    vm.RequestElementTextEdit(textPanel, hit.ElementIndex);
                    return;
                case HitKind.CharacterBody when hit.PanelId is { } characterPanel:
                    vm.SelectCharacter(characterPanel, hit.CharacterIndex);
                    if (vm.EditCharacterCommand.CanExecute(null))
                        vm.EditCharacterCommand.Execute(null);
                    return;
                case HitKind.ShapePoint when hit.PointIndex == justAdded:
                    return; // a double-click on the outline: the first click added this point, which is all it wanted
                case HitKind.ShapePoint:
                    vm.TogglePointKind(hit.PointIndex);
                    return;
                // Like Figma: double-click a shape to edit its points.
                case HitKind.ElementBody or HitKind.ElementHandle when hit.PanelId is { } shapePanel && !vm.IsEditingPoints
                                                                     && vm.Working.Panels[shapePanel].Elements[hit.ElementIndex] is ProjectModel.Issues.ShapeElement:
                    vm.SelectElement(shapePanel, hit.ElementIndex);
                    vm.IsEditingPoints = true;
                    return;
                // A double-click on a panel's border edits its outline, as one on a shape edits its points.
                case HitKind.PanelEdge or HitKind.PanelCorner or HitKind.Gutter or HitKind.SlantBody when BorderPanelAt(page) is { } borderPanel:
                    vm.Select(borderPanel);
                    vm.IsEditingOutline = true;
                    return;
                case HitKind.PanelBody when hit.PanelId is { } emptyPanel:
                    var index = vm.CreateBubble(emptyPanel, page);
                    if (index >= 0)
                        _viewModel!.RequestTextEdit(emptyPanel, index);
                    return;
            }
        }

        // Shift+click on a bubble, character or element toggles it in or out of the selection,
        // instead of the usual press-to-select-and-drag: adding to a selection is the point,
        // and a drag straight from here would just move the one thing Shift was held over.
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && hit.PanelId is { } shiftPanel
            && hit.Kind is HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody)
        {
            vm.ToggleSelect(shiftPanel, hit.BubbleIndex, hit.CharacterIndex, hit.ElementIndex);
            return;
        }

        _dragPanelId = hit.PanelId;
        _dragBubbleIndex = hit.BubbleIndex;
        _dragTailIndex = hit.TailIndex;
        _dragCharacterIndex = hit.CharacterIndex;
        _dragElementIndex = hit.ElementIndex;
        _dragEdges = hit.Edges;

        // Something grouped with other things (Ctrl+G) is one thing to press: select all of it first,
        // so the press below drags it as the multi-selection it is.
        if (hit.PanelId is { } linkedPanel && hit.Kind is HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody)
            vm.SelectGroupOf(linkedPanel, hit.BubbleIndex, hit.CharacterIndex, hit.ElementIndex);

        // A plain press on something already part of a multi-selection drags the whole group
        // without collapsing it first; released without moving, it falls back to a plain click
        // (see the DragKind.PendingMoveGroup case in FinishDrag).
        if (hit.PanelId is { } groupPanel && hit.Kind is HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody
            && vm.IsPartOfSelection(groupPanel, hit.BubbleIndex, hit.CharacterIndex, hit.ElementIndex) && vm.HasMultiSelection)
        {
            StartDrag(e, DragKind.PendingMoveGroup);
            return;
        }

        switch (hit.Kind)
        {
            case HitKind.ShapePoint:
                _dragStartPoint = vm.PointShape!.Anchors[hit.PointIndex].Point;
                _dragPointIndex = hit.PointIndex;
                vm.SelectPoint(hit.PointIndex);
                StartDrag(e, DragKind.PendingMovePoint);
                break;

            case HitKind.ShapeHandle:
                var anchor = vm.PointShape!.Anchors[hit.PointIndex];
                _dragAnchorPoint = anchor.Point;
                _dragStartPoint = hit.Side == HandleSide.In ? anchor.InHandle : anchor.OutHandle;
                _dragPointIndex = hit.PointIndex;
                _dragHandleSide = hit.Side;
                vm.BeginMoveHandle(hit.PanelId!.Value, hit.ElementIndex, hit.PointIndex, hit.Side);
                StartDrag(e, DragKind.MoveHandle);
                break;

            case HitKind.ShapeOutline:
                // A new point right there, which the drag then pulls (released straight away, it's just added).
                var added = vm.BeginInsertPoint(hit.PanelId!.Value, hit.ElementIndex, hit.Segment, hit.T);
                if (added >= 0 && vm.SelectedPoint is { } inserted)
                {
                    _dragStartPoint = inserted.Point;
                    _dragPointIndex = added;
                    StartDrag(e, DragKind.InsertPoint);
                }
                break;

            case HitKind.TailTarget:
                vm.BeginMoveBubbleTail(hit.PanelId!.Value, hit.BubbleIndex, hit.TailIndex);
                StartDrag(e, DragKind.MoveTailTarget);
                break;

            case HitKind.TailBase:
                vm.BeginSlideBubbleTailAttachment(hit.PanelId!.Value, hit.BubbleIndex, hit.TailIndex);
                StartDrag(e, DragKind.SlideTailAttachment);
                break;

            case HitKind.TailBend:
                // Held still until the drag is one: the middle dot is easy to brush, and a click on it only picks the tail.
                vm.BeginBendBubbleTail(hit.PanelId!.Value, hit.BubbleIndex, hit.TailIndex);
                StartDrag(e, DragKind.BendTail);
                break;

            case HitKind.TrailTarget:
                vm.BeginMoveTrailTarget(hit.PanelId!.Value);
                StartDrag(e, DragKind.MoveTrailTarget);
                break;

            case HitKind.TrailBase:
                vm.BeginSlideTrailAttachment(hit.PanelId!.Value);
                StartDrag(e, DragKind.SlideTrailAttachment);
                break;

            case HitKind.BubbleHandle:
                _dragStartBounds = AnchorRing.BoundingBox(vm.Working.Panels[hit.PanelId!.Value].Bubbles[hit.BubbleIndex].Shape.Anchors);
                vm.BeginResizeBubble(hit.PanelId.Value, hit.BubbleIndex);
                StartDrag(e, DragKind.ResizeBubble);
                break;

            case HitKind.PanelCorner or HitKind.PanelEdge:
                vm.Select(hit.PanelId);
                _dragStartBounds = vm.PanelBounds(hit.PanelId!.Value);
                vm.BeginResizePanel(hit.PanelId.Value);
                StartDrag(e, DragKind.ResizePanel);
                break;

            case HitKind.Gutter:
                _dragGutter = hit.Gutter;
                vm.BeginDragBoundary(hit.Gutter!.Drag);
                StartDrag(e, DragKind.DragGutter);
                break;

            case HitKind.SlantEnd or HitKind.SlantBody:
                StartSlantDrag(hit);
                StartDrag(e, DragKind.DragSlant);
                break;

            case HitKind.BubbleBody:
                vm.Select(hit.PanelId, hit.BubbleIndex);
                StartDrag(e, DragKind.PendingMoveBubble);
                break;

            case HitKind.ElementHandle:
                _dragStartFrame = vm.SelectedFrame!.Value;
                vm.BeginResizeElement(hit.PanelId!.Value, hit.ElementIndex);
                StartDrag(e, DragKind.ResizeElement);
                break;

            case HitKind.TextBend:
                vm.BeginBendText(hit.PanelId!.Value, hit.ElementIndex);
                StartDrag(e, DragKind.BendText);
                break;

            case HitKind.RotateHandle:
                _dragStartFrame = vm.SelectedFrame!.Value;
                vm.BeginRotate();
                StartDrag(e, DragKind.Rotate);
                break;

            case HitKind.ElementBody:
                // Inside the shape whose points are being edited, away from them: let go of the point (a drag moves the whole shape).
                vm.SelectPoint(-1);
                vm.SelectElement(hit.PanelId!.Value, hit.ElementIndex);
                StartDrag(e, DragKind.PendingMoveElement);
                break;

            case HitKind.LimbHandle:
                _dragLimb = hit.Limb;
                vm.BeginPoseLimb(hit.PanelId!.Value, hit.CharacterIndex, hit.Limb, page);
                StartDrag(e, DragKind.PoseLimb);
                break;

            case HitKind.BendHandle:
                _dragLimb = hit.Limb;
                vm.BeginPoseBend(hit.PanelId!.Value, hit.CharacterIndex, hit.Limb, page);
                StartDrag(e, DragKind.PoseBend);
                break;

            case HitKind.LimbElementTip or HitKind.LimbElementJoint:
                vm.BeginPoseLimbElement(hit.PanelId!.Value, hit.ElementIndex);
                StartDrag(e, hit.Kind == HitKind.LimbElementTip ? DragKind.PoseLimbElementTip : DragKind.PoseLimbElementJoint);
                break;

            case HitKind.TrunkHandle:
                _dragTrunk = hit.Trunk;
                vm.BeginPoseTrunk(hit.PanelId!.Value, hit.CharacterIndex, hit.Trunk);
                StartDrag(e, DragKind.PoseTrunk);
                break;

            case HitKind.CharacterHandle:
                var placement = vm.Working.Panels[hit.PanelId!.Value].CharacterInstances[hit.CharacterIndex].Placement;
                _dragStartUnit = placement.UnitHeightMm;
                _dragStartFrame = vm.SelectedFrame!.Value;
                _dragStartGroundY = _dragStartFrame.ToLocal(placement.Ground).Y;
                vm.BeginResizeCharacter(hit.PanelId.Value, hit.CharacterIndex);
                StartDrag(e, DragKind.ResizeCharacter);
                break;

            case HitKind.CharacterBody:
                vm.SelectCharacter(hit.PanelId!.Value, hit.CharacterIndex);
                StartDrag(e, DragKind.PendingMoveCharacter);
                break;

            case HitKind.PanelBody when vm.Working.LayoutLocked:
                // Its layout can't be changed, but it can still be selected (issue #67) - so a
                // double-click character or Insert > Character has somewhere to go. Dragging
                // from it does nothing but pan the view, like the pasteboard.
                vm.Select(hit.PanelId);
                StartDrag(e, DragKind.Pan);
                break;

            case HitKind.PanelBody:
                vm.Select(hit.PanelId);
                StartDrag(e, DragKind.PendingMovePanel);
                break;

            default:
                // Empty pasteboard: deselect, and let a drag pan the view.
                vm.ClearSelection();
                StartDrag(e, DragKind.Pan);
                break;
        }
    }

    private void StartDrag(PointerPressedEventArgs e, DragKind kind)
    {
        _drag = kind;
        _dragMoved = false;
        _panStartOffset = _offset;
        e.Pointer.Capture(this);
        UpdateCursor(null);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_viewModel == null)
            return;

        var pos = e.GetPosition(this);
        var page = ControlToPage(pos);

        _altHeld = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        if (_drag == DragKind.None)
        {
            UpdateHover(page);
            if (_freeform.Count > 0)
            {
                _freeformPointer = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? ShapePointEditing.SnapAngle(_freeform[^1].Point, page) : page;
                InvalidateVisual();
            }
            return;
        }

        var dx = page.X - _pressPage.X;
        var dy = page.Y - _pressPage.Y;
        var alt = e.KeyModifiers.HasFlag(KeyModifiers.Alt);
        // Alt turns snapping off - except while Alt+dragging a copy, where it's busy duplicating.
        var snap = alt && !_duplicating ? 0 : SnapDistancePx / _zoom;
        var beyondThreshold = Math.Abs(pos.X - _pressScreen.X) > DragThresholdPx || Math.Abs(pos.Y - _pressScreen.Y) > DragThresholdPx;
        _dragMoved |= beyondThreshold;

        switch (_drag)
        {
            case DragKind.PendingMoveBubble when beyondThreshold:
                // Alt as the drag starts drags a copy away, leaving the original where it is.
                if (alt && _viewModel.BeginDuplicateBubble(_dragPanelId!.Value, _dragBubbleIndex) is >= 0 and var bubbleCopy)
                    (_dragBubbleIndex, _duplicating) = (bubbleCopy, true);
                else
                    _viewModel.BeginMoveBubble(_dragPanelId!.Value, _dragBubbleIndex);
                _drag = DragKind.MoveBubble;
                UpdateCursor(null);
                goto case DragKind.MoveBubble;

            case DragKind.MoveBubble:
                (dx, dy) = _viewModel.SnapToGuides(_dragPanelId!.Value, dx, dy, snap);
                _viewModel.UpdateMoveBubble(_dragPanelId!.Value, _dragBubbleIndex, dx, dy,
                    withTails: e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta));
                break;

            case DragKind.PendingMoveCharacter when beyondThreshold:
                if (alt && _viewModel.BeginDuplicateCharacter(_dragPanelId!.Value, _dragCharacterIndex) is >= 0 and var characterCopy)
                    (_dragCharacterIndex, _duplicating) = (characterCopy, true);
                else
                    _viewModel.BeginMoveCharacter(_dragPanelId!.Value, _dragCharacterIndex);
                _drag = DragKind.MoveCharacter;
                UpdateCursor(null);
                goto case DragKind.MoveCharacter;

            case DragKind.MoveCharacter:
                _viewModel.UpdateMoveCharacter(_dragPanelId!.Value, _dragCharacterIndex, dx, dy, snap);
                break;

            case DragKind.PoseLimb:
                _viewModel.UpdatePoseLimb(_dragPanelId!.Value, _dragCharacterIndex, _dragLimb, page);
                break;

            case DragKind.PoseBend:
                _viewModel.UpdatePoseBend(_dragPanelId!.Value, _dragCharacterIndex, _dragLimb, page, swing: e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;

            case DragKind.PoseLimbElementTip or DragKind.PoseLimbElementJoint when _dragMoved:
                _viewModel.UpdatePoseLimbElement(_dragPanelId!.Value, _dragElementIndex, _drag == DragKind.PoseLimbElementJoint, page);
                break;

            case DragKind.PoseTrunk:
                _viewModel.UpdatePoseTrunk(_dragPanelId!.Value, _dragCharacterIndex, _dragTrunk, page, _pressPage);
                break;

            case DragKind.ResizeCharacter:
                // Scales about the feet: the handle's height above the ground - along the character, however it's turned - sets the size.
                var startHeight = _dragStartGroundY - _dragStartFrame.Rect.Top;
                var newHeight = startHeight - RotatedRect.Rotate(new Point2D(dx, dy), default, -_dragStartFrame.Rotation).Y;
                if (startHeight > 1e-6 && newHeight > 1)
                    _viewModel.UpdateResizeCharacter(_dragPanelId!.Value, _dragCharacterIndex, _dragStartUnit * newHeight / startHeight,
                        together: _viewModel.ResizeTogether != e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;

            case DragKind.PendingMovePanel when beyondThreshold:
                if (alt && _viewModel.BeginDuplicatePanel(_dragPanelId!.Value) is { } panelCopy)
                    (_dragPanelId, _duplicating) = (panelCopy, true);
                else
                    _viewModel.BeginMovePanel(_dragPanelId!.Value);
                _drag = DragKind.MovePanel;
                UpdateCursor(null);
                goto case DragKind.MovePanel;

            case DragKind.MovePanel:
                _viewModel.UpdateMovePanel(_dragPanelId!.Value, dx, dy, snap);
                break;

            case DragKind.Pan:
                _offset = _panStartOffset + (pos - _pressScreen);
                _fitMode = false;
                OnViewChanged();
                break;

            case DragKind.ResizePanel:
                _viewModel.UpdateResizePanel(_dragPanelId!.Value, MoveEdges(_dragStartBounds, _dragEdges, dx, dy), _dragEdges, snap);
                break;

            case DragKind.ResizeBubble:
                _viewModel.UpdateResizeBubble(_dragPanelId!.Value, _dragBubbleIndex, MoveEdges(_dragStartBounds, _dragEdges, dx, dy));
                break;

            case DragKind.MoveTailTarget:
                _viewModel.UpdateMoveBubbleTail(_dragPanelId!.Value, _dragBubbleIndex, _dragTailIndex, page);
                break;

            case DragKind.SlideTailAttachment:
                _viewModel.UpdateSlideBubbleTailAttachment(_dragPanelId!.Value, _dragBubbleIndex, _dragTailIndex, page);
                break;

            case DragKind.BendTail when _dragMoved:
                _viewModel.UpdateBendBubbleTail(_dragPanelId!.Value, _dragBubbleIndex, _dragTailIndex, page);
                break;

            case DragKind.MoveTrailTarget:
                _viewModel.UpdateMoveTrailTarget(_dragPanelId!.Value, page);
                break;

            case DragKind.SlideTrailAttachment:
                _viewModel.UpdateSlideTrailAttachment(_dragPanelId!.Value, page);
                break;

            case DragKind.DragGutter:
                var along = _dragGutter!.Drag.Orientation == BoundaryOrientation.Vertical ? dx : dy;
                _viewModel.UpdateDragBoundary(_dragGutter.Drag, _dragGutter.Position + along, snap);
                break;

            case DragKind.DragSlant:
                DragSlant(dx, dy, snap);
                break;

            case DragKind.CreatePanel:
                _rubberBand = RectFromPoints(_pressPage, page);
                _viewModel.UpdateCreatePanel(_rubberBand.Value, snap);
                break;

            case DragKind.CreateBubble when beyondThreshold:
                _rubberBand = RectFromPoints(_pressPage, page);
                break;

            case DragKind.CreateText when _dragMoved:
                _rubberBand = RectFromPoints(_pressPage, page);
                break;

            case DragKind.PendingMoveElement when beyondThreshold:
                if (alt && _viewModel.BeginDuplicateElement(_dragPanelId!.Value, _dragElementIndex) is >= 0 and var elementCopy)
                    (_dragElementIndex, _duplicating) = (elementCopy, true);
                else
                    _viewModel.BeginMoveElement(_dragPanelId!.Value, _dragElementIndex);
                _drag = DragKind.MoveElement;
                UpdateCursor(null);
                goto case DragKind.MoveElement;

            case DragKind.MoveElement:
                (dx, dy) = _viewModel.SnapToGuides(_dragPanelId!.Value, dx, dy, snap);
                _viewModel.UpdateMoveElement(_dragPanelId!.Value, _dragElementIndex, dx, dy);
                break;

            case DragKind.ResizeElement:
                var inFrame = RotatedRect.Rotate(new Point2D(dx, dy), default, -_dragStartFrame.Rotation);
                _viewModel.UpdateResizeElement(_dragPanelId!.Value, _dragElementIndex, MoveEdges(_dragStartFrame.Rect, _dragEdges, inFrame.X, inFrame.Y));
                break;

            case DragKind.BendText when _dragMoved:
                _viewModel.UpdateBendText(_dragPanelId!.Value, _dragElementIndex, page);
                break;

            case DragKind.Rotate when _dragMoved:
                // By as much as the pointer has gone round the middle, from wherever on the handle it was grabbed.
                var middle = _dragStartFrame.Centre;
                var turned = (Math.Atan2(page.Y - middle.Y, page.X - middle.X) - Math.Atan2(_pressPage.Y - middle.Y, _pressPage.X - middle.X)) * 180 / Math.PI;
                _viewModel.UpdateRotate(_dragStartFrame.Rotation + turned, step: e.KeyModifiers.HasFlag(KeyModifiers.Shift), free: alt);
                break;

            case DragKind.PendingMoveGroup when beyondThreshold:
                if (alt && _viewModel.BeginDuplicateSelection(_dragPanelId!.Value))
                    _duplicating = true;
                else
                    _viewModel.BeginMoveSelection(_dragPanelId!.Value);
                _drag = DragKind.MoveGroup;
                UpdateCursor(null);
                goto case DragKind.MoveGroup;

            case DragKind.MoveGroup:
                (dx, dy) = _viewModel.SnapToGuides(_dragPanelId!.Value, dx, dy, snap);
                _viewModel.UpdateMoveSelection(_dragPanelId!.Value, dx, dy);
                break;

            case DragKind.DrawShape when _viewModel.Tool == PageEditorTool.Draw:
                // Pointer events come faster than the pen needs; skip ones under half a pixel apart.
                if (Dist(_trail[^1], page) * _zoom >= 0.5)
                {
                    _trail.Add(page);
                    _viewModel.UpdateDrawFreehand(_trail, FreehandTolerancePx / _zoom, CloseDistancePx / _zoom);
                }
                break;

            case DragKind.DrawShape when _dragMoved:
                _viewModel.UpdateDrawShape(_pressPage, page, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                break;

            case DragKind.PendingMovePoint when beyondThreshold:
                _viewModel.BeginMovePoint(_dragPanelId!.Value, _dragElementIndex, _dragPointIndex);
                _drag = DragKind.MovePoint;
                UpdateCursor(null);
                MovePoint(dx, dy, e.KeyModifiers);
                break;

            case DragKind.MovePoint:
                MovePoint(dx, dy, e.KeyModifiers);
                break;

            case DragKind.InsertPoint when _dragMoved:
                MovePoint(dx, dy, e.KeyModifiers);
                break;

            case DragKind.MoveHandle:
                // Shift keeps the handle at a multiple of 45° round its point; Alt bends just this side.
                var handleTo = new Point2D(_dragStartPoint.X + dx, _dragStartPoint.Y + dy);
                if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
                    handleTo = ShapePointEditing.SnapAngle(_dragAnchorPoint, handleTo);
                _viewModel.UpdateMoveHandle(_dragPanelId!.Value, _dragElementIndex, _dragPointIndex, _dragHandleSide, handleTo, independent: alt);
                break;

            case DragKind.PlaceFreeformPoint when _dragMoved && _freeform.Count > 0:
                // Dragging as a point is placed pulls out its curve handles.
                var pull = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? ShapePointEditing.SnapAngle(_pressPage, page) : page;
                _freeform[^1] = ShapePointEditing.Placed(_pressPage, pull);
                break;
        }

        InvalidateVisual();
    }

    /// <summary>The dragged point follows the pointer from where it was (it doesn't jump onto it); Shift keeps it level, upright or at 45° from there.</summary>
    private void MovePoint(double dx, double dy, KeyModifiers modifiers)
    {
        var to = new Point2D(_dragStartPoint.X + dx, _dragStartPoint.Y + dy);
        if (modifiers.HasFlag(KeyModifiers.Shift))
            to = ShapePointEditing.SnapAngle(_dragStartPoint, to);
        _viewModel!.UpdateMovePoint(_dragPanelId!.Value, _dragElementIndex, _dragPointIndex, to);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_drag == DragKind.None || _viewModel == null)
            return;

        FinishDrag(commit: true);
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_drag != DragKind.None)
            FinishDrag(commit: true);
    }

    private void FinishDrag(bool commit)
    {
        var vm = _viewModel!;
        var kind = _drag;
        _drag = DragKind.None;

        switch (kind)
        {
            case DragKind.CreatePanel:
                if (commit)
                    vm.CommitCreatePanel();
                else
                    vm.EndGesture(commit: false);
                break;

            case DragKind.CreateBubble when commit && _dragPanelId is { } panelId:
                var band = _rubberBand;
                var index = band is { Width: >= BubbleEditing.MinWidthMm, Height: >= BubbleEditing.MinHeightMm }
                    ? vm.CreateBubble(panelId, new Point2D(band.Value.MidX, band.Value.MidY), band)
                    : vm.CreateBubble(panelId, _pressPage);
                if (index >= 0)
                {
                    vm.Tool = PageEditorTool.Select;
                    _viewModel!.RequestTextEdit(panelId, index);
                }
                break;

            case DragKind.Rotate:
                vm.EndRotate(commit);
                break;

            case DragKind.MoveBubble or DragKind.MovePanel or DragKind.ResizePanel or DragKind.ResizeBubble
                or DragKind.MoveTailTarget or DragKind.SlideTailAttachment or DragKind.BendTail or DragKind.MoveTrailTarget or DragKind.SlideTrailAttachment or DragKind.DragGutter or DragKind.DragSlant
                or DragKind.MoveCharacter or DragKind.ResizeCharacter or DragKind.PoseLimb or DragKind.PoseBend or DragKind.PoseTrunk
                or DragKind.PoseLimbElementTip or DragKind.PoseLimbElementJoint
                or DragKind.MoveElement or DragKind.ResizeElement or DragKind.MoveGroup or DragKind.BendText
                or DragKind.MovePoint or DragKind.MoveHandle or DragKind.InsertPoint:
                vm.EndGesture(commit);
                if (kind == DragKind.InsertPoint && commit && !_dragMoved)
                    _pointAddedByLastClick = _dragPointIndex;
                break;

            // Never dragged (no BeginMoveSelection call was ever made, so there's no gesture to
            // end): a plain click on a multi-selected item collapses the selection to just it.
            case DragKind.PendingMoveGroup when commit && _dragPanelId is { } collapsePanel:
                if (_dragBubbleIndex >= 0)
                    vm.Select(collapsePanel, _dragBubbleIndex);
                else if (_dragCharacterIndex >= 0)
                    vm.SelectCharacter(collapsePanel, _dragCharacterIndex);
                else if (_dragElementIndex >= 0)
                    vm.SelectElement(collapsePanel, _dragElementIndex);
                break;

            case DragKind.DrawShape when commit:
                // A click with the rectangle, ellipse or 3D shape tool places a standard-size one there.
                if (!_dragMoved && vm.Tool is PageEditorTool.Rectangle or PageEditorTool.Ellipse)
                    DrawStandardSize(vm, PageEditorViewModel.DefaultShapeWidthMm, PageEditorViewModel.DefaultShapeHeightMm);
                else if (!_dragMoved && vm.Tool == PageEditorTool.Solid)
                    DrawStandardSize(vm, PageEditorViewModel.DefaultSolidSizeMm, PageEditorViewModel.DefaultSolidSizeMm);
                vm.CommitDrawShape();
                break;

            case DragKind.DrawShape:
                vm.CancelDrawShape();
                break;

            case DragKind.CreateText when commit && _dragPanelId is { } textPanel:
                var textIndex = vm.CreateText(textPanel, _pressPage, _dragMoved ? _rubberBand : null);
                if (textIndex >= 0)
                {
                    vm.Tool = PageEditorTool.Select;
                    vm.SelectElement(textPanel, textIndex);
                    vm.RequestElementTextEdit(textPanel, textIndex);
                }
                break;
        }

        _dragPanelId = null;
        _duplicating = false;
        _dragBubbleIndex = -1;
        _dragTailIndex = -1;
        _dragCharacterIndex = -1;
        _dragElementIndex = -1;
        _dragPointIndex = -1;
        _trail.Clear();
        _dragEdges = RectEdges.None;
        _dragGutter = null;
        _rubberBand = null;
        UpdateCursor(null);
        InvalidateVisual();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var pos = e.GetPosition(this);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            ZoomAt(pos, _zoom * Math.Pow(1.15, e.Delta.Y));
        }
        else
        {
            const double step = 48;
            var delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? new Vector(e.Delta.Y, e.Delta.X) : e.Delta;
            _offset += delta * step;
            _fitMode = false;
            OnViewChanged();
        }
        e.Handled = true;
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _hoverHit = null;
        _pointGhost = null;
        if (_hoverGutter != null || _hoverPanelId != null)
        {
            _hoverGutter = null;
            _hoverPanelId = null;
            InvalidateVisual();
        }
    }

    /// <summary>The shape being drawn, this big around where it was pressed.</summary>
    private void DrawStandardSize(PageEditorViewModel vm, double width, double height) => vm.UpdateDrawShape(
        new Point2D(_pressPage.X - width / 2, _pressPage.Y - height / 2), new Point2D(_pressPage.X + width / 2, _pressPage.Y + height / 2));

    private void UpdateHover(Point2D page)
    {
        var vm = _viewModel!;
        Hit? hit = vm.Tool == PageEditorTool.Select && !_spaceHeld ? HitTest(page) : null;
        var gutter = hit?.Gutter;
        // The "you could select/land this here" highlight shows for the Select tool even on a
        // locked layout, since a locked panel can still be selected (issue #67).
        var panel = vm.Tool is PageEditorTool.Bubble or PageEditorTool.Text or PageEditorTool.Select || vm.IsShapeTool ? PanelAt(page) : null;
        if (!Equals(gutter, _hoverGutter) || !Equals(panel, _hoverPanelId))
        {
            _hoverGutter = gutter;
            _hoverPanelId = panel;
            InvalidateVisual();
        }
        _hoverHit = hit;
        // Over the outline of a shape whose points are being edited: mark where a click adds one.
        Point2D? ghost = hit is { Kind: HitKind.ShapeOutline } outline && vm.PointShape is { } shape
            ? ShapePointEditing.PointOn(shape, outline.Segment, outline.T)
            : null;
        if (!Equals(ghost, _pointGhost))
        {
            _pointGhost = ghost;
            InvalidateVisual();
        }
        UpdateCursor(hit);
    }

    // ---------------------------------------------------------------- keyboard

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var vm = _viewModel;
        if (vm == null || OnSelectionKey(vm, e))
            return;

        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 5.0 : 1.0;

        switch (e.Key)
        {
            case Key.Escape when _drag != DragKind.None:
                FinishDrag(commit: false);
                break;
            // The Freeform tool mid-shape: Esc or Enter keeps it as a line, Backspace takes the last point back.
            case Key.Escape or Key.Enter when _freeform.Count > 0:
                FinishFreeform(closed: false);
                break;
            case Key.Back or Key.Delete when _drag == DragKind.None && _freeform.Count > 0:
                _freeform.RemoveAt(_freeform.Count - 1);
                if (_freeform.Count == 0)
                    ClearFreeform();
                InvalidateVisual();
                break;
            // Editing points: Esc or Enter is done, Delete removes the selected point (never the whole shape), the arrows move it.
            case Key.Escape or Key.Enter when vm.IsEditingPoints:
                vm.IsEditingPoints = false;
                break;
            case Key.Delete or Key.Back when _drag == DragKind.None && vm.IsEditingPoints:
                vm.DeleteSelectedPoint();
                break;
            case Key.Left or Key.Right or Key.Up or Key.Down when _drag == DragKind.None && vm.HasSelectedPoint:
                vm.NudgeSelectedPoint(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0);
                break;
            case Key.Enter when vm.CanEditPoints:
                vm.IsEditingPoints = true;
                break;
            case Key.Escape when vm.Tool != PageEditorTool.Select:
                vm.Tool = PageEditorTool.Select;
                break;
            case Key.Escape:
                vm.ClearSelection();
                break;
            case Key.Delete or Key.Back when _drag == DragKind.None:
                vm.DeleteSelection();
                break;
            case Key.Enter or Key.F2 when vm.HasSelectedBubble:
                vm.RequestTextEdit(vm.SelectedPanelId!.Value, vm.SelectedBubbleIndex);
                break;
            case Key.Enter or Key.F2 when vm.HasSelectedText:
                vm.RequestElementTextEdit(vm.SelectedPanelId!.Value, vm.SelectedElementIndex);
                break;
            case Key.Left when _drag == DragKind.None:
                vm.NudgeSelection(-step, 0);
                break;
            case Key.Right when _drag == DragKind.None:
                vm.NudgeSelection(step, 0);
                break;
            case Key.Up when _drag == DragKind.None:
                vm.NudgeSelection(0, -step);
                break;
            case Key.Down when _drag == DragKind.None:
                vm.NudgeSelection(0, step);
                break;
            case Key.Space:
                _spaceHeld = true;
                UpdateCursor(null);
                break;
            case Key.LeftAlt or Key.RightAlt:
                // Alt over something that can be Alt+dragged shows the copy cursor straight away.
                _altHeld = true;
                UpdateCursor(_drag == DragKind.None ? _hoverHit : null);
                return;
            default:
                if (KeyboardShortcuts.Current.OnPage(e.Key, e.KeyModifiers, vm.HasSelectedCharacter) is not { } shortcut)
                    return;
                Run(vm, shortcut);
                break;
        }
        e.Handled = true;
    }

    /// <summary>Does what a changeable shortcut (<see cref="KeyboardShortcuts"/>) is for.</summary>
    private void Run(PageEditorViewModel vm, ShortcutEntry shortcut)
    {
        if (shortcut.Group == "Edit" && _drag != DragKind.None)
            return; // not in the middle of moving the very things
        switch (shortcut.Id)
        {
            case "Copy": vm.Copy(); break;
            case "Cut": vm.Cut(); break;
            case "Paste": vm.Paste(); break;
            case "Duplicate": vm.Duplicate(); break;
            case "Group": if (vm.GroupSelectionCommand.CanExecute(null)) vm.GroupSelectionCommand.Execute(null); break;
            case "Ungroup": if (vm.UngroupSelectionCommand.CanExecute(null)) vm.UngroupSelectionCommand.Execute(null); break;
            case "Bold": vm.ToggleEmphasis(EmphasisKind.Bold); break;
            case "Italic": vm.ToggleEmphasis(EmphasisKind.Italic); break;
            case var id when vm.ArrangeCommandFor(id) is { } arrange: if (_drag == DragKind.None && arrange.CanExecute(null)) arrange.Execute(null); break;
            case "FitPage": FitPage(); break;
            case "ActualSize": ActualSize(); break;
            case "ZoomIn": ZoomIn(); break;
            case "ZoomOut": ZoomOut(); break;
            case "FrontView": vm.IsSelectedCharacterFront = true; break;
            case "TurnedView": vm.IsSelectedCharacterTurned = true; break;
            case "SideView": vm.IsSelectedCharacterSide = true; break;
            case "Select": vm.Tool = PageEditorTool.Select; break;
            case "Pan": vm.Tool = PageEditorTool.Pan; break;
            case "Panel": vm.Tool = PageEditorTool.Panel; break;
            case "Bubble": vm.Tool = PageEditorTool.Bubble; break;
            case "Text": vm.Tool = PageEditorTool.Text; break;
            case "Draw": vm.Tool = PageEditorTool.Draw; break;
            case "Freeform": vm.Tool = PageEditorTool.Freeform; break;
            case "Line": vm.Tool = PageEditorTool.Line; break;
            case "Rectangle": vm.Tool = PageEditorTool.Rectangle; break;
            case "Ellipse": vm.Tool = PageEditorTool.Ellipse; break;
            default: throw new InvalidOperationException($"The page doesn't know the shortcut \"{shortcut.Id}\".");
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _spaceHeld = false;
            UpdateCursor(null);
            e.Handled = true;
        }
        else if (e.Key is Key.LeftAlt or Key.RightAlt)
        {
            _altHeld = false;
            UpdateCursor(_drag == DragKind.None ? _hoverHit : null);
        }
    }

    // ---------------------------------------------------------------- context menu

    private ContextMenu? _contextMenu;

    private void ShowContextMenu(Point2D page)
    {
        _contextMenu = new ContextMenu { ItemsSource = ContextMenuItems(page) };
        _contextMenu.Open(this);
    }

    /// <summary>The right-click menu for what's at <paramref name="page"/> (page mm) - selecting it first. Public for headless UI tests.</summary>
    public IReadOnlyList<Control> ContextMenuItems(Point2D page)
    {
        var vm = _viewModel!;
        var hit = HitTest(page);
        var items = new List<Control>();

        if (hit.Kind is HitKind.ShapePoint or HitKind.ShapeHandle or HitKind.ShapeOutline)
            return PointMenuItems(vm, hit);

        // Right-clicking something grouped with other things means the whole group, as a press does.
        if (hit.PanelId is { } linkedPanel && hit.Kind is HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody)
            vm.SelectGroupOf(linkedPanel, hit.BubbleIndex, hit.CharacterIndex, hit.ElementIndex);

        // Right-clicking something still part of the current multi-selection offers Group for
        // the whole selection (and Ungroup, if it holds a group), without collapsing it first (every
        // branch below starts by calling Select/SelectElement, which would). The same "still in the
        // selection" check PointerPressed uses to drag a multi-selection as one group (see OnPointerPressed).
        if (hit.PanelId is { } multiPanel && hit.Kind is HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody
            && vm.IsPartOfSelection(multiPanel, hit.BubbleIndex, hit.CharacterIndex, hit.ElementIndex) && vm.HasMultiSelection)
        {
            // Cut, Copy, Paste and Duplicate take the whole selection, as Group does.
            items.AddRange(ClipboardItems(vm));
            var group = Item(T("Group"), () => vm.GroupSelectionCommand.Execute(null), shortcut: "Group");
            group.IsEnabled = vm.GroupSelectionCommand.CanExecute(null);
            items.Add(group);
            if (vm.UngroupSelectionCommand.CanExecute(null))
                items.Add(Item(T("Ungroup"), () => vm.UngroupSelectionCommand.Execute(null), shortcut: "Ungroup"));
            if (vm.JoinBubblesLabel == T("Join"))
                items.Add(Item(T("Join bubbles"), () => vm.JoinBubblesCommand.Execute(null)));
            if (vm.SeparateBubblesCommand.CanExecute(null))
                items.Add(Item(T("Separate bubbles"), () => vm.SeparateBubblesCommand.Execute(null)));
            if (AlignMenus.For(vm) is { } alignAll)
                items.Add(alignAll);
            if (vm is { CanKeepAll: true, Packs: { } packs })
                items.Add(new MenuItem { Header = T("{0} in My Assets", vm.KeepAllText), ItemsSource = PackMenus.KeepAs(packs, into => packs.KeepSelection(vm, into)) });
            return items;
        }

        if (hit.Kind is HitKind.BubbleBody or HitKind.BubbleHandle or HitKind.TailBase or HitKind.TailTarget or HitKind.TailBend && hit.PanelId is { } bubblePanel)
        {
            var index = hit.BubbleIndex;
            vm.Select(bubblePanel, index);
            items.AddRange(ClipboardItems(vm));
            items.Add(Item(T("Edit text"), () => _viewModel!.RequestTextEdit(bubblePanel, index), "Enter"));
            var styles = new MenuItem { Header = T("Style") };
            styles.ItemsSource = vm.BubbleStyleChoices
                .Select(choice =>
                {
                    var item = Item(choice.Name, () => vm.SetBubbleStyle(bubblePanel, index, choice.Style));
                    ToolTip.SetTip(item, choice.Description);
                    return item;
                })
                .ToList();
            items.Add(styles);
            items.Add(Item(vm.JoinBubblesLabel == T("Join") ? T("Join bubbles") : T("Add joined bubble"), () => vm.JoinBubblesCommand.Execute(null)));
            if (vm.SeparateBubblesCommand.CanExecute(null))
                items.Add(Item(T("Separate from joined bubbles"), () => vm.SeparateBubblesCommand.Execute(null)));
            if (AlignMenus.For(vm) is { } alignBubble)
                items.Add(alignBubble);
            items.Add(new Separator());
            items.Add(Item(T("Add tail"), () => vm.AddBubbleTail(bubblePanel, index)));
            if (hit.Kind is HitKind.TailTarget or HitKind.TailBase or HitKind.TailBend)
            {
                var tail = hit.TailIndex;
                var curved = vm.Working.Panels[bubblePanel].Bubbles[index].Tails[tail].Bend != 0;
                items.Add(Item(curved ? T("Straighten this tail") : T("Curve this tail"), () => vm.SetTailCurved(bubblePanel, index, tail, !curved)));
                items.Add(Item(T("Remove this tail"), () => vm.RemoveBubbleTail(bubblePanel, index, tail)));
            }
            items.Add(new Separator());
            items.Add(Item(T("Bring to front"), () => vm.BringBubbleToFront(bubblePanel, index)));
            items.Add(Item(T("Send to back"), () => vm.SendBubbleToBack(bubblePanel, index)));
            items.Add(new Separator());
            items.Add(Item(T("Delete bubble"), () => vm.DeleteBubble(bubblePanel, index), "Del"));
        }
        else if (hit.Kind is HitKind.ElementBody or HitKind.ElementHandle or HitKind.RotateHandle or HitKind.LimbElementTip or HitKind.LimbElementJoint && hit.ElementIndex >= 0 && hit.PanelId is { } elementPanel)
        {
            var index = hit.ElementIndex;
            vm.SelectElement(elementPanel, index);
            items.AddRange(ClipboardItems(vm));
            var element = vm.Working.Panels[elementPanel].Elements[index];
            if (element is ProjectModel.Issues.TextElement)
            {
                items.Add(Item(T("Edit text"), () => vm.RequestElementTextEdit(elementPanel, index), "Enter"));
                items.Add(new MenuItem
                {
                    Header = T("Kind"),
                    ItemsSource = vm.TextPresetChoices.Select(choice => Item(choice.Name, () => vm.ApplyTextPresetCommand.Execute(choice.Preset))).ToList()
                });
                if (vm.CurrentTextStyle.Bend != 0)
                    items.Add(Item(T("Straighten"), () => vm.TextBend = 0));
                else
                    items.Add(Item(T("Arch"), () => vm.TextBend = 36));
                items.Add(Item(T("Bigger letters"), () => vm.BiggerTextCommand.Execute(null)));
                items.Add(Item(T("Smaller letters"), () => vm.SmallerTextCommand.Execute(null)));
                var style = vm.CurrentTextStyle;
                items.Add(ColorMenu(T("Text Fill"), new ColorMenuOptions(vm.SetTextColorCommand, T("No Fill"), T("More Fill Colors…"), style.Color)));
                items.Add(ColorMenu(T("Text Outline"), new ColorMenuOptions(vm.SetTextOutlineCommand, T("No Outline"), T("More Outline Colors…"), style.Outline,
                    vm.SetTextOutlineWeightCommand, style.OutlineWidthMm)));
                items.Add(ColorMenu(T("Shape Fill"), new ColorMenuOptions(vm.SetBoxFillCommand, T("No Fill"), T("More Fill Colors…"), style.BoxFill)));
                items.Add(ColorMenu(T("Shape Outline"), new ColorMenuOptions(vm.SetBoxOutlineCommand, T("No Outline"), T("More Outline Colors…"), style.BoxStroke,
                    vm.SetBoxWeightCommand, style.BoxStrokeWidthMm, vm.SetBoxDashCommand, style.BoxDash)));
            }
            else if (element is ProjectModel.Issues.ShapeElement or ProjectModel.Issues.SolidElement)
            {
                if (element is ProjectModel.Issues.SolidElement)
                {
                    items.Add(new MenuItem
                    {
                        Header = T("Seen from"),
                        ItemsSource = vm.SolidViewChoices.Select(choice => PictureItem(choice.Name, choice.Kind, choice.View, () => vm.SetSolidViewCommand.Execute(choice.View))).ToList()
                    });
                    items.Add(new MenuItem
                    {
                        Header = T("Kind"),
                        ItemsSource = vm.SolidKindChoices.Select(choice => PictureItem(choice.Name, choice.Kind, SolidView.AboveRight, () => vm.SetSolidKindCommand.Execute(choice.Kind))).ToList()
                    });
                    items.Add(Item(T("Convert to shapes"), () => vm.ConvertSolidCommand.Execute(null)));
                }
                else
                {
                    var editPoints = vm.IsEditingPoints
                        ? Item(T("Done editing points"), () => vm.IsEditingPoints = false, "Esc")
                        : Item(T("Edit points"), () => vm.IsEditingPoints = true, "Enter");
                    editPoints.IsEnabled = vm.CanEditPoints;
                    items.Add(editPoints);
                }
                var style = vm.CurrentShapeStyle;
                items.Add(ColorMenu(T("Fill"), new ColorMenuOptions(vm.SetFillColorCommand, T("No Fill"), T("More Fill Colors…"), style.Fill)));
                items.Add(ColorMenu(T("Outline"), new ColorMenuOptions(vm.SetStrokeColorCommand, T("No Outline"), T("More Outline Colors…"), style.Stroke,
                    vm.SetStrokeWeightCommand, style.StrokeWidthMm, vm.SetStrokeDashCommand, style.Dash)));
            }
            else if (element is ProjectModel.Issues.SpeedLinesElement)
            {
                var style = vm.CurrentSpeedLinesStyle;
                items.Add(ColorMenu(T("Color"), new ColorMenuOptions(vm.SetSpeedLinesColorCommand, null, T("More Colors…"), style.Color)));
                items.Add(new MenuItem
                {
                    Header = T("Lines"),
                    ItemsSource = new (string Name, int Count)[] { (T("Few"), 20), (T("Some"), 80), (T("Many"), 200) }
                        .Select(p => Item(p.Name, () => vm.SpeedLinesCount = p.Count)).ToList()
                });
                items.Add(new MenuItem { Header = T("Thickness"), ItemsSource = vm.WeightChoices.Select(w => Item(T(w.Name), () => vm.SpeedLinesThickness = w.Mm)).ToList() });
                items.Add(Item(T("Shuffle"), () => vm.ShuffleSpeedLinesCommand.Execute(null)));
            }
            else if (element is ProjectModel.Issues.FaceElement)
            {
                if (vm.FaceExpressionChoices.Count > 0)
                    items.Add(ChoiceMenu(T("Expression"), vm.FaceExpressionChoices));
                foreach (var row in vm.FaceExpressionRows)
                    items.Add(ChoiceMenu(row.Label, row.Choices));
                items.Add(Item(T("Flip"), () => vm.FlipElementCommand.Execute(null)));
            }
            else if (element is ProjectModel.Issues.LimbElement)
            {
                var style = vm.CurrentShapeStyle;
                items.Add(ChoiceMenu(vm.LimbEndLabel, vm.LimbEndChoices));
                items.Add(ColorMenu(T("Skin"), new ColorMenuOptions(vm.SetFillColorCommand, T("No Fill"), T("More Fill Colors…"), style.Fill)));
                items.Add(ColorMenu(T("Outline"), new ColorMenuOptions(vm.SetStrokeColorCommand, T("No Outline"), T("More Outline Colors…"), style.Stroke,
                    vm.SetStrokeWeightCommand, style.StrokeWidthMm, vm.SetStrokeDashCommand, style.Dash)));
                items.Add(Item(T("Flip"), () => vm.FlipElementCommand.Execute(null)));
            }
            else if (element is ProjectModel.Issues.GroupElement group)
            {
                if (vm.IsGeneratedContext)
                    items.Add(Item(T("Shuffle"), () => vm.ShuffleGeneratedCommand.Execute(null)));
                items.Add(Item(T("Ungroup"), () => vm.UngroupSelectionCommand.Execute(null), shortcut: "Ungroup"));
                if (vm.HasMyAssets)
                {
                    items.AddRange(MyAssetsItems(vm));
                    if (group.SourceId is { } source)
                        items.AddRange(PackMenus.AddToPack(vm.Packs, new ProjectModel.Objects.AssetPackMember(ProjectModel.Objects.AssetKind.ObjectGroup, source.Value),
                            vm.MyAssets?.Kept(source)?.Group.Name ?? T("The group")));
                }
            }
            if (vm.CanRotate)
                items.Add(RotateMenu(vm));
            if (AlignMenus.For(vm) is { } alignElement)
                items.Add(alignElement);
            items.Add(new Separator());
            var inFront = element.Layer == ProjectModel.Issues.ElementLayer.Foreground;
            items.Add(Item(inFront ? T("Put behind the characters") : T("Put in front of the characters"),
                () => vm.SetElementLayer(elementPanel, index, inFront ? ProjectModel.Issues.ElementLayer.Background : ProjectModel.Issues.ElementLayer.Foreground)));
            items.Add(Item(T("Bring to front"), () => vm.ReorderElement(elementPanel, index, toFront: true)));
            items.Add(Item(T("Send to back"), () => vm.ReorderElement(elementPanel, index, toFront: false)));
            items.Add(new Separator());
            items.Add(Item(element switch
            {
                ProjectModel.Issues.TextElement => T("Delete text"),
                ProjectModel.Issues.PictureElement => T("Delete picture"),
                ProjectModel.Issues.SpeedLinesElement => T("Delete speed lines"),
                ProjectModel.Issues.GroupElement { Recipe: { } recipe } => T("Delete {0}", T(GeneratorNames.Of(recipe)).ToLowerInvariant()),
                ProjectModel.Issues.GroupElement => T("Delete group"),
                ProjectModel.Issues.SolidElement solid => T("Delete {0}", T(SolidChoices.Name(solid.Shape)).ToLowerInvariant()),
                ProjectModel.Issues.FaceElement or ProjectModel.Issues.LimbElement => T("Delete {0}", LayerLabels.ElementName(element).ToLowerInvariant()),
                _ => T("Delete shape")
            }, () => vm.DeleteElement(elementPanel, index), "Del"));
        }
        else if (hit.Kind is HitKind.CharacterBody or HitKind.CharacterHandle or HitKind.LimbHandle or HitKind.BendHandle or HitKind.TrunkHandle or HitKind.RotateHandle && hit.CharacterIndex >= 0 && hit.PanelId is { } characterPanel)
        {
            var index = hit.CharacterIndex;
            vm.SelectCharacter(characterPanel, index);
            items.AddRange(ClipboardItems(vm));
            // A dot says which limb it is, even where another lies over it.
            var limb = hit.Kind is HitKind.LimbHandle or HitKind.BendHandle ? PartOf(hit.Limb) : vm.LimbAt(characterPanel, index, page);
            if (LimbItems(vm, characterPanel, index, limb) is { Count: > 0 } limbItems)
            {
                items.AddRange(limbItems);
                items.Add(new Separator());
            }
            if (vm.EditCharacterCommand.CanExecute(null))
                items.Add(Item(T("Edit character…"), () => vm.EditCharacterCommand.Execute(null)));
            var front = vm.SelectedCharacterView == ProjectModel.Geometry.ViewAngle.Front;
            foreach (var (view, name, header) in new[] { (ProjectModel.Geometry.ViewAngle.Front, "Front", T("Front view")), (ProjectModel.Geometry.ViewAngle.ThreeQuarter, "Turned", T("Turned view")), (ProjectModel.Geometry.ViewAngle.Profile, "Side", T("Side view")) })
            {
                if (vm.SelectedCharacterView != view)
                    items.Add(Item(header, () => vm.SetCharacterView(characterPanel, index, view), shortcut: $"{name}View"));
            }
            items.Add(Item(!front ? T("Face the other way") : T("Flip"), () => vm.FlipCharacter(characterPanel, index)));
            if (vm.CanTurnSelectedHead)
            {
                var head = new MenuItem { Header = T("Head") };
                head.ItemsSource = new[] { Item((vm.IsHeadWithBody ? "✓ " : "") + T("With the body"), () => vm.TurnHead(characterPanel, index, null)) }
                    .Concat(vm.HeadChoices.Select(choice => Item((choice.IsCurrent ? "✓ " : "") + choice.Name, () => vm.TurnHead(characterPanel, index, choice.Direction))))
                    .ToList();
                items.Add(head);
            }
            items.Add(Item(T("Bigger"), () => vm.ScaleCharacter(characterPanel, index, 1.1)));
            items.Add(Item(T("Smaller"), () => vm.ScaleCharacter(characterPanel, index, 1 / 1.1)));
            if (vm.SelectedCharacterHasOddScale)
                items.Add(Item(T("Match size to panel"), () => vm.MatchCharacterSize(characterPanel, index)));
            if (vm.CanRotate)
                items.Add(RotateMenu(vm));
            if (AlignMenus.For(vm) is { } alignCharacter)
                items.Add(alignCharacter);
            var poses = new MenuItem { Header = T("Pose") };
            var poseItems = PosePresets.All.Select(preset => (Control)Item(T(preset.Name), () => vm.ApplyPosePreset(characterPanel, index, preset))).ToList();
            if (vm.ShowsKeptPoses)
                poseItems.Add(new Separator());
            poseItems.AddRange(vm.KeptPoseChoices.Select(kept => Item(kept.Name, () => vm.ApplyKeptPose(characterPanel, index, kept.Kept))));
            if (vm.CanKeepPose)
                poseItems.Add(Item(T("Keep in My Assets"), () => vm.KeepPoseInMyAssets(characterPanel, index)));
            poses.ItemsSource = poseItems;
            items.Add(poses);
            var expressions = new MenuItem { Header = T("Expression") };
            // The presets, the character's saved faces, then a mix of your own: Eyes ▸, Brows ▸, Mouth ▸ one at a time.
            var saved = vm.SavedFaceChoices;
            var mixer = vm.ExpressionMixer;
            expressions.ItemsSource = ExpressionPresets.All.Select(preset => (Control)Item(T(preset.Name), () => vm.ApplyExpression(characterPanel, index, preset)))
                .Concat(saved.Count > 0 ? [new Separator()] : Array.Empty<Control>())
                .Concat(saved.Select(face => (Control)Item((face.IsCurrent ? "✓ " : "") + face.Name, () => vm.ApplySavedFace(characterPanel, index, face.Face))))
                .Concat(mixer.Count > 0 ? [new Separator()] : Array.Empty<Control>())
                .Concat(mixer.Select(row => (Control)new MenuItem
                {
                    Header = row.Label,
                    ItemsSource = row.Choices
                        .Select(choice => Item((choice.IsCurrent ? "✓ " : "") + choice.Name, () => vm.SetExpressionVariant(characterPanel, index, row.Slot, choice.Variant)))
                        .ToList()
                }))
                .ToList();
            items.Add(expressions);
            if (vm.PanelLookChoices is { Count: > 2 } looks)
            {
                var look = new MenuItem { Header = T("Look") };
                look.ItemsSource = looks.Select(choice => Item((choice.IsCurrent ? "✓ " : "") + choice.Name, () => vm.SetPanelLook(characterPanel, index, choice.Look))).ToList();
                items.Add(look);
            }
            items.Add(PanelOnlyMenu(vm, characterPanel, index));
            if (vm.SelectedCharacterIsPosed)
            {
                items.Add(Item(T("Mirror pose"), () => vm.MirrorCharacterPose(characterPanel, index)));
                items.Add(Item(T("Reset pose"), () => vm.ResetCharacterPose(characterPanel, index)));
            }
            items.Add(new Separator());
            items.Add(Item(T("Bring to front"), () => vm.ReorderCharacter(characterPanel, index, toFront: true)));
            items.Add(Item(T("Send to back"), () => vm.ReorderCharacter(characterPanel, index, toFront: false)));
            items.Add(new Separator());
            items.Add(Item(T("Remove from panel"), () => vm.DeleteCharacter(characterPanel, index), "Del"));
        }
        else if (PanelAt(page) is { } lockedPanelId && vm.Working.LayoutLocked)
        {
            vm.Select(lockedPanelId);
            if (vm.CanPaste)
            {
                // Paste explicitly targets the panel that was right-clicked, regardless of what's selected.
                items.Add(Item(T("Paste"), () => vm.PasteInto(lockedPanelId), shortcut: "Paste"));
                items.Add(new Separator());
            }
            var at = page;
            items.Add(Item(T("Add bubble here"), () =>
            {
                var index = vm.CreateBubble(lockedPanelId, at);
                if (index >= 0)
                    _viewModel!.RequestTextEdit(lockedPanelId, index);
            }));
            items.Add(AddTextItem(vm, lockedPanelId, at));
            items.Add(BackgroundMenu(vm, lockedPanelId));
            items.Add(BorderItem(vm, lockedPanelId));
            items.Add(new Separator());
            items.Add(Item(T("Unlock layout"), () => vm.IsLayoutLocked = false));
        }
        else if (PanelAt(page) is { } panelId)
        {
            vm.Select(panelId);
            items.AddRange(ClipboardItems(vm));
            var at = page;
            items.Add(Item(T("Add bubble here"), () =>
            {
                var index = vm.CreateBubble(panelId, at);
                if (index >= 0)
                    _viewModel!.RequestTextEdit(panelId, index);
            }));
            items.Add(AddTextItem(vm, panelId, at));
            if (vm.HasMyAssetsObjectGroups)
            {
                items.Add(new MenuItem
                {
                    Header = T("Insert from My Assets"),
                    ItemsSource = vm.MyAssetsObjectGroups.Select(group => Item(group.Name, () => vm.InsertObjectGroup(group))).ToList()
                });
            }
            items.Add(BackgroundMenu(vm, panelId));
            items.Add(BorderItem(vm, panelId));
            // The panel as Shape Fill and Shape Outline see it: its background colour and its border.
            var style = vm.CurrentPanelStyle;
            items.Add(ColorMenu(T("Shape Fill"), new ColorMenuOptions(vm.SetPanelFillCommand, T("No Fill"), T("More Fill Colors…"), style.Fill)));
            items.Add(ColorMenu(T("Shape Outline"), new ColorMenuOptions(vm.SetPanelOutlineCommand, T("No Outline"), T("More Outline Colors…"), style.Stroke,
                vm.SetPanelOutlineWeightCommand, style.StrokeWidthMm, vm.SetPanelOutlineDashCommand, style.Dash)));
            items.Add(new Separator());
            // A thought cloud was never part of the grid, so it can't be split - same rule
            // SplitColumnsCommand/SplitRowsCommand enforce for the ribbon (IsSelectedPanelCloud).
            // It gets its trail here instead, on or off.
            if (vm.IsSelectedPanelCloud)
            {
                items.Add(vm.SelectedPanel!.Trail is not null
                    ? Item(T("Remove thought trail"), () => vm.RemoveThoughtTrail(panelId))
                    : Item(T("Add thought trail"), () => vm.AddThoughtTrail(panelId)));
                items.Add(new Separator());
            }
            else
            {
                items.AddRange(PanelShapeMenuItems(vm, panelId));
                items.Add(new Separator());
            }
            items.Add(Item(T("Delete panel"), () => vm.DeletePanel(panelId), "Del"));
        }
        else
        {
            vm.ClearSelection();
            if (vm.CanPaste)
            {
                items.Add(Item(T("Paste"), () => vm.Paste(), shortcut: "Paste"));
                items.Add(new Separator());
            }
            var layouts = new MenuItem { Header = T("Page layout") };
            layouts.ItemsSource = PanelLayoutPresets.All.Select(preset => Item(preset.Name, () => vm.ApplyLayoutPreset(preset))).ToList();
            items.Add(layouts);
            items.Add(Item(T("Fit page"), FitPage, shortcut: "FitPage"));
            items.Add(Item(T("Actual size"), ActualSize, shortcut: "ActualSize"));
        }
        return items;
    }

    /// <summary>
    /// The right-click menu on a point of the shape being edited (or one of its handles) - smooth
    /// or sharp, delete it, open the shape there - or on its outline: add a point there, close a
    /// line into a shape. PowerPoint's Edit Points menu.
    /// </summary>
    private static List<Control> PointMenuItems(PageEditorViewModel vm, Hit hit)
    {
        var items = new List<Control>();
        if (hit.Kind == HitKind.ShapeOutline)
        {
            var (segment, t) = (hit.Segment, hit.T);
            items.Add(Item(T("Add point"), () => vm.AddPoint(segment, t)));
        }
        else
        {
            var index = hit.PointIndex;
            vm.SelectPoint(index);
            var smooth = Item(T("Smooth point"), () => vm.SetPointKind(index, AnchorHandleKind.Smooth));
            smooth.ToggleType = MenuItemToggleType.Radio;
            smooth.IsChecked = vm.IsSelectedPointSmooth;
            var corner = Item(T("Corner point"), () => vm.SetPointKind(index, AnchorHandleKind.Corner));
            corner.ToggleType = MenuItemToggleType.Radio;
            corner.IsChecked = vm.IsSelectedPointCorner;
            var delete = Item(T("Delete point"), vm.DeleteSelectedPoint, "Del");
            delete.IsEnabled = vm.CanDeleteSelectedPoint;
            items.AddRange([smooth, corner, delete]);
            if (vm.CanOpenShape)
                items.Add(Item(T("Open the shape here"), () => vm.OpenEditedShapeAt(index)));
        }
        if (vm.CanCloseShape)
            items.Add(Item(T("Close the shape"), vm.CloseEditedShape));
        items.Add(new Separator());
        items.Add(Item(T("Done editing points"), () => vm.IsEditingPoints = false, "Esc"));
        return items;
    }

    /// <summary>Word's Cut, Copy and Paste - and Duplicate - for what the menu was opened on (already selected), then a separator.</summary>
    private static IEnumerable<Control> ClipboardItems(PageEditorViewModel vm)
    {
        var paste = Item(T("Paste"), () => vm.Paste(), shortcut: "Paste");
        paste.IsEnabled = vm.CanPaste;
        return
        [
            Item(T("Cut"), () => vm.Cut(), shortcut: "Cut"),
            Item(T("Copy"), () => vm.Copy(), shortcut: "Copy"),
            paste,
            Item(T("Duplicate"), () => vm.Duplicate(), shortcut: "Duplicate"),
            new Separator()
        ];
    }

    private static MenuItem AddTextItem(PageEditorViewModel vm, PanelId panelId, Point2D at) => Item(T("Add text here"), () =>
    {
        var index = vm.CreateText(panelId, at);
        if (index >= 0)
            vm.RequestElementTextEdit(panelId, index);
    }, "T");

    /// <summary>A group and My Assets: keeping it there, or bringing the two back together (docs/asset-packs.md §6.4) - what the inspector's My Assets section offers too.</summary>
    private static IEnumerable<Control> MyAssetsItems(PageEditorViewModel vm)
    {
        var state = vm.SelectedGroupKeptState();
        MenuItem Save(string header) => Item(header, () => vm.KeepGroupInMyAssetsCommand.Execute(null));
        MenuItem Update(string header) => Item(header, () => vm.UpdateGroupFromMyAssetsCommand.Execute(null));
        MenuItem KeepAsNew() => Item(T("Keep as a new one in My Assets"), () => vm.KeepGroupAsNewCommand.Execute(null));
        switch (state)
        {
            case KeptState.NotKept:
                return [Save(T("Keep in My Assets"))];
            case KeptState.Kept:
                var kept = Save(T("Kept in My Assets"));
                kept.IsEnabled = false;
                return [kept];
            case KeptState.ChangedInMyAssets or KeptState.ChangedInBoth when vm.SelectedGroupUpdate is { } update:
                List<Control> items = [Update(T("Update from My Assets")), Item(T("Keep as is"), () => update.KeepAsIsCommand.Execute(null))];
                if (update.CanSave)
                    items.Add(Save(T("Save this one to My Assets")));
                return items;
            default:
                return [Save(T("Save to My Assets")), Update(T("Use the one in My Assets")), KeepAsNew()];
        }
    }

    /// <summary>Background ▸ every choice, for this panel - offered on a locked layout too, since a background isn't layout.</summary>
    private static MenuItem RotateMenu(PageEditorViewModel vm)
    {
        var straighten = Item(T("Straighten"), () => vm.StraightenCommand.Execute(null));
        straighten.IsEnabled = vm.StraightenCommand.CanExecute(null);
        return new MenuItem
        {
            Header = T("Rotate"),
            ItemsSource = new List<Control>
            {
                Item(T("Right 90°"), () => vm.RotateRightCommand.Execute(null)),
                Item(T("Left 90°"), () => vm.RotateLeftCommand.Execute(null)),
                Item(T("Upside down"), () => vm.SelectedRotation += 180),
                straighten
            }
        };
    }

    private static MenuItem BackgroundMenu(PageEditorViewModel vm, PanelId panelId)
    {
        var items = vm.BackgroundChoices.Select(choice => (object)Item(T(choice.Name), () => vm.SetPanelBackground(panelId, choice.Background))).ToList();
        if (vm.CanImportPictures)
        {
            items.Add(new Separator());
            items.Add(Item(T("Picture…"), () => vm.RequestPictureImport(panelId, asBackground: true)));
        }
        var canKeep = vm.CanKeepBackgroundOf(panelId);
        if (canKeep || vm.KeptBackgrounds.Count > 0)
            items.Add(new Separator());
        items.AddRange(vm.KeptBackgrounds.Select(kept => Item(kept.Name, () => vm.UseKeptBackground(panelId, kept))));
        if (canKeep)
            items.Add(Item(T("Keep in My Assets"), () => vm.KeepBackgroundInMyAssets(panelId)));
        return new MenuItem { Header = T("Background"), ItemsSource = items };
    }

    /// <summary>Border, ticked while the panel has one - offered on a locked layout too, since a border isn't layout.</summary>
    private static MenuItem BorderItem(PageEditorViewModel vm, PanelId panelId)
    {
        var hasBorder = vm.Working.Panels.TryGetValue(panelId, out var panel) && !panel.Borderless;
        var item = Item(T("Border"), () => vm.SetPanelBorder(panelId, !hasBorder));
        item.ToggleType = MenuItemToggleType.CheckBox;
        item.IsChecked = hasBorder;
        return item;
    }

    /// <summary>A submenu holding Word's colour menu (<see cref="ColorMenus"/>) - the same palette, None, More Colors…, Weight and Dashes as the ribbon's buttons.</summary>
    private MenuItem ColorMenu(string header, ColorMenuOptions options) =>
        new() { Header = header, ItemsSource = ColorMenus.Items(options, () => _contextMenu?.Close(), this, atPointer: true) };

    /// <param name="gesture">Keys nobody can change (Del, Enter).</param>
    /// <param name="shortcut">A changeable shortcut's id, to show the keys it has now.</param>
    private static MenuItem Item(string header, Action action, string? gesture = null, string? shortcut = null)
    {
        var item = new MenuItem { Header = header };
        if (shortcut != null)
            Shortcut.SetFor(item, shortcut);
        if (gesture != null)
            item.InputGesture = KeyGesture.Parse(gesture switch { "Del" => "Delete", "Esc" => "Escape", _ => gesture });
        item.Click += (_, _) => action();
        return item;
    }

    private static MenuItem PictureItem(string header, SolidKind kind, SolidView view, Action action)
    {
        var item = Item(header, action);
        item.Icon = new SolidPicture { Kind = kind, View = view };
        return item;
    }

    // ---------------------------------------------------------------- cursors

    private void UpdateCursor(Hit? hit)
    {
        var vm = _viewModel;
        if (vm == null)
            return;

        StandardCursorType type;
        if (_drag == DragKind.Pan || _spaceHeld || vm.Tool == PageEditorTool.Pan)
            type = StandardCursorType.Hand;
        else if (vm.Tool is PageEditorTool.Panel or PageEditorTool.Bubble || vm.IsShapeTool)
            type = StandardCursorType.Cross;
        else if (vm.Tool == PageEditorTool.Text)
            type = StandardCursorType.Ibeam;
        else if (_duplicating || _drag == DragKind.None && _altHeld && hit is not null && CanDuplicate(hit))
            type = StandardCursorType.DragCopy;
        else if (hit == null)
            type = _drag is DragKind.MoveBubble or DragKind.MovePanel or DragKind.MoveCharacter or DragKind.MoveElement or DragKind.MovePoint or DragKind.InsertPoint
                ? StandardCursorType.SizeAll
                : StandardCursorType.Arrow;
        else
            type = hit.Kind switch
            {
                HitKind.TailTarget or HitKind.TailBase or HitKind.TailBend or HitKind.TextBend or HitKind.TrailTarget or HitKind.TrailBase
                    or HitKind.LimbHandle or HitKind.BendHandle or HitKind.TrunkHandle or HitKind.ShapeHandle or HitKind.RotateHandle
                    or HitKind.LimbElementTip or HitKind.LimbElementJoint or HitKind.SlantEnd => StandardCursorType.Hand,
                HitKind.SlantBody => hit.Slant!.Orientation == BoundaryOrientation.Vertical ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth,
                HitKind.ShapePoint => StandardCursorType.SizeAll,
                HitKind.ShapeOutline => StandardCursorType.Cross,
                HitKind.BubbleHandle or HitKind.PanelCorner or HitKind.PanelEdge => EdgeCursor(hit.Edges),
                HitKind.CharacterHandle or HitKind.ElementHandle => EdgeCursor(Turned(hit.Edges, vm.SelectedRotation)),
                HitKind.Gutter => hit.Gutter!.Drag.Orientation == BoundaryOrientation.Vertical ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth,
                HitKind.PanelBody when vm.Working.LayoutLocked => StandardCursorType.Arrow,
                HitKind.BubbleBody or HitKind.PanelBody or HitKind.CharacterBody or HitKind.ElementBody => StandardCursorType.SizeAll,
                _ => StandardCursorType.Arrow
            };

        CursorType = type;
        if (!_cursors.TryGetValue(type, out var cursor))
        {
            try
            {
                cursor = new Cursor(type);
            }
            catch (Exception)
            {
                return; // no cursor support on this platform (e.g. headless) - purely cosmetic
            }
            _cursors[type] = cursor;
        }
        Cursor = cursor;
    }

    /// <summary>Whether an Alt+drag on <paramref name="hit"/> would drag a copy of it away (what the copy cursor promises).</summary>
    private bool CanDuplicate(Hit hit) => hit.Kind switch
    {
        HitKind.BubbleBody or HitKind.CharacterBody or HitKind.ElementBody => true,
        HitKind.PanelBody => !_viewModel!.Working.LayoutLocked,
        _ => false
    };

    /// <summary>The cursor showing now, for headless UI tests (which have no real cursor to look at).</summary>
    public StandardCursorType CursorType { get; private set; } = StandardCursorType.Arrow;

    /// <summary>The edges a handle of something turned <paramref name="degrees"/> now points like, to the nearest eighth of a turn.</summary>
    private static RectEdges Turned(RectEdges edges, double degrees)
    {
        RectEdges[] round = // clockwise from the top
        [
            RectEdges.Top, RectEdges.Top | RectEdges.Right, RectEdges.Right, RectEdges.Right | RectEdges.Bottom,
            RectEdges.Bottom, RectEdges.Bottom | RectEdges.Left, RectEdges.Left, RectEdges.Left | RectEdges.Top
        ];
        var at = Array.IndexOf(round, edges);
        return at < 0 ? edges : round[((at + (int)Math.Round(degrees / 45)) % 8 + 8) % 8];
    }

    private static StandardCursorType EdgeCursor(RectEdges edges) => edges switch
    {
        RectEdges.Left | RectEdges.Top => StandardCursorType.TopLeftCorner,
        RectEdges.Right | RectEdges.Top => StandardCursorType.TopRightCorner,
        RectEdges.Right | RectEdges.Bottom => StandardCursorType.BottomRightCorner,
        RectEdges.Left | RectEdges.Bottom => StandardCursorType.BottomLeftCorner,
        RectEdges.Left or RectEdges.Right => StandardCursorType.SizeWestEast,
        RectEdges.Top or RectEdges.Bottom => StandardCursorType.SizeNorthSouth,
        _ => StandardCursorType.SizeAll
    };

    // ---------------------------------------------------------------- geometry helpers

    /// <summary>Moves only the grabbed edges by the drag delta - the grabbed corner follows the pointer without jumping to it.</summary>
    private static Rect2D MoveEdges(Rect2D start, RectEdges edges, double dx, double dy)
    {
        var left = start.Left + (edges.HasFlag(RectEdges.Left) ? dx : 0);
        var right = start.Right + (edges.HasFlag(RectEdges.Right) ? dx : 0);
        var top = start.Top + (edges.HasFlag(RectEdges.Top) ? dy : 0);
        var bottom = start.Bottom + (edges.HasFlag(RectEdges.Bottom) ? dy : 0);
        if (right - left < 1)
        {
            if (edges.HasFlag(RectEdges.Left)) left = right - 1;
            else right = left + 1;
        }
        if (bottom - top < 1)
        {
            if (edges.HasFlag(RectEdges.Top)) top = bottom - 1;
            else bottom = top + 1;
        }
        return Rect2D.FromEdges(left, top, right, bottom);
    }

    private static Rect2D RectFromPoints(Point2D a, Point2D b) =>
        Rect2D.FromEdges(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    private static bool Contains(Rect2D r, Point2D p) => p.X >= r.Left && p.X <= r.Right && p.Y >= r.Top && p.Y <= r.Bottom;

    private static bool InEllipse(Rect2D r, Point2D p)
    {
        if (r.Width <= 0 || r.Height <= 0)
            return false;
        var dx = (p.X - r.MidX) / (r.Width / 2);
        var dy = (p.Y - r.MidY) / (r.Height / 2);
        return dx * dx + dy * dy <= 1;
    }

    private static double Dist(Point2D a, Point2D b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    private enum DragKind
    {
        None,
        Pan,
        PendingMovePanel,
        MovePanel,
        PendingMoveBubble,
        MoveBubble,
        ResizePanel,
        ResizeBubble,
        MoveTailTarget,
        SlideTailAttachment,
        BendTail,
        BendText,
        MoveTrailTarget,
        SlideTrailAttachment,
        DragGutter,
        DragSlant,
        CreatePanel,
        CreateBubble,
        PendingMoveCharacter,
        MoveCharacter,
        ResizeCharacter,
        PoseLimb,
        PoseBend,
        PoseTrunk,
        PoseLimbElementTip,
        PoseLimbElementJoint,
        PendingMoveElement,
        MoveElement,
        ResizeElement,
        Rotate,
        DrawShape,
        CreateText,
        PendingMoveGroup,
        MoveGroup,
        PendingMovePoint,
        MovePoint,
        MoveHandle,
        InsertPoint,
        PlaceFreeformPoint
    }
}

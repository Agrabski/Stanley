using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>One of Panel › Shape's shapes: its name, its outline as a small picture, and whether the selected panel has it now.</summary>
public sealed record PanelShapeChoice(PanelKind Kind, string Name, bool IsCurrent)
{
    /// <summary>The shape's real outline at thumbnail size - made when a gallery first shows it, since a geometry needs a running Avalonia.</summary>
    public Geometry Picture => PanelShapePictures.Of(Kind);

    public string Tip => Kind == PanelKind.Rectangle ? T("Rectangle - the usual panel; brings any shape back to it") : T("{0} - make this panel that shape", Name);
}

/// <summary>
/// Panels that aren't rectangles (docs/panel-shapes.md): a split along a slanted line and the
/// drag that leans it afterwards, a shape from the Panel › Shape gallery, and Edit Outline,
/// which hands a panel's outline to the point editing a drawn shape has
/// (<see cref="IsEditingPoints"/>, PageEditorViewModel.Points.cs). All of it is the page's
/// layout, so a locked layout allows none of it.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>The panel whose outline is being edited point by point.</summary>
    private PanelId? _editingOutlinePanel;

    private void InitializePanelShapeCommands()
    {
        SplitSlantedColumnsCommand = new RelayCommand(() => SplitSelectedSlanted(BoundaryOrientation.Vertical), () => CanSplitSlanted);
        SplitSlantedRowsCommand = new RelayCommand(() => SplitSelectedSlanted(BoundaryOrientation.Horizontal), () => CanSplitSlanted);
        SetPanelShapeCommand = new RelayCommand<PanelShapeChoice>(choice =>
        {
            if (choice != null && _selectedPanelId is { } id)
                SetPanelShape(id, choice.Kind);
        }, _ => CanSetPanelShape);
    }

    private void NotifyPanelShapeCommands()
    {
        SplitSlantedColumnsCommand.NotifyCanExecuteChanged();
        SplitSlantedRowsCommand.NotifyCanExecuteChanged();
        SetPanelShapeCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(CanSplitSelectedPanel));
        OnPropertyChanged(nameof(SplitColumnsTip));
        OnPropertyChanged(nameof(SplitRowsTip));
        OnPropertyChanged(nameof(SplitSlantedColumnsTip));
        OnPropertyChanged(nameof(SplitSlantedRowsTip));
        OnPropertyChanged(nameof(CanSetPanelShape));
        OnPropertyChanged(nameof(PanelShapeChoices));
        OnPropertyChanged(nameof(PanelShapeName));
        OnPropertyChanged(nameof(CanEditOutline));
        OnPropertyChanged(nameof(IsEditingOutline));
        OnPropertyChanged(nameof(EditOutlineTip));
    }

    // ---------------------------------------------------------------- splitting

    /// <summary>Panel › Split › Slanted: the selected panel cut in two side by side along a slanted line.</summary>
    public IRelayCommand SplitSlantedColumnsCommand { get; private set; } = null!;

    /// <summary>Panel › Split › Slanted: the selected panel cut in two, one above the other, along a slanted line.</summary>
    public IRelayCommand SplitSlantedRowsCommand { get; private set; } = null!;

    /// <summary>Whether the straight splits have two halves to make of the selected panel: not of a thought cloud, a slanted half or an outline drawn by hand.</summary>
    public bool CanSplitSelectedPanel => HasSelectedPanel && !Working.LayoutLocked && SelectedPanel is { } panel && panel.Kind != PanelKind.Cloud && PanelShapes.IsGenerated(panel.Kind);

    private bool CanSplitSlanted => HasSelectedPanel && !Working.LayoutLocked && SelectedPanel is { Kind: PanelKind.Rectangle };

    public string SplitColumnsTip => SplitTip(T("Split this panel into two side-by-side panels"), slanted: false);

    public string SplitRowsTip => SplitTip(T("Split this panel into two stacked panels"), slanted: false);

    public string SplitSlantedColumnsTip => SplitTip(T("Split this panel into two side-by-side panels along a slanted line - drag the dots at its ends to lean it"), slanted: true);

    public string SplitSlantedRowsTip => SplitTip(T("Split this panel into two stacked panels along a slanted line - drag the dots at its ends to lean it"), slanted: true);

    /// <summary>What a split button says: what it does, or - when it can't split this panel - why not and what to do about it.</summary>
    private string SplitTip(string does, bool slanted) => SelectedPanel switch
    {
        null => does,
        _ when Working.LayoutLocked => T("The layout is locked - unlock it to split panels"),
        { Kind: PanelKind.Cloud } => T("A thought cloud can't be split"),
        { Kind: PanelKind.Slanted or PanelKind.Custom } => T("This panel's outline can't be split - make it a rectangle first (Shape › Rectangle)"),
        { Kind: not PanelKind.Rectangle } when slanted => T("Only a rectangular panel splits along a slant - make it a rectangle first (Shape › Rectangle)"),
        _ => does
    };

    private void SplitSelectedSlanted(BoundaryOrientation orientation)
    {
        if (_selectedPanelId is { } id)
            SplitPanelSlanted(id, orientation);
    }

    /// <summary>Cuts a rectangular panel in two along a slanted line, a gutter between the halves (one undo step; the first half stays selected, its slant's dots showing).</summary>
    public void SplitPanelSlanted(PanelId id, BoundaryOrientation orientation)
    {
        if (Working.LayoutLocked)
        {
            Apply(EditResult<PageDocument>.Failure(T("Layout is locked.")));
            return;
        }
        if (!Working.Panels.TryGetValue(id, out var panel))
        {
            Apply(EditResult<PageDocument>.Failure(T("Unknown panel '{0}'.", id)));
            return;
        }
        var split = PanelSlants.Split(panel, orientation, Grid.GutterMm);
        if (!split.IsValid)
        {
            Apply(EditResult<PageDocument>.Failure(split.Error!));
            return;
        }

        var (first, second) = split.Value;
        var order = Working.PanelOrder.ToList();
        order.Insert(order.IndexOf(id) + 1, second.Id);
        var panels = new Dictionary<PanelId, Panel>(Working.Panels) { [first.Id] = first, [second.Id] = second };
        Apply(EditResult<PageDocument>.Success(Working with { PanelOrder = order, Panels = panels }));
        if (_selectedPanelId is { } selected && selected.Equals(id))
            Select(first.Id);
    }

    // ---------------------------------------------------------------- dragging a slant

    /// <summary>The slanted gutters the selected panel is a half of - whose ends show as dots to drag. None while the layout is locked.</summary>
    public IReadOnlyList<PanelSlant> SelectedPanelSlants =>
        IsPanelContext && !Working.LayoutLocked && _selectedPanelId is { } id && SelectedPanel is { Kind: PanelKind.Slanted }
            ? PanelSlants.Of(Working.Panels.Values, id)
            : [];

    public void BeginDragSlant(PanelSlant slant)
    {
        if (Working.LayoutLocked)
            return;
        BeginGesture();
    }

    /// <summary>
    /// Drags <paramref name="slant"/> (as it was when the drag began) by <paramref name="delta"/>
    /// along the edges its ends are on: one end, leaning it, or the whole gutter. With snapping
    /// on, an end dragged close to level with the other end snaps there - a straight gutter again.
    /// </summary>
    public void UpdateDragSlant(PanelSlant slant, SlantGrip grip, double delta, double snapTolerance)
    {
        var start = slant.Start + (grip != SlantGrip.End ? delta : 0);
        var end = slant.End + (grip != SlantGrip.Start ? delta : 0);
        if (SnapEnabled && snapTolerance > 0 && grip != SlantGrip.Whole && Math.Abs(start - end) <= snapTolerance)
        {
            if (grip == SlantGrip.Start)
                start = end;
            else
                end = start;
            ActiveGuides = [new SnapGuide(slant.Orientation, start)];
        }
        else
        {
            ActiveGuides = [];
        }

        var moved = PanelSlants.Move(Committed.Panels, slant, start, end);
        UpdateGesture(moved.IsValid
            ? EditResult<PageDocument>.Success(Committed with { Panels = moved.Value })
            : EditResult<PageDocument>.Failure(moved.Error!));
    }

    // ---------------------------------------------------------------- the shape gallery

    /// <summary>Panel › Shape: makes the selected panel one of the gallery's shapes.</summary>
    public IRelayCommand<PanelShapeChoice> SetPanelShapeCommand { get; private set; } = null!;

    /// <summary>A panel is selected whose shape can be picked: any but a thought cloud, on a layout that isn't locked.</summary>
    public bool CanSetPanelShape => HasSelectedPanel && !Working.LayoutLocked && SelectedPanel is { Kind: not PanelKind.Cloud };

    /// <summary>What the selected panel's shape is called: the gallery button's label.</summary>
    public string PanelShapeName => SelectedPanel is { } panel ? T(PanelShapeEditing.Name(panel.Kind)) : T(PanelShapeEditing.Name(PanelKind.Rectangle));

    /// <summary>The gallery: every shape a panel can be given, the selected panel's own ticked.</summary>
    public IReadOnlyList<PanelShapeChoice> PanelShapeChoices
    {
        get
        {
            // The same list until another shape is the current one, so a gallery showing it isn't rebuilt at every edit.
            var current = SelectedPanel?.Kind;
            if (_panelShapeChoices is null || current != _panelShapeChoicesFor)
            {
                _panelShapeChoicesFor = current;
                _panelShapeChoices = PanelShapeEditing.Gallery
                    .Select(kind => new PanelShapeChoice(kind, T(PanelShapeEditing.Name(kind)), kind == current)).ToList();
            }
            return _panelShapeChoices;
        }
    }

    private IReadOnlyList<PanelShapeChoice>? _panelShapeChoices;
    private PanelKind? _panelShapeChoicesFor;

    public void SetPanelShape(PanelId id, PanelKind kind)
    {
        if (Working.LayoutLocked)
        {
            Apply(EditResult<PageDocument>.Failure(T("Layout is locked.")));
            return;
        }
        if (Working.Panels.TryGetValue(id, out var panel) && panel.Kind == kind)
            return; // already that shape: nothing to undo
        Apply(EditPanel(Working, id, p => PanelShapeEditing.SetKind(p, kind, PageBounds)));
    }

    // ---------------------------------------------------------------- editing the outline

    /// <summary>One panel itself is selected - not something in it - whose outline can be edited: any but a thought cloud's, on a layout that isn't locked.</summary>
    public bool CanEditOutline => IsPanelContext && !HasMultiSelection && !Working.LayoutLocked && SelectedPanel is { } panel && PanelShapeEditing.CanEditOutline(panel);

    public string EditOutlineTip => SelectedPanel switch
    {
        _ when Working.LayoutLocked => T("The layout is locked - unlock it to edit a panel's outline"),
        { Kind: PanelKind.Cloud } => T("A thought cloud keeps its shape"),
        _ => T("Edit this panel's outline point by point: drag a point, press the outline to add one, bend the curve by a point's handles (or double-click the panel's border)")
    };

    /// <summary>
    /// Panel › Edit Outline (or a double-click on the panel's border): the selected panel shows its
    /// outline's points, edited exactly as a drawn shape's are - it is <see cref="IsEditingPoints"/>
    /// with the panel's outline as the shape (<see cref="PointShape"/>). Selecting anything else,
    /// another tool, Enter or Esc ends it.
    /// </summary>
    public bool IsEditingOutline
    {
        get => _editingOutlinePanel is { } id && CanEditOutline && id.Equals(_selectedPanelId);
        set
        {
            if (value == IsEditingOutline)
            {
                RaisePointsChanged(); // a toggle that flipped itself needs to hear it didn't
                return;
            }
            if (value)
                StartEditingOutline();
            else
                StopEditingOutline();
        }
    }

    private void StartEditingOutline()
    {
        if (!CanEditOutline)
            return;
        if (Tool != PageEditorTool.Select)
            Tool = PageEditorTool.Select;
        _editingPointsId = null;
        _editingOutlinePanel = _selectedPanelId;
        _selectedPointIndex = -1;
        _notice = null;
        RaisePointsChanged();
    }

    private void StopEditingOutline()
    {
        if (_editingOutlinePanel is null)
            return;
        _editingOutlinePanel = null;
        _selectedPointIndex = -1;
        RaisePointsChanged();
    }

    /// <summary>Ends outline editing once what it was for is gone - another selection, something in the panel picked, the layout locked, the panel deleted - and lets go of a point an undo took away.</summary>
    private void DropStaleOutlineEditing()
    {
        if (_editingOutlinePanel is null)
            return;
        if (!IsEditingOutline)
        {
            _editingOutlinePanel = null;
            _selectedPointIndex = -1;
        }
        else if (_selectedPointIndex >= SelectedPanel!.Shape.Anchors.Count)
        {
            _selectedPointIndex = -1;
        }
        RaisePointsChanged();
    }

    /// <summary>The outline being edited, as the closed shape the point editing works on.</summary>
    private ShapeElement? OutlineShape => IsEditingOutline ? PanelShapeEditing.Outline(SelectedPanel!) : null;

    /// <summary>One point edit on a panel's outline, in <paramref name="document"/>.</summary>
    private EditResult<PageDocument> EditOutlineOfPanel(PageDocument document, PanelId panelId, Func<ShapeElement, EditResult<ShapeElement>> edit) =>
        EditPanel(document, panelId, p => PanelShapeEditing.EditOutline(p, edit, PageBounds));

    /// <summary>The outline's side of <see cref="BeginInsertPoint"/>: the document with the new point in the panel's outline, and the point's index.</summary>
    private (PageDocument Document, int Index)? WithOutlinePoint(PanelId panelId, int segment, double t)
    {
        if (!Committed.Panels.TryGetValue(panelId, out var panel) || ShapePointEditing.InsertPoint(PanelShapeEditing.Outline(panel), segment, t) is not { IsValid: true } inserted)
            return null;
        var (withPoint, index) = inserted.Value;
        var edited = EditOutlineOfPanel(Committed, panelId, _ => EditResult<ShapeElement>.Success(withPoint));
        return edited.IsValid ? (edited.Value, index) : null;
    }
}

/// <summary>The gallery's small pictures of each panel shape: its real outline (<see cref="PanelShapes.For"/>) at thumbnail size.</summary>
internal static class PanelShapePictures
{
    private static readonly Rect2D Box = new(1, 1, 26, 18);
    private static readonly Dictionary<PanelKind, Geometry> Made = [];

    public static Geometry Of(PanelKind kind)
    {
        if (Made.TryGetValue(kind, out var made))
            return made;
        var anchors = (PanelShapes.For(kind, Box) ?? PanelShapes.Rectangle(Box)).Anchors;
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            static Point At(Point2D p) => new(p.X, p.Y);
            context.BeginFigure(At(anchors[0].Point), isFilled: true);
            for (var i = 1; i <= anchors.Count; i++)
            {
                var (from, to) = (anchors[i - 1], anchors[i % anchors.Count]);
                context.CubicBezierTo(At(from.OutHandle), At(to.InHandle), At(to.Point));
            }
            context.EndFigure(isClosed: true);
        }
        return Made[kind] = geometry;
    }
}

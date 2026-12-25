using Avalonia.Controls;
using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Panel = Stanley.ProjectModel.Issues.Panel;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>The page canvas's side of panels that aren't rectangles (docs/panel-shapes.md): pressing a slant, a shaped panel's border and corners, and the right-click menu's split, shape and outline items.</summary>
public sealed partial class PageCanvasControl
{
    private PanelSlant? _dragSlant;
    private SlantGrip _dragSlantGrip;

    /// <summary>One of the dots at the ends of the selected half's slants under <paramref name="p"/> - they show, and can be grabbed, only while it's selected (none on a locked layout).</summary>
    private Hit? SlantEndAt(Point2D p, double tol)
    {
        var vm = _viewModel!;
        foreach (var slant in vm.SelectedPanelSlants)
        {
            if (Dist(slant.StartPoint, p) <= tol)
                return new Hit(HitKind.SlantEnd, vm.SelectedPanelId, Slant: slant, Grip: SlantGrip.Start);
            if (Dist(slant.EndPoint, p) <= tol)
                return new Hit(HitKind.SlantEnd, vm.SelectedPanelId, Slant: slant, Grip: SlantGrip.End);
        }
        return null;
    }

    /// <summary>
    /// A slanted gutter under <paramref name="p"/>, to drag as a whole - but not one dragged level
    /// again, which is an ordinary gutter and found as one (so it takes the panels lined up along it too).
    /// </summary>
    private Hit? SlantBodyAt(Point2D p)
    {
        var doc = _viewModel!.Working;
        return !doc.LayoutLocked && PanelSlants.FindAt(doc.Panels.Values, p, EdgeBandPx / _zoom) is { } under && Math.Abs(under.Start - under.End) > 0.5
            ? new Hit(HitKind.SlantBody, Slant: under, Grip: SlantGrip.Whole)
            : null;
    }

    /// <summary>The corner of <paramref name="panel"/>'s box at <paramref name="p"/> that resizes it (<see cref="PanelShapeHits.CornerHandles"/>).</summary>
    private RectEdges PanelCornerAt(Panel panel, Point2D p, double tol)
    {
        if (panel.Kind != PanelKind.Slanted)
            return HitHandles(AnchorRing.BoundingBox(panel.Shape.Anchors), p, tol, includeMidpoints: false);
        foreach (var (point, edges) in PanelShapeHits.CornerHandles(_viewModel!.Working.Panels.Values, panel))
        {
            if (Math.Abs(point.X - p.X) <= tol && Math.Abs(point.Y - p.Y) <= tol)
                return edges;
        }
        return RectEdges.None;
    }

    /// <summary>The panel whose border a double-click at <paramref name="p"/> is on - the selected one if it's there, else the nearest - to edit its outline.</summary>
    private PanelId? BorderPanelAt(Point2D p)
    {
        var vm = _viewModel!;
        var band = EdgeBandPx / _zoom;
        if (vm.SelectedPanel is { } selected && PanelShapeHits.DistanceToBorder(selected, p) <= band)
            return selected.Id;
        PanelId? nearest = null;
        var nearestDistance = band;
        foreach (var panel in vm.Working.Panels.Values)
        {
            var distance = PanelShapeHits.DistanceToBorder(panel, p);
            if (distance <= nearestDistance)
                (nearest, nearestDistance) = (panel.Id, distance);
        }
        return nearest;
    }

    private void StartSlantDrag(Hit hit)
    {
        _dragSlant = hit.Slant;
        _dragSlantGrip = hit.Grip;
        _viewModel!.BeginDragSlant(hit.Slant!);
    }

    private void DragSlant(double dx, double dy, double snap)
    {
        if (_dragSlant is { } slant)
            _viewModel!.UpdateDragSlant(slant, _dragSlantGrip, slant.Orientation == BoundaryOrientation.Vertical ? dx : dy, snap);
    }

    /// <summary>The panel menu's layout items: the two straight splits, the two slanted ones, Shape (the gallery) and Edit outline - each greyed out where it doesn't apply to this panel.</summary>
    private static List<Control> PanelShapeMenuItems(PageEditorViewModel vm, PanelId panelId)
    {
        var columns = Item(T("Split side by side"), () => vm.SplitPanel(panelId, BoundaryOrientation.Vertical, 0.5));
        var rows = Item(T("Split top and bottom"), () => vm.SplitPanel(panelId, BoundaryOrientation.Horizontal, 0.5));
        columns.IsEnabled = rows.IsEnabled = vm.CanSplitSelectedPanel;
        var slantedColumns = Item(T("Split side by side, slanted"), () => vm.SplitPanelSlanted(panelId, BoundaryOrientation.Vertical));
        var slantedRows = Item(T("Split top and bottom, slanted"), () => vm.SplitPanelSlanted(panelId, BoundaryOrientation.Horizontal));
        slantedColumns.IsEnabled = slantedRows.IsEnabled = vm.SplitSlantedColumnsCommand.CanExecute(null);

        var shape = new MenuItem
        {
            Header = T("Shape"),
            IsEnabled = vm.CanSetPanelShape,
            ItemsSource = vm.PanelShapeChoices.Select(choice =>
            {
                var item = Item(choice.Name, () => vm.SetPanelShape(panelId, choice.Kind));
                item.ToggleType = MenuItemToggleType.Radio;
                item.IsChecked = choice.IsCurrent;
                return item;
            }).ToList()
        };
        var outline = vm.IsEditingOutline
            ? Item(T("Done editing the outline"), () => vm.IsEditingOutline = false, "Esc")
            : Item(T("Edit outline"), () => vm.IsEditingOutline = true);
        outline.IsEnabled = vm.CanEditOutline;
        return [columns, rows, slantedColumns, slantedRows, new Separator(), shape, outline];
    }
}

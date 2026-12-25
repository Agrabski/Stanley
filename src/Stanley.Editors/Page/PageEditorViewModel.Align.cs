using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// Align, distribute and smart guides (docs/align-and-guides.md). Arrange › Align lines up
/// whatever is selected - bubbles, characters, drawings, a mix - with each other, or one thing
/// alone with its panel; Distribute spaces three or more out evenly. While something is dragged
/// it comes into line with the other things in its panel and with the panel itself, the line it
/// came onto drawn while the drag lasts (<see cref="ActiveAlignGuides"/>). The geometry is
/// <see cref="Alignment"/> and <see cref="SmartGuides"/>; this is which boxes go in and how each
/// kind of thing is moved by what comes out.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>What's lined up as one: a thing on its own, or things tied into a group (which keep their places within it).</summary>
    private sealed record AlignUnit(IReadOnlyList<SelectedItem> Items, Rect2D Box);

    // The selection's boxes, kept for as long as nothing they come from changes: eight buttons ask whether they can do anything.
    private PageDocument? _alignUnitsDocument;
    private object? _alignUnitsCharacters;
    private SelectedItem[] _alignUnitsSelection = [];
    private PanelId? _alignUnitsPanel;
    private List<AlignUnit> _alignUnits = [];

    // The boxes a drag can come into line with, kept for the drag.
    private PageDocument? _guideTargetsDocument;
    private PanelId? _guideTargetsPanel;
    private SelectedItem[] _guideTargetsSelection = [];
    private List<Rect2D> _guideTargets = [];

    private void InitializeAlignCommands()
    {
        IRelayCommand Align(AlignTo to) => new RelayCommand(() => ApplyArrangement(AlignOffsets(to)), () => AlignOffsets(to).IsValid);
        IRelayCommand Distribute(bool horizontally) => new RelayCommand(() => ApplyArrangement(DistributeOffsets(horizontally)), () => DistributeOffsets(horizontally).IsValid);

        AlignLeftCommand = Align(AlignTo.Left);
        AlignCentreCommand = Align(AlignTo.Centre);
        AlignRightCommand = Align(AlignTo.Right);
        AlignTopCommand = Align(AlignTo.Top);
        AlignMiddleCommand = Align(AlignTo.Middle);
        AlignBottomCommand = Align(AlignTo.Bottom);
        DistributeHorizontallyCommand = Distribute(horizontally: true);
        DistributeVerticallyCommand = Distribute(horizontally: false);
    }

    /// <summary>Arrange › Align: left edges in line - or, one thing alone, against its panel's left edge.</summary>
    public IRelayCommand AlignLeftCommand { get; private set; } = null!;

    /// <summary>Arrange › Align: middles on one upright line - or, one thing alone, in the middle of its panel, left to right.</summary>
    public IRelayCommand AlignCentreCommand { get; private set; } = null!;

    public IRelayCommand AlignRightCommand { get; private set; } = null!;
    public IRelayCommand AlignTopCommand { get; private set; } = null!;

    /// <summary>Arrange › Align: middles on one level line - or, one thing alone, in the middle of its panel, top to bottom.</summary>
    public IRelayCommand AlignMiddleCommand { get; private set; } = null!;

    public IRelayCommand AlignBottomCommand { get; private set; } = null!;

    /// <summary>Arrange › Distribute: three or more things, the same gap between each and the next, left to right.</summary>
    public IRelayCommand DistributeHorizontallyCommand { get; private set; } = null!;

    public IRelayCommand DistributeVerticallyCommand { get; private set; } = null!;

    /// <summary>Something that can be lined up is selected - a bubble, character or drawing, or several: the Align buttons show.</summary>
    public bool CanAlign => SelectionCount > 0;

    /// <summary>Three or more things (a group counting as one) are selected: the Distribute buttons show.</summary>
    public bool CanDistribute => SelectionCount > 2 && SelectedAlignUnits().Count > 2;

    /// <summary>The Align or Distribute command a keyboard shortcut (<see cref="KeyboardShortcuts"/>) is for; null for any other shortcut.</summary>
    public IRelayCommand? ArrangeCommandFor(string shortcutId) => shortcutId switch
    {
        "AlignLeft" => AlignLeftCommand,
        "AlignCentre" => AlignCentreCommand,
        "AlignRight" => AlignRightCommand,
        "AlignTop" => AlignTopCommand,
        "AlignMiddle" => AlignMiddleCommand,
        "AlignBottom" => AlignBottomCommand,
        "DistributeHorizontally" => DistributeHorizontallyCommand,
        "DistributeVertically" => DistributeVerticallyCommand,
        _ => null
    };

    /// <summary>The lines the thing being dragged has come into line with, for the canvas to draw. Empty outside such a drag.</summary>
    public IReadOnlyList<GuideLine> ActiveAlignGuides
    {
        get;
        private set
        {
            if (field.Count == 0 && value.Count == 0)
                return;
            SetProperty(ref field, value);
        }
    } =
        [];

    // ---------------------------------------------------------------- align and distribute

    /// <summary>A bubble's, character's or element's box as it's seen on the page - a turned one's is the upright box around it. A bubble's is its balloon, without the tails.</summary>
    private Rect2D ItemBox(Panel panel, SelectedItem item) => item.Kind switch
    {
        SelectionKind.Bubble => AnchorRing.BoundingBox(panel.Bubbles[item.Index].Shape.Anchors),
        SelectionKind.Character => CharacterFrame(panel.CharacterInstances[item.Index]).Bounds,
        _ => PanelElements.VisualBounds(panel.Elements[item.Index])
    };

    /// <summary>The selection as the units Align moves: each thing by itself, things tied into a group as one.</summary>
    private List<AlignUnit> SelectedAlignUnits()
    {
        if (SelectedPanel is not { } panel)
            return [];
        var selection = AllSelected().ToArray();
        if (ReferenceEquals(_alignUnitsDocument, Working) && ReferenceEquals(_alignUnitsCharacters, CharacterSnapshot)
            && Equals(_alignUnitsPanel, _selectedPanelId) && _alignUnitsSelection.AsSpan().SequenceEqual(selection))
            return _alignUnits;

        var units = new List<AlignUnit>();
        var grouped = new Dictionary<GroupLinkId, List<SelectedItem>>();
        foreach (var item in SelectedItemsInPanel(panel))
        {
            if (LinkOf(panel, item) is not { } link)
                units.Add(new AlignUnit([item], ItemBox(panel, item)));
            else if (grouped.TryGetValue(link, out var members))
                members.Add(item);
            else
            {
                grouped[link] = members = [item];
                units.Add(new AlignUnit(members, default)); // its box once every member is in
            }
        }
        for (var i = 0; i < units.Count; i++)
        {
            if (units[i].Items.Count > 1)
                units[i] = units[i] with { Box = Rect2D.Union(units[i].Items.Select(item => ItemBox(panel, item))) };
        }

        (_alignUnitsDocument, _alignUnitsCharacters, _alignUnitsPanel, _alignUnitsSelection, _alignUnits) = (Working, CharacterSnapshot, _selectedPanelId, selection, units);
        return units;
    }

    private EditResult<IReadOnlyList<Point2D>> AlignOffsets(AlignTo to) =>
        SelectedPanel is { } panel
            ? Alignment.Align(SelectedAlignUnits().Select(unit => unit.Box).ToList(), to, Bounds(panel))
            : EditResult<IReadOnlyList<Point2D>>.Failure(T("Select something to line up."));

    private EditResult<IReadOnlyList<Point2D>> DistributeOffsets(bool horizontally) =>
        Alignment.Distribute(SelectedAlignUnits().Select(unit => unit.Box).ToList(), horizontally);

    /// <summary>Moves each selected unit by its offset - one undo step.</summary>
    private void ApplyArrangement(EditResult<IReadOnlyList<Point2D>> offsets)
    {
        if (!offsets.IsValid || _selectedPanelId is not { } panelId)
            return;
        var units = SelectedAlignUnits();
        var moves = new Dictionary<SelectedItem, Point2D>();
        for (var i = 0; i < units.Count && i < offsets.Value.Count; i++)
        {
            foreach (var item in units[i].Items)
                moves[item] = offsets.Value[i];
        }
        // Several things keep their bubbles' tails with them, as dragging them together does; a bubble
        // moved alone keeps pointing at its speaker, as dragging it alone does.
        Apply(MoveEach(Working, panelId, moves, withTails: moves.Count > 1));
    }

    /// <summary>Moves bubbles, characters and elements each by its own offset, each kept inside or reachable as its own move would (<see cref="MoveSelectedItems"/>, with an offset apiece).</summary>
    private EditResult<PageDocument> MoveEach(PageDocument document, PanelId panelId, IReadOnlyDictionary<SelectedItem, Point2D> moves, bool withTails) =>
        EditPanel(document, panelId, panel =>
        {
            var bounds = Bounds(panel);
            var bubbles = panel.Bubbles.ToList();
            var characters = panel.CharacterInstances.ToList();
            var elements = panel.Elements.ToList();
            foreach (var (item, by) in moves)
            {
                if (!IsValidIndex(panel, item) || by == default)
                    continue;
                switch (item.Kind)
                {
                    case SelectionKind.Bubble:
                        bubbles[item.Index] = BubbleEditing.KeepInside(BubbleEditing.Move(bubbles[item.Index], by.X, by.Y, withTails).Value, bounds);
                        break;
                    case SelectionKind.Character:
                        var moved = CharacterPlacementEditing.Move(characters[item.Index], by.X, by.Y);
                        characters[item.Index] = CharacterPlacementEditing.KeepReachable(moved, InstanceExtent(moved), bounds);
                        break;
                    case SelectionKind.Element:
                        elements[item.Index] = ElementEditing.KeepReachable(ElementEditing.Move(elements[item.Index], by.X, by.Y), bounds);
                        break;
                }
            }
            return EditResult<Panel>.Success(panel with { Bubbles = bubbles, CharacterInstances = characters, Elements = elements });
        });

    private void RaiseAlignChanged()
    {
        if (AlignLeftCommand is null) // the constructor is still setting up
            return;
        OnPropertyChanged(nameof(CanAlign));
        OnPropertyChanged(nameof(CanDistribute));
        AlignLeftCommand.NotifyCanExecuteChanged();
        AlignCentreCommand.NotifyCanExecuteChanged();
        AlignRightCommand.NotifyCanExecuteChanged();
        AlignTopCommand.NotifyCanExecuteChanged();
        AlignMiddleCommand.NotifyCanExecuteChanged();
        AlignBottomCommand.NotifyCanExecuteChanged();
        DistributeHorizontallyCommand.NotifyCanExecuteChanged();
        DistributeVerticallyCommand.NotifyCanExecuteChanged();
    }

    // ---------------------------------------------------------------- smart guides

    /// <summary>
    /// A drag of the selection by (<paramref name="dx"/>, <paramref name="dy"/>) from where it
    /// began, pulled into line with the other things in the panel and with the panel when an edge
    /// or the middle comes within <paramref name="tolerance"/> (page units; 0 - Alt held - or
    /// View › Snap off leaves the drag as it is). Returns the drag to use and shows the lines it
    /// came onto until the drag ends. <paramref name="snapY"/> false leaves up-and-down alone: a
    /// character's feet already found a floor line.
    /// </summary>
    public (double Dx, double Dy) SnapToGuides(PanelId panelId, double dx, double dy, double tolerance, bool snapY = true) =>
        SnapToGuides(panelId, Equals(panelId, _selectedPanelId) ? AllSelected() : [], dx, dy, tolerance, snapY);

    /// <summary>The same for one character, selected or not: <see cref="UpdateMoveCharacter"/> is told which it drags.</summary>
    private (double Dx, double Dy) SnapCharacterToGuides(PanelId panelId, int index, double dx, double dy, double tolerance, bool snapY) =>
        SnapToGuides(panelId, [new SelectedItem(SelectionKind.Character, index)], dx, dy, tolerance, snapY);

    private (double Dx, double Dy) SnapToGuides(PanelId panelId, IEnumerable<SelectedItem> draggedItems, double dx, double dy, double tolerance, bool snapY)
    {
        var from = MoveBase;
        if (!SnapEnabled || tolerance <= 0 || !from.Panels.TryGetValue(panelId, out var panel))
        {
            ActiveAlignGuides = [];
            return (dx, dy);
        }

        var selection = draggedItems.Where(item => IsValidIndex(panel, item)).ToArray();
        if (selection.Length == 0)
        {
            ActiveAlignGuides = [];
            return (dx, dy);
        }
        if (!ReferenceEquals(_guideTargetsDocument, from) || !Equals(_guideTargetsPanel, panelId) || !_guideTargetsSelection.AsSpan().SequenceEqual(selection))
        {
            var dragged = selection.ToHashSet();
            var targets = new List<Rect2D> { Bounds(panel) };
            targets.AddRange(ItemsOf(panel).Where(item => !dragged.Contains(item)).Select(item => ItemBox(panel, item)));
            (_guideTargetsDocument, _guideTargetsPanel, _guideTargetsSelection, _guideTargets) = (from, panelId, selection, targets);
        }

        var start = Rect2D.Union(selection.Select(item => ItemBox(panel, item)));
        var snap = SmartGuides.Snap(start with { X = start.X + dx, Y = start.Y + dy }, _guideTargets, tolerance, snapY: snapY);
        ActiveAlignGuides = snap.Guides;
        return (dx + snap.Dx, dy + snap.Dy);
    }

    /// <summary>Every bubble, character and element in <paramref name="panel"/>.</summary>
    private static IEnumerable<SelectedItem> ItemsOf(Panel panel) =>
        Enumerable.Range(0, panel.Bubbles.Count).Select(i => new SelectedItem(SelectionKind.Bubble, i))
            .Concat(Enumerable.Range(0, panel.CharacterInstances.Count).Select(i => new SelectedItem(SelectionKind.Character, i)))
            .Concat(Enumerable.Range(0, panel.Elements.Count).Select(i => new SelectedItem(SelectionKind.Element, i)));

    /// <summary>The drag is over: its guides go, and the boxes kept for it.</summary>
    private void ClearAlignGuides()
    {
        ActiveAlignGuides = [];
        _guideTargetsDocument = null;
        _guideTargets = [];
    }
}

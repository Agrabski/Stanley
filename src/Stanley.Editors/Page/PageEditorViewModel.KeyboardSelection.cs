using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors;

/// <summary>
/// Choosing what's selected without a pointer (docs/accessibility.md §3): Tab on the page goes
/// to the next thing, Shift+Tab to the one before - each panel in reading order, then what's in
/// it from the front to the back, the order the Layers pane lists them in.
/// </summary>
public sealed partial class PageEditorViewModel
{
    /// <summary>One stop on the way round the page: a panel itself, or a bubble, character or drawing in it.</summary>
    public readonly record struct SelectionStop(PanelId Panel, StackItem? Item);

    /// <summary>Everything on the page that can be selected, in the order Tab visits it.</summary>
    public List<SelectionStop> SelectionStops()
    {
        var stops = new List<SelectionStop>();
        foreach (var id in Working.PanelOrder)
        {
            if (!Working.Panels.TryGetValue(id, out var panel))
                continue;
            stops.Add(new SelectionStop(id, null));
            var order = PanelStack.Order(panel);
            for (var i = order.Count - 1; i >= 0; i--)
                if (order[i].IsWhole)
                    stops.Add(new SelectionStop(id, order[i]));
        }
        return stops;
    }

    /// <summary>The stop the selection is on (its primary item, if several are selected); null with nothing selected.</summary>
    public SelectionStop? CurrentSelectionStop =>
        _selectedPanelId is not { } panel ? null
        : HasSelectedBubble ? new SelectionStop(panel, new StackItem(StackKind.Bubble, _selectedBubbleIndex))
        : HasSelectedCharacter ? new SelectionStop(panel, new StackItem(StackKind.Character, _selectedCharacterIndex))
        : HasSelectedElement ? new SelectionStop(panel, new StackItem(StackKind.Element, _selectedElementIndex))
        : new SelectionStop(panel, null);

    /// <summary>
    /// Selects the next thing on the page (or the one before): from nothing, the first panel (or
    /// the last thing); past the end, round to the start. Things selected together - a group -
    /// are one stop. False if the page has nothing to select.
    /// </summary>
    public bool SelectNext(bool forward)
    {
        var stops = SelectionStops();
        if (stops.Count == 0)
            return false;
        var step = forward ? 1 : -1;
        var at = CurrentSelectionStop is { } current ? stops.IndexOf(current) : -1;
        var next = at < 0 ? (forward ? 0 : stops.Count - 1) : Wrap(at + step);
        // What's selected along with the current thing isn't somewhere new to go.
        for (var tries = 0; tries < stops.Count && at >= 0 && IsAlreadySelected(stops[next]); tries++)
            next = Wrap(next + step);
        Go(stops[next]);
        return true;

        int Wrap(int index) => (index % stops.Count + stops.Count) % stops.Count;
    }

    private bool IsAlreadySelected(SelectionStop stop) => stop.Item is { } item && item.Kind switch
    {
        StackKind.Bubble => IsPartOfSelection(stop.Panel, bubbleIndex: item.Index),
        StackKind.Character => IsPartOfSelection(stop.Panel, characterIndex: item.Index),
        _ => IsPartOfSelection(stop.Panel, elementIndex: item.Index)
    };

    /// <summary>What the status bar says in place of its usual hint just now (<see cref="ShowNotice"/>), if anything - a screen reader is told it too.</summary>
    public string? Notice => _notice;

    private void Go(SelectionStop stop)
    {
        switch (stop.Item)
        {
            case { Kind: StackKind.Bubble } bubble:
                Select(stop.Panel, bubbleIndex: bubble.Index);
                break;
            case { Kind: StackKind.Character } character:
                SelectCharacter(stop.Panel, character.Index);
                break;
            case { } element:
                SelectElement(stop.Panel, element.Index);
                break;
            default:
                Select(stop.Panel);
                break;
        }
    }
}

using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Going round the things on a page with Tab, and what a screen reader is told is selected (docs/accessibility.md §3, §4).</summary>
public class KeyboardSelectionTests
{
    private static (PageEditorViewModel ViewModel, PanelId First, PanelId Second) NewEditor()
    {
        var first = PanelId.New();
        var second = PanelId.New();
        var panels = new Dictionary<PanelId, Panel>
        {
            [first] = new(first, PanelShapes.Rectangle(new Rect2D(10, 10, 90, 190)), Background: null, CharacterInstances: [], Bubbles: []),
            [second] = new(second, PanelShapes.Rectangle(new Rect2D(110, 10, 90, 190)), Background: null, CharacterInstances: [], Bubbles: [])
        };
        return (new PageEditorViewModel(new EditorHistory(), new Rect2D(0, 0, 210, 297), new PageDocument([first, second], panels)), first, second);
    }

    private static void AddBubble(PageEditorViewModel vm, PanelId panel, string text)
    {
        vm.Select(panel);
        vm.AddBubbleToSelectedPanel();
        vm.SetBubbleText(panel, vm.SelectedBubbleIndex, text, null);
    }

    [Fact]
    public void Tab_visits_each_panel_then_what_is_in_it_from_the_front_and_goes_round()
    {
        var (vm, first, second) = NewEditor();
        AddBubble(vm, first, "Hello there");
        AddBubble(vm, first, "General");
        vm.ClearSelection();

        var stops = vm.SelectionStops();
        Assert.Equal(4, stops.Count);
        Assert.Equal(new PageEditorViewModel.SelectionStop(first, null), stops[0]);
        // The front of the stack first, as the Layers pane lists it.
        Assert.Equal(PanelStack.Order(vm.Working.Panels[first])[^1], stops[1].Item);
        Assert.Equal(new PageEditorViewModel.SelectionStop(second, null), stops[3]);

        var visited = new List<PageEditorViewModel.SelectionStop?>();
        for (var i = 0; i < 5; i++)
        {
            Assert.True(vm.SelectNext(forward: true));
            visited.Add(vm.CurrentSelectionStop);
        }
        Assert.Equal([stops[0], stops[1], stops[2], stops[3], stops[0]], visited);

        // And backwards, round the other way.
        Assert.True(vm.SelectNext(forward: false));
        Assert.Equal(stops[3], vm.CurrentSelectionStop);
    }

    [Fact]
    public void Shift_Tab_from_nothing_starts_at_the_end_and_an_empty_page_has_nowhere_to_go()
    {
        var (vm, _, second) = NewEditor();
        Assert.True(vm.SelectNext(forward: false));
        Assert.Equal(second, vm.SelectedPanelId);

        var empty = new PageEditorViewModel(new EditorHistory(), new Rect2D(0, 0, 210, 297), new PageDocument([], new Dictionary<PanelId, Panel>()));
        Assert.False(empty.SelectNext(forward: true));
    }

    [Fact]
    public void Things_grouped_together_are_one_stop()
    {
        var (vm, first, _) = NewEditor();
        AddBubble(vm, first, "One");
        var one = vm.SelectedBubbleIndex;
        AddBubble(vm, first, "Two");
        vm.ToggleSelect(first, bubbleIndex: one);
        Assert.True(vm.GroupSelectionCommand.CanExecute(null));
        vm.GroupSelectionCommand.Execute(null);

        vm.Select(first);
        Assert.True(vm.SelectNext(forward: true));
        Assert.Equal(2, vm.SelectionCount);
        // The next Tab leaves the group rather than landing on its other half.
        Assert.True(vm.SelectNext(forward: true));
        Assert.NotEqual(first, vm.SelectedPanelId);
    }

    [Fact]
    public void The_selection_is_said_in_the_layers_panes_words()
    {
        var (vm, first, second) = NewEditor();
        Assert.Equal("Page 1, nothing selected, 2 panels", SelectionSpeech.Describe(vm));

        vm.Select(second);
        Assert.Equal("Page 1, Panel 2 of 2, empty", SelectionSpeech.Describe(vm));

        AddBubble(vm, first, "Hello there");
        Assert.Equal("Page 1, Panel 1: Speech bubble “Hello there”, 1 of 1 thing", SelectionSpeech.Describe(vm));

        AddBubble(vm, first, "General");
        var general = vm.SelectedBubbleIndex;
        Assert.Equal("Page 1, Panel 1: Speech bubble “General”, 1 of 2 things", SelectionSpeech.Describe(vm));
        vm.Select(first);
        Assert.Equal("Page 1, Panel 1 of 2, 2 things", SelectionSpeech.Describe(vm));

        vm.Select(first, bubbleIndex: general == 0 ? 1 : 0);
        vm.ToggleSelect(first, bubbleIndex: general);
        Assert.Equal("Page 1, Panel 1: 2 things selected", SelectionSpeech.Describe(vm));

        vm.TabName = "The chase";
        vm.ClearSelection();
        Assert.StartsWith("The chase, nothing selected", SelectionSpeech.Describe(vm));
    }

    [Theory]
    [InlineData("Cut - take what's selected off the page, to paste somewhere else", "Cut")]
    [InlineData("Select   V", "Select")]
    [InlineData("Bottom: None", "Bottom")]
    [InlineData("The character's name (Enter to apply)", "The character's name")]
    [InlineData("Save", "Save")]
    [InlineData("More Colors…", "More Colors")]
    [InlineData("Snap panel edges. And more.", "Snap panel edges")]
    [InlineData("First line\nsecond line", "First line")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void A_tooltips_opening_is_the_controls_name(string? tip, string? name) => Assert.Equal(name, AccessibleNames.Head(tip));
}

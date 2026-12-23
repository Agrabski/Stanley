using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>The newer bubble styles, a bubble's fill, joined bubbles and bent text, through the page editor's view model (docs/bubble-styles.md).</summary>
public class BubbleStylesTests
{
    private static (EditorHistory History, PageEditorViewModel ViewModel, PanelId PanelId) NewEditor()
    {
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(new Rect2D(10, 10, 190, 190)), Background: null, CharacterInstances: [], Bubbles: []);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        var history = new EditorHistory();
        var vm = new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), document) { Clipboard = new PageClipboard() };
        return (history, vm, panelId);
    }

    private static IReadOnlyList<Bubble> Bubbles(PageEditorViewModel vm, PanelId panelId) => vm.Working.Panels[panelId].Bubbles;

    private static Rect2D Box(Bubble bubble) => AnchorRing.BoundingBox(bubble.Shape.Anchors);

    // ---------------------------------------------------------------- styles

    [Fact]
    public void A_caption_box_goes_in_the_panels_corner_small_and_without_a_tail()
    {
        var (_, vm, panelId) = NewEditor();

        vm.InsertBubbleCommand.Execute(BubbleStylePreset.Caption);

        var caption = Assert.Single(Bubbles(vm, panelId));
        Assert.Equal(BubbleStylePreset.Caption, caption.Style);
        Assert.Empty(caption.Tails);
        Assert.Null(caption.Fill); // pale yellow is the style's own: nothing to write
        var box = Box(caption);
        Assert.InRange(box.Left, 10, 14);
        Assert.InRange(box.Top, 10, 14);
        Assert.True(box.Height < PageEditorViewModel.DefaultBubbleHeightMm);
        Assert.True(vm.IsCaptionStyle);
        Assert.Equal("Caption", vm.CurrentBubbleStyleName);
        Assert.Equal(BubbleStylePresets.CaptionYellow, vm.CurrentBubbleFill);
    }

    [Fact]
    public void A_caption_box_can_still_be_given_a_tail_and_grows_to_fit_its_words()
    {
        var (_, vm, panelId) = NewEditor();
        vm.InsertBubbleCommand.Execute(BubbleStylePreset.Caption);
        var before = Box(Bubbles(vm, panelId)[0]);

        vm.AddTailCommand.Execute(null);
        vm.SetBubbleText(panelId, 0, "Meanwhile, on the far side of the city, nobody had noticed a thing was wrong at all.");

        var caption = Bubbles(vm, panelId)[0];
        Assert.Equal(TailKind.SmoothTriangle, Assert.Single(caption.Tails).Kind);
        Assert.True(Box(caption).Width > before.Width && Box(caption).Height > before.Height);
    }

    [Theory]
    [InlineData(BubbleStylePreset.Radio, TailKind.Lightning)]
    [InlineData(BubbleStylePreset.Burst, TailKind.SmoothTriangle)]
    [InlineData(BubbleStylePreset.Wobbly, TailKind.SmoothTriangle)]
    public void The_other_new_styles_come_with_their_tail_like_any_bubble(BubbleStylePreset style, TailKind kind)
    {
        var (_, vm, panelId) = NewEditor();

        vm.InsertBubbleCommand.Execute(style);

        var bubble = Assert.Single(Bubbles(vm, panelId));
        Assert.Equal(style, bubble.Style);
        Assert.Equal(kind, Assert.Single(bubble.Tails).Kind);
    }

    [Fact]
    public void The_style_flags_follow_the_selected_bubble_and_restyle_it()
    {
        var (history, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(80, 60));
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.IsRadioStyle = true;

        Assert.Equal(BubbleStylePreset.Radio, Bubbles(vm, panelId)[0].Style);
        Assert.Equal(TailKind.Lightning, Bubbles(vm, panelId)[0].Tails[0].Kind);
        Assert.True(vm.IsRadioStyle);
        Assert.False(vm.IsSpeechStyle);
        Assert.Contains(nameof(PageEditorViewModel.IsRadioStyle), raised);
        Assert.Contains(nameof(PageEditorViewModel.CurrentBubbleStyleName), raised);

        vm.IsWobblyStyle = true;
        Assert.True(vm.IsWobblyStyle && !vm.IsRadioStyle && !vm.IsBurstStyle && !vm.IsCaptionStyle);
        history.Undo();
        Assert.True(vm.IsRadioStyle);
    }

    [Fact]
    public void Every_style_is_offered_with_a_tooltip_and_an_icon()
    {
        var (_, vm, _) = NewEditor();

        Assert.Equal(BubbleStylePresets.All, vm.BubbleStyleChoices.Select(c => c.Style));
        Assert.All(vm.BubbleStyleChoices, c => Assert.False(string.IsNullOrWhiteSpace(c.Description) || string.IsNullOrWhiteSpace(c.Icon)));
        Assert.Equal(vm.BubbleStyleChoices.Count, vm.BubbleStyleChoices.Select(c => c.Icon).Distinct().Count());
    }

    // ---------------------------------------------------------------- fill

    [Fact]
    public void Fill_colours_the_selected_bubble_and_Automatic_goes_back_to_its_styles_own()
    {
        var (history, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(80, 60));
        var pink = ColorValue.FromHex("#ffccdd");

        vm.SetBubbleFillCommand.Execute(new PaletteColor("Pink", pink));
        Assert.Equal(pink, Bubbles(vm, panelId)[0].Fill);
        Assert.Equal(pink, vm.CurrentBubbleFill);

        vm.SetBubbleFillCommand.Execute(new PaletteColor("Automatic", null));
        Assert.Null(Bubbles(vm, panelId)[0].Fill);
        Assert.Equal(BubbleStylePresets.White, vm.CurrentBubbleFill);

        // The style's own colour is the same as none: nothing is written.
        vm.SetBubbleFillCommand.Execute(new PaletteColor("White", BubbleStylePresets.White));
        Assert.Null(Bubbles(vm, panelId)[0].Fill);

        history.Undo();
        history.Undo();
        Assert.Equal(pink, Bubbles(vm, panelId)[0].Fill);
    }

    [Fact]
    public void Fill_needs_a_bubble()
    {
        var (_, vm, _) = NewEditor();

        Assert.False(vm.SetBubbleFillCommand.CanExecute(new PaletteColor("Pink", ColorValue.FromHex("#ffccdd"))));
        Assert.Null(vm.CurrentBubbleFill);
    }

    // ---------------------------------------------------------------- joined bubbles

    [Fact]
    public void Join_with_one_bubble_selected_adds_a_second_already_joined_to_it()
    {
        var (history, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(80, 60));
        vm.SetBubbleStyle(panelId, 0, BubbleStylePreset.Whisper);
        var edits = 0;
        vm.TextEditRequested += (_, _) => edits++;
        Assert.Equal("Add joined", vm.JoinBubblesLabel);
        Assert.False(vm.SeparateBubblesCommand.CanExecute(null));

        vm.JoinBubblesCommand.Execute(null);

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(2, bubbles.Count);
        Assert.Equal(bubbles[0].Id, bubbles[1].JoinedTo);
        Assert.Equal(BubbleStylePreset.Whisper, bubbles[1].Style);
        Assert.Empty(bubbles[1].Tails); // the speaker is pointed at already
        Assert.True(Box(bubbles[1]).MidY > Box(bubbles[0]).MidY);
        Assert.Equal(1, vm.SelectedBubbleIndex);
        Assert.Equal(1, edits); // ready to type
        Assert.True(vm.IsSelectionJoined);
        Assert.True(vm.IsBubbleJoined(panelId, 0));
        Assert.True(vm.SeparateBubblesCommand.CanExecute(null));

        history.Undo();
        Assert.Single(Bubbles(vm, panelId));
    }

    [Fact]
    public void Join_with_two_bubbles_selected_joins_those_and_Separate_parts_them_again()
    {
        var (history, vm, panelId) = NewEditor();
        var a = vm.CreateBubble(panelId, new Point2D(50, 40));
        var b = vm.CreateBubble(panelId, new Point2D(130, 120));
        vm.ToggleSelect(panelId, bubbleIndex: a);
        Assert.Equal("Join", vm.JoinBubblesLabel);
        var before = Bubbles(vm, panelId).Select(Box).ToList();

        vm.JoinBubblesCommand.Execute(null);

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(2, bubbles.Count); // nothing added
        Assert.Equal(bubbles[a].Id, bubbles[b].JoinedTo); // the lower one to the upper
        Assert.Equal(before, bubbles.Select(Box)); // and nobody moved
        Assert.True(vm.HasMultiSelection);
        Assert.True(vm.IsSelectionJoined);

        vm.SeparateBubblesCommand.Execute(null);
        Assert.All(Bubbles(vm, panelId), bubble => Assert.Null(bubble.JoinedTo));
        Assert.False(vm.IsSelectionJoined);

        history.Undo();
        Assert.NotNull(Bubbles(vm, panelId)[b].JoinedTo);
        history.Undo();
        Assert.All(Bubbles(vm, panelId), bubble => Assert.Null(bubble.JoinedTo));
    }

    [Fact]
    public void Join_is_offered_only_with_a_bubble_selected()
    {
        var (_, vm, panelId) = NewEditor();
        Assert.False(vm.JoinBubblesCommand.CanExecute(null));

        vm.CreateBubble(panelId, new Point2D(80, 60));
        Assert.True(vm.JoinBubblesCommand.CanExecute(null));

        vm.Select(panelId);
        Assert.False(vm.JoinBubblesCommand.CanExecute(null));
    }

    [Fact]
    public void Joined_bubbles_stay_joined_while_one_is_dragged_away()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);

        vm.BeginMoveBubble(panelId, 1);
        vm.UpdateMoveBubble(panelId, 1, 80, 90);
        vm.EndGesture(commit: true);

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(bubbles[0].Id, bubbles[1].JoinedTo);
        // The neck is worked out from where they are now.
        var neck = BubbleJoins.Neck(bubbles[1], bubbles[0]);
        Assert.Contains(neck, p => Math.Abs(p.X - Box(bubbles[1]).MidX) < 10 && Math.Abs(p.Y - Box(bubbles[1]).MidY) < 10);
    }

    [Fact]
    public void Deleting_one_of_a_joined_pair_leaves_the_other_whole_and_undo_rejoins_them()
    {
        var (history, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);
        vm.Select(panelId, 0);

        vm.DeleteSelection();

        var left = Assert.Single(Bubbles(vm, panelId));
        Assert.Null(left.JoinedTo);
        Assert.False(vm.IsBubbleJoined(panelId, 0));

        history.Undo();
        Assert.True(vm.IsBubbleJoined(panelId, 0));
        Assert.True(vm.IsBubbleJoined(panelId, 1));
    }

    [Fact]
    public void Deleting_the_middle_of_three_keeps_the_other_two_joined()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(50, 40));
        var second = vm.AddJoinedBubble(panelId, 0);
        vm.AddJoinedBubble(panelId, second);
        Assert.Equal([0, 1, 2], BubbleJoins.Group(Bubbles(vm, panelId), 0));

        vm.DeleteBubble(panelId, second);

        Assert.Equal([0, 1], BubbleJoins.Group(Bubbles(vm, panelId), 0));
    }

    [Fact]
    public void Deleting_a_joined_pair_together_in_a_multi_selection_removes_both()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(50, 40));
        vm.AddJoinedBubble(panelId, 0);
        var other = vm.CreateBubble(panelId, new Point2D(150, 160));
        vm.Select(panelId, 0);
        vm.ToggleSelect(panelId, bubbleIndex: 1);

        vm.DeleteSelection();

        Assert.Null(Assert.Single(Bubbles(vm, panelId)).JoinedTo);
        Assert.True(other >= 0);
    }

    [Fact]
    public void Copying_one_of_a_pair_pastes_a_bubble_on_its_own()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);

        Assert.True(vm.Copy());
        Assert.True(vm.Paste());

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(3, bubbles.Count);
        Assert.Null(bubbles[2].JoinedTo);
        Assert.Equal([0, 1], BubbleJoins.Group(bubbles, 0));
    }

    [Fact]
    public void Copying_or_duplicating_a_pair_makes_a_second_pair_joined_to_each_other()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);
        vm.Select(panelId, 0);
        vm.ToggleSelect(panelId, bubbleIndex: 1);

        Assert.True(vm.Copy());
        Assert.True(vm.Paste());

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(4, bubbles.Count);
        Assert.Equal([0, 1], BubbleJoins.Group(bubbles, 0));
        Assert.Equal([2, 3], BubbleJoins.Group(bubbles, 2));

        vm.Select(panelId, 0);
        vm.ToggleSelect(panelId, bubbleIndex: 1);
        Assert.True(vm.Duplicate());
        bubbles = Bubbles(vm, panelId);
        Assert.Equal(6, bubbles.Count);
        Assert.Equal([0, 1], BubbleJoins.Group(bubbles, 0));
        Assert.Equal([4, 5], BubbleJoins.Group(bubbles, 4));
    }

    [Fact]
    public void Alt_dragging_one_of_a_pair_pulls_off_a_bubble_on_its_own()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);

        var copy = vm.BeginDuplicateBubble(panelId, 1);
        vm.UpdateMoveBubble(panelId, copy, 40, 40);
        vm.EndGesture(commit: true);

        var bubbles = Bubbles(vm, panelId);
        Assert.Equal(3, bubbles.Count);
        Assert.Null(bubbles[copy].JoinedTo);
        Assert.Equal([0, 1], BubbleJoins.Group(bubbles, 0));
    }

    [Fact]
    public void Dragging_a_joined_pair_together_moves_both_and_keeps_them_joined()
    {
        var (_, vm, panelId) = NewEditor();
        vm.CreateBubble(panelId, new Point2D(60, 50));
        vm.AddJoinedBubble(panelId, 0);
        vm.Select(panelId, 0);
        vm.ToggleSelect(panelId, bubbleIndex: 1);
        var before = Bubbles(vm, panelId).Select(Box).ToList();

        vm.BeginMoveSelection(panelId);
        vm.UpdateMoveSelection(panelId, 20, 30);
        vm.EndGesture(commit: true);

        var after = Bubbles(vm, panelId);
        Assert.Equal(before[0].Left + 20, Box(after[0]).Left, 6);
        Assert.Equal(before[1].Top + 30, Box(after[1]).Top, 6);
        Assert.Equal(after[0].Id, after[1].JoinedTo);
    }

    // ---------------------------------------------------------------- bent text

    [Fact]
    public void Inserting_a_Boom_puts_arched_outlined_lettering_in_the_middle_of_the_panel()
    {
        var (_, vm, panelId) = NewEditor();

        var index = vm.InsertText(TextStylePreset.Boom);

        var text = Assert.IsType<TextElement>(vm.Working.Panels[panelId].Elements[index]);
        Assert.True(text.Style.Bend > 0);
        Assert.NotNull(text.Style.Outline);
        Assert.Equal("Boom", vm.TextPresetName);
        Assert.Equal(Math.Round(text.Style.Bend / TextStyle.MaxBend * 100), vm.TextBend);
        Assert.InRange(text.Bounds.MidY, 80, 130);
    }

    [Fact]
    public void The_bend_slider_arches_the_selected_text_and_a_drag_of_it_is_one_undo_step()
    {
        var (history, vm, panelId) = NewEditor();
        var index = vm.InsertText(TextStylePreset.SoundEffect);
        vm.SetElementText(panelId, index, "WHAM");
        TextElement Text() => (TextElement)vm.Working.Panels[panelId].Elements[index];
        Assert.Equal(0, vm.TextBend);
        var raised = new List<string?>();
        vm.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        vm.BeginSliderDrag();
        vm.TextBend = 20;
        vm.TextBend = 60;
        vm.EndSliderDrag();

        Assert.Equal(0.3, Text().Style.Bend, 6);
        Assert.Equal(60, vm.TextBend);
        Assert.Contains(nameof(PageEditorViewModel.TextBend), raised);
        Assert.Equal("Custom", vm.TextPresetName);

        history.Undo();
        Assert.Equal(0, Text().Style.Bend);

        vm.TextBend = 500; // out of range: as far as it goes
        Assert.Equal(TextStyle.MaxBend, Text().Style.Bend);
        vm.TextBend = 0;
        Assert.Equal(0, Text().Style.Bend);
    }

    [Fact]
    public void Dragging_the_dot_on_a_text_bends_it_and_a_boxed_caption_has_no_dot()
    {
        var (history, vm, panelId) = NewEditor();
        var index = vm.InsertText(TextStylePreset.SoundEffect);
        Assert.Null(vm.TextBendHandle); // nothing typed yet: nothing to bend
        vm.SetElementText(panelId, index, "WHAM");
        vm.SelectElement(panelId, index);
        TextElement Text() => (TextElement)vm.Working.Panels[panelId].Elements[index];
        var dot = Assert.NotNull(vm.TextBendHandle);
        Assert.Equal(Text().Bounds.MidY, dot.Y, 6);

        vm.BeginBendText(panelId, index);
        vm.UpdateBendText(panelId, index, new Point2D(dot.X, dot.Y - 5));
        vm.UpdateBendText(panelId, index, new Point2D(dot.X, dot.Y - 10));
        vm.EndGesture(commit: true);

        Assert.Equal(10 / Text().Bounds.Width, Text().Style.Bend, 3);
        Assert.Equal(dot.Y - 10, vm.TextBendHandle!.Value.Y, 2);
        history.Undo();
        Assert.Equal(0, Text().Style.Bend);

        vm.ApplyTextPresetCommand.Execute(TextStylePreset.Caption);
        Assert.Null(vm.TextBendHandle);
    }
}

using CommunityToolkit.Mvvm.Input;
using Stanley.Editing;
using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>One bubble style in a gallery: its name, what it's for (the tooltip) and its icon's resource key.</summary>
public sealed record BubbleStyleChoice(BubbleStylePreset Style)
{
    public string Name => T(BubbleStylePresets.Name(Style));
    public string Description => T(BubbleStylePresets.Description(Style));
    public string Icon => LayerLabels.BubbleIcon(Style);
}

/// <summary>
/// The bubble styles past the first four (radio, caption box, burst, wobbly), a bubble's own
/// fill, joined bubbles, and a free text's bend - docs/bubble-styles.md. The first four
/// styles' flags are in the main file, where they always were.
/// </summary>
public sealed partial class PageEditorViewModel
{
    private void InitializeBubbleStyles()
    {
        JoinBubblesCommand = new RelayCommand(JoinBubbles, () => SelectedBubbleIndices().Count > 0);
        SeparateBubblesCommand = new RelayCommand(SeparateBubbles, () => IsSelectionJoined);
        SetBubbleFillCommand = new RelayCommand<PaletteColor>(c =>
        {
            if (c != null && _selectedPanelId is { } panelId && HasSelectedBubble)
                SetBubbleFill(panelId, _selectedBubbleIndex, c.Color);
        }, _ => HasSelectedBubble);
    }

    /// <summary>Every bubble style, for a gallery built from the list rather than written out button by button.</summary>
    public IReadOnlyList<BubbleStyleChoice> BubbleStyleChoices { get; } = BubbleStylePresets.All.Select(s => new BubbleStyleChoice(s)).ToList();

    public bool IsRadioStyle { get => CurrentBubbleStyle == BubbleStylePreset.Radio; set => SetStyleFlag(BubbleStylePreset.Radio, value); }
    public bool IsCaptionStyle { get => CurrentBubbleStyle == BubbleStylePreset.Caption; set => SetStyleFlag(BubbleStylePreset.Caption, value); }
    public bool IsBurstStyle { get => CurrentBubbleStyle == BubbleStylePreset.Burst; set => SetStyleFlag(BubbleStylePreset.Burst, value); }
    public bool IsWobblyStyle { get => CurrentBubbleStyle == BubbleStylePreset.Wobbly; set => SetStyleFlag(BubbleStylePreset.Wobbly, value); }

    /// <summary>The selected bubble's style (or the next bubble's) as the galleries name it.</summary>
    public string CurrentBubbleStyleName => T(BubbleStylePresets.Name(CurrentBubbleStyle));

    private void RaiseBubbleStylesChanged()
    {
        OnPropertyChanged(nameof(IsRadioStyle));
        OnPropertyChanged(nameof(IsCaptionStyle));
        OnPropertyChanged(nameof(IsBurstStyle));
        OnPropertyChanged(nameof(IsWobblyStyle));
        OnPropertyChanged(nameof(CurrentBubbleStyleName));
        OnPropertyChanged(nameof(CurrentBubbleFill));
        OnPropertyChanged(nameof(IsSelectionJoined));
        OnPropertyChanged(nameof(JoinBubblesTip));
        OnPropertyChanged(nameof(JoinBubblesLabel));
        JoinBubblesCommand?.NotifyCanExecuteChanged(); // null while the constructor is still setting up
        SeparateBubblesCommand?.NotifyCanExecuteChanged();
        SetBubbleFillCommand?.NotifyCanExecuteChanged();
    }

    /// <summary>A new caption box's size: a line of narration, not a balloon.</summary>
    public const double DefaultCaptionWidthMm = 45;
    public const double DefaultCaptionHeightMm = 10;

    /// <summary>How big the next bubble starts out, before it grows to fit its words.</summary>
    private (double Width, double Height) NewBubbleSize => _newBubbleStyle == BubbleStylePreset.Caption
        ? (DefaultCaptionWidthMm, DefaultCaptionHeightMm)
        : (DefaultBubbleWidthMm, DefaultBubbleHeightMm);

    /// <summary>Where a bubble added from a menu goes in a panel: its upper third, where dialogue usually is - or, a caption box, its top left corner.</summary>
    private Point2D NewBubbleCentre(Rect2D panel)
    {
        const double inset = 1.5;
        return _newBubbleStyle == BubbleStylePreset.Caption
            ? new Point2D(panel.Left + inset + DefaultCaptionWidthMm / 2, panel.Top + inset + DefaultCaptionHeightMm / 2)
            : new Point2D(panel.MidX, panel.Top + panel.Height * 0.3);
    }

    // ---------------------------------------------------------------- fill

    /// <summary>Bubble › Fill: the colour inside the selected bubble; "Automatic" (no colour) goes back to its style's own - white, a caption's pale yellow.</summary>
    public IRelayCommand<PaletteColor> SetBubbleFillCommand { get; private set; } = null!;

    /// <summary>The colour inside the selected bubble as it draws - its own or its style's - for the Fill button's swatch.</summary>
    public ColorValue? CurrentBubbleFill => SelectedBubble is { } bubble ? bubble.Fill ?? BubbleStylePresets.DefaultFill(bubble.Style) : null;

    /// <summary>Fills a bubble with <paramref name="fill"/>; null (or its style's own colour) is "as its style has it", and nothing is written to the file.</summary>
    public void SetBubbleFill(PanelId panelId, int bubbleIndex, ColorValue? fill) =>
        Apply(EditBubbleInPanel(Working, panelId, bubbleIndex, (b, _) =>
            EditResult<Bubble>.Success(b with { Fill = fill is { } colour && colour != BubbleStylePresets.DefaultFill(b.Style) ? colour : null })));

    // ---------------------------------------------------------------- joined bubbles

    /// <summary>
    /// Bubble › Join. With two or more bubbles selected, joins them into one balloon with a
    /// neck between each and the next; with one, adds a second bubble already joined to it -
    /// the one-click way to a pause in what's being said.
    /// </summary>
    public IRelayCommand JoinBubblesCommand { get; private set; } = null!;

    /// <summary>Bubble › Separate: takes the selected bubbles out of what they're joined into.</summary>
    public IRelayCommand SeparateBubblesCommand { get; private set; } = null!;

    /// <summary>The selected bubbles' indices in their panel, primary first.</summary>
    private List<int> SelectedBubbleIndices() =>
        AllSelected().Where(item => item.Kind == SelectionKind.Bubble).Select(item => item.Index).ToList();

    /// <summary>Whether any selected bubble is joined to another: what Separate is offered for.</summary>
    public bool IsSelectionJoined =>
        SelectedPanel is { } panel && SelectedBubbleIndices().Any(i => i < panel.Bubbles.Count && BubbleJoins.IsJoined(panel.Bubbles, i));

    /// <summary>Whether Join would join what's selected (two or more bubbles) rather than add a bubble to the one selected.</summary>
    private bool JoinsSelection => SelectedBubbleIndices().Count > 1;

    public string JoinBubblesLabel => JoinsSelection ? T("Join") : T("Add joined");

    public string JoinBubblesTip => JoinsSelection
        ? T("Join the selected bubbles into one balloon, with a neck from each to the next - one speaker, pausing")
        : T("Add a second bubble joined to this one by a neck - for a pause in what's being said. (Or Shift+click two bubbles and join those.)");

    /// <summary>Whether the bubble at <paramref name="bubbleIndex"/> is joined to another - for the Layers pane and the canvas.</summary>
    public bool IsBubbleJoined(PanelId panelId, int bubbleIndex) =>
        Working.Panels.TryGetValue(panelId, out var panel) && BubbleJoins.IsJoined(panel.Bubbles, bubbleIndex);

    private void JoinBubbles()
    {
        if (_selectedPanelId is not { } panelId)
            return;
        var indices = SelectedBubbleIndices();
        if (indices.Count > 1)
            JoinBubbles(panelId, indices);
        else if (indices.Count == 1)
            AddJoinedBubble(panelId, indices[0]);
    }

    /// <summary>Joins the bubbles at <paramref name="indices"/> of a panel into one run, as one undo step. The selection stays as it is.</summary>
    public void JoinBubbles(PanelId panelId, IReadOnlyCollection<int> indices)
    {
        Apply(EditPanel(Working, panelId, p => BubbleJoining.Join(p.Bubbles, indices) is { IsValid: true } joined
            ? EditResult<Panel>.Success(p with { Bubbles = joined.Value })
            : EditResult<Panel>.Failure(T("Pick two or more bubbles to join."))));
        RaiseBubbleStylesChanged();
    }

    /// <summary>
    /// Adds a bubble joined to the one at <paramref name="bubbleIndex"/>: the same style, fill
    /// and lettering, no tail of its own (the speaker is already pointed at), just below and
    /// to one side - whichever side has room in the panel - selected, with the text editor
    /// open. One undo step. Returns its index, or -1.
    /// </summary>
    public int AddJoinedBubble(PanelId panelId, int bubbleIndex)
    {
        if (!Working.Panels.TryGetValue(panelId, out var panel) || bubbleIndex < 0 || bubbleIndex >= panel.Bubbles.Count)
            return -1;
        var first = panel.Bubbles[bubbleIndex];
        var panelBounds = Bounds(panel);
        var box = AnchorRing.BoundingBox(first.Shape.Anchors);
        var size = new Rect2D(0, 0, Math.Max(box.Width * 0.85, BubbleEditing.MinWidthMm), Math.Max(box.Height * 0.85, BubbleEditing.MinHeightMm));

        // Below and to the right reads on; then wherever else there's room without covering the first.
        Rect2D At(double dx, double dy) => size with { X = box.MidX + dx * box.Width - size.Width / 2, Y = box.MidY + dy * box.Height - size.Height / 2 };
        bool Inside(Rect2D r) => r.Left >= panelBounds.Left && r.Top >= panelBounds.Top && r.Right <= panelBounds.Right && r.Bottom <= panelBounds.Bottom;
        var spots = new[] { At(0.55, 0.95), At(-0.55, 0.95), At(1.05, 0.35), At(-1.05, 0.35), At(0.55, -0.95), At(-0.55, -0.95) };
        var spot = spots.Cast<Rect2D?>().FirstOrDefault(r => Inside(r!.Value)) ?? spots[0];

        var created = BubbleEditing.Create(spot, first.Style);
        if (!created.IsValid)
        {
            Apply(EditResult<PageDocument>.Failure(created.Error!));
            return -1;
        }
        var second = BubbleEditing.KeepInside(LetteringFont.Of(first).ApplyTo(created.Value) with { Fill = first.Fill, JoinedTo = first.Id }, panelBounds);
        var index = panel.Bubbles.Count;
        Apply(EditPanel(Working, panelId, p => EditResult<Panel>.Success(p with { Bubbles = [.. p.Bubbles, second] })));
        if (Working.Panels[panelId].Bubbles.Count <= index)
            return -1;
        Select(panelId, index);
        RequestTextEdit(panelId, index);
        return index;
    }

    private void SeparateBubbles()
    {
        if (_selectedPanelId is { } panelId)
            SeparateBubbles(panelId, SelectedBubbleIndices());
    }

    /// <summary>Takes the bubbles at <paramref name="indices"/> out of what they're joined into, as one undo step; they stay where they are.</summary>
    public void SeparateBubbles(PanelId panelId, IReadOnlyCollection<int> indices)
    {
        Apply(EditPanel(Working, panelId, p => EditResult<Panel>.Success(p with { Bubbles = BubbleJoining.Separate(p.Bubbles, indices) })));
        RaiseBubbleStylesChanged();
    }

    // ---------------------------------------------------------------- bent text

    /// <summary>
    /// Text › Bend: how far the selected text's lines arch (<see cref="TextStyle.Bend"/>), from
    /// -100 (sagging into a half circle) through 0 (straight) to 100 (arched into one) - the
    /// slider's units; a drag gesture, so dragging the slider is one undo step.
    /// </summary>
    public double TextBend
    {
        get => Math.Round(CurrentTextStyle.Bend / TextStyle.MaxBend * 100);
        set
        {
            var bend = TextEditing.CleanBend(Math.Clamp(value, -100, 100) / 100 * TextStyle.MaxBend);
            if (bend == CurrentTextStyle.Bend)
                return;
            var style = CurrentTextStyle with { Bend = bend };
            _newTextStyle = style;
            if (SelectedText is not null)
            {
                var result = EditElementInPanel(Working, _selectedPanelId!.Value, _selectedElementIndex, e => e is TextElement text
                    ? EditResult<PanelElement>.Success(TextEditing.SetBend(text, bend))
                    : EditResult<PanelElement>.Failure(T("That isn't text.")));
                if (IsGestureActive)
                    UpdateGesture(result);
                else
                    Apply(result);
            }
            RaiseElementDerivedChanged();
        }
    }

    /// <summary>
    /// Where the dot that bends the selected text sits (page mm), or null when it has none:
    /// only bare lettering has one - a boxed caption isn't bent by hand (the slider still
    /// does it) - and not while its words are being typed.
    /// </summary>
    public Point2D? TextBendHandle =>
        !HasMultiSelection && SelectedText is { Style: { BoxFill: null, BoxStroke: null } } text && !string.IsNullOrWhiteSpace(text.Text)
            ? TextEditing.BendHandle(text)
            : null;

    /// <summary>Starts dragging a text's bend dot; move it with <see cref="UpdateBendText"/>, finish with <see cref="EndGesture"/>.</summary>
    public void BeginBendText(PanelId panelId, int index) => BeginGesture();

    public void UpdateBendText(PanelId panelId, int index, Point2D pointer) =>
        UpdateGesture(EditElementInPanel(Committed, panelId, index, e => e is TextElement text
            ? EditResult<PanelElement>.Success(TextEditing.BendTo(text, pointer))
            : EditResult<PanelElement>.Failure(T("That isn't text."))));
}

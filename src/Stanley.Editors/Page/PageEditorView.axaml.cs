using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Avalonia.Platform.Storage;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Storage;
using Stanley.Rendering;
using Stanley.EditorFramework;

namespace Stanley.Editors;

/// <summary>
/// The page editor pane: the zoomable page canvas, an inline text editor that opens over
/// a bubble, and a status bar that always says what the pointer can do right now. Its
/// ribbon is <see cref="PageEditorRibbon"/>, hosted by the window above the dock area;
/// the two only meet through <see cref="PageEditorViewModel"/>.
/// </summary>
public partial class PageEditorView : UserControl
{
    private const string DialogueHint = "Type the dialogue · Enter = done · Shift+Enter = new line · Esc = cancel";
    private const string TextHint = "Type the text - {title} and {issue} show the comic's title and issue number · Enter = done · Shift+Enter = new line · Esc = cancel";

    /// <summary>
    /// The page draws lettering glyph by glyph (SkiaSharp, no text shaper: <see cref="Lettering"/>),
    /// so a letter pair isn't kerned and no ligature or contextual swap is made. Avalonia's text
    /// box shapes with all of those on by default, which sets the same words narrower (and so
    /// onto different lines) than the page will; asked not to, it sets them the way the page does.
    /// </summary>
    private static readonly Avalonia.Media.FontFeatureCollection PlainGlyphs = new(
        new[] { "kern", "liga", "clig", "calt" }.Select(tag => new Avalonia.Media.FontFeature { Tag = tag, Value = 0 }));

    private PageEditorViewModel? _subscribed;

    /// <summary>What the inline text editor is open over: a bubble, or a text element (by id, so undo/redo shuffling the lists can't point it elsewhere).</summary>
    private (PanelId Panel, BubbleId? Bubble, ElementId? Element)? _editing;

    /// <summary>What Enter would leave the edited bubble (or text) as, given the words typed so far - grown to fit them. The canvas draws it in place of the stored one and the editor sits over its text area, so the page looks the same while typing as after.</summary>
    private ProjectModel.Bubbles.Bubble? _draftBubble;
    private TextElement? _draftText;

    public PageEditorView()
    {
        InitializeComponent();

        PageCanvas.ViewChanged += OnCanvasViewChanged;

        InlineTextEditor.AddHandler(KeyDownEvent, OnInlineEditorKeyDown, RoutingStrategies.Tunnel);
        InlineTextEditor.LostFocus += (_, _) => EndTextEdit(commit: true);
        InlineTextEditor.TextChanged += (_, _) => RefreshDraft();
        // The box grows with the text (see PositionTextEditor); keep it centred on the bubble.
        InlineTextEditor.SizeChanged += (_, _) => PositionTextEditor();
    }

    private PageEditorViewModel? ViewModel => DataContext as PageEditorViewModel;

    /// <summary>Exposed for headless UI tests, which live in a separate assembly from the generated x:Name fields.</summary>
    public PageCanvasControl Canvas => PageCanvas;

    /// <summary>Exposed for headless UI tests.</summary>
    public TextBox TextEditor => InlineTextEditor;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        EndTextEdit(commit: false);

        if (_subscribed != null)
        {
            _subscribed.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribed.TextEditRequested -= BeginTextEdit;
            _subscribed.ElementTextEditRequested -= BeginElementTextEdit;
            _subscribed.ViewportRequested -= OnViewportRequested;
            _subscribed.PictureImportRequested -= OnPictureImportRequested;
            _subscribed.FieldInsertRequested -= OnFieldInsertRequested;
        }
        _subscribed = ViewModel;
        if (_subscribed != null)
        {
            _subscribed.PropertyChanged += OnViewModelPropertyChanged;
            _subscribed.TextEditRequested += BeginTextEdit;
            _subscribed.ElementTextEditRequested += BeginElementTextEdit;
            _subscribed.ViewportRequested += OnViewportRequested;
            _subscribed.PictureImportRequested += OnPictureImportRequested;
            _subscribed.FieldInsertRequested += OnFieldInsertRequested;
            // Asked for the keyboard while no view showed the page (a character was just put on
            // it from the Characters pane): take it once this view is in place.
            if (_subscribed.TakeFocusRequest())
                Dispatcher.UIThread.Post(() => PageCanvas.Focus());
        }

        PageCanvas.ViewModel = ViewModel;
        if (ViewModel is { } vm)
        {
            PageInfoText.Text = $"{DescribePaper(vm.PageBounds)} · {vm.PageBounds.Width:0.#} × {vm.PageBounds.Height:0.#} mm";
        }
        UpdateZoomText();
    }

    /// <summary>Text tab › Fields while typing: the field goes in at the caret (replacing any selection), and typing carries on. The ribbon's buttons don't take the keyboard, so the editor is still open.</summary>
    private void OnFieldInsertRequested(FieldInsertRequest request)
    {
        if (_editing is null)
            return;
        var text = InlineTextEditor.Text ?? "";
        var start = Math.Min(InlineTextEditor.SelectionStart, InlineTextEditor.SelectionEnd);
        var end = Math.Max(InlineTextEditor.SelectionStart, InlineTextEditor.SelectionEnd);
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, start, text.Length);
        InlineTextEditor.Text = text[..start] + request.Token + text[end..];
        InlineTextEditor.SelectionStart = InlineTextEditor.SelectionEnd = InlineTextEditor.CaretIndex = start + request.Token.Length;
        InlineTextEditor.Focus();
        request.Handled = true;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PageEditorViewModel.Working) || _editing is not { } editing)
            return;
        // Undo/redo mid-edit could remove what's being typed into; don't leave a text box
        // floating over nothing. A restyle from the ribbon moves or resizes it instead (and
        // a bigger font can need a bigger bubble: the draft is worked out again).
        if (FindIndex(editing) < 0)
            EndTextEdit(commit: false);
        else
        {
            StyleTextEditor();
            RefreshDraft();
        }
    }

    private static string DescribePaper(Rect2D page)
    {
        foreach (var size in Enum.GetValues<ProjectModel.MetricPaperSize>())
        {
            var paper = ProjectModel.MetricPaperSizes.Size(size);
            if (Math.Abs(paper.WidthMm - page.Width) < 0.5 && Math.Abs(paper.HeightMm - page.Height) < 0.5)
                return size.ToString();
            if (Math.Abs(paper.HeightMm - page.Width) < 0.5 && Math.Abs(paper.WidthMm - page.Height) < 0.5)
                return $"{size} landscape";
        }
        return Editing.ComicTemplates.Matching(new ProjectModel.PageSize(page.Width, page.Height))?.Name ?? "Custom";
    }

    // ---------------------------------------------------------------- view

    private void OnCanvasViewChanged()
    {
        UpdateZoomText();
        if (_editing != null)
            PositionTextEditor();
    }

    /// <summary>Reports the zoom back to the view model, where the ribbon's readout (outside this view) picks it up.</summary>
    private void UpdateZoomText()
    {
        if (ViewModel is { } vm)
            vm.ZoomPercent = PageCanvas.ZoomPercent;
    }

    private void OnViewportRequested(ViewportRequest request)
    {
        switch (request)
        {
            case ViewportRequest.ZoomIn: PageCanvas.ZoomIn(); break;
            case ViewportRequest.ZoomOut: PageCanvas.ZoomOut(); break;
            case ViewportRequest.FitPage: PageCanvas.FitPage(); break;
            case ViewportRequest.ActualSize: PageCanvas.ActualSize(); break;
            case ViewportRequest.FocusPage: PageCanvas.Focus(); break;
        }
    }

    // ---------------------------------------------------------------- pictures

    /// <summary>Picks a picture file for the view model (Insert › Picture, Background › Picture…) and hands it over.</summary>
    private void OnPictureImportRequested(PictureImportRequest request) =>
        Guarded.Run(() => ImportPictureAsync(request), "add the picture", message => ViewModel?.ShowProblem(message));

    private async Task ImportPictureAsync(PictureImportRequest request)
    {
        if (ViewModel is not { } vm || TopLevel.GetTopLevel(this) is not { } top)
            return;
        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = request.AsBackground ? "Choose a picture to fill the panel" : "Choose a picture to place in the panel",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Pictures") { Patterns = IssueArt.Extensions.Select(e => "*." + e).ToList() }],
        });
        if (files is not [var picked])
            return;
        try
        {
            await using var stream = await picked.OpenReadAsync();
            using var memory = new MemoryStream();
            await stream.CopyToAsync(memory);
            await vm.ImportPictureAsync(request, picked.Name, memory.ToArray());
        }
        catch (IOException e)
        {
            ErrorText.Text = $"Couldn't read {picked.Name}: {e.Message}";
            ErrorText.IsVisible = true;
        }
        PageCanvas.Focus();
    }

    // ---------------------------------------------------------------- inline text editing

    /// <summary>
    /// Opens a see-through text box in the bubble's text area, at the lettering's on-screen
    /// size, so editing happens where the text lives. The canvas stops drawing that bubble's
    /// lettering and handles meanwhile, so the bubble itself is never covered.
    /// </summary>
    public void BeginTextEdit(PanelId panelId, int bubbleIndex)
    {
        if (ViewModel is not { } vm || !vm.Working.Panels.TryGetValue(panelId, out var panel) || bubbleIndex < 0 || bubbleIndex >= panel.Bubbles.Count)
            return;

        EndTextEdit(commit: true);
        vm.Select(panelId, bubbleIndex);
        var bubble = panel.Bubbles[bubbleIndex];
        _editing = (panelId, bubble.Id, null);
        PageCanvas.EditingBubble = new EditingBubble(panelId, bubble.Id);
        OpenTextEditor(bubble.Text, DialogueHint);
    }

    /// <summary>The same see-through editor over a text element's text area, lettered in its size, weight, slant, colour and alignment; the canvas leaves off that element's lettering (its box stays).</summary>
    public void BeginElementTextEdit(PanelId panelId, int index)
    {
        if (ViewModel is not { } vm || !vm.Working.Panels.TryGetValue(panelId, out var panel) || index < 0 || index >= panel.Elements.Count
            || panel.Elements[index] is not TextElement text)
            return;

        EndTextEdit(commit: true);
        vm.SelectElement(panelId, index);
        _editing = (panelId, null, text.Id);
        PageCanvas.EditingText = text.Id;
        OpenTextEditor(text.Text, TextHint);
    }

    private void OpenTextEditor(string text, string hint)
    {
        InlineTextEditor.Text = text;
        StyleTextEditor();
        RefreshDraft();
        InlineTextEditor.IsVisible = true;
        HintText.IsVisible = false;
        TextEditHintText.Text = hint;
        TextEditHintText.IsVisible = true;
        InlineTextEditor.Focus();
        InlineTextEditor.SelectAll();
    }

    /// <summary>The editor takes on the lettering's font - a bubble's or a text's - and a text's colours, so what's typed looks like what it'll be (bubble lettering is black).</summary>
    private void StyleTextEditor()
    {
        var style = EditedText()?.Style;
        var font = style is not null ? LetteringFont.Of(style) : EditedBubble() is { } bubble ? LetteringFont.Of(bubble) : LetteringFont.BubbleDefault;
        InlineTextEditor.FontFamily = LetteringFonts.AvaloniaFamily(font.Family);
        InlineTextEditor.FontFeatures = PlainGlyphs;
        InlineTextEditor.TextAlignment = font.Align switch
        {
            TextAlign.Left => Avalonia.Media.TextAlignment.Left,
            TextAlign.Right => Avalonia.Media.TextAlignment.Right,
            _ => Avalonia.Media.TextAlignment.Center
        };
        InlineTextEditor.FontWeight = font.Bold ? Avalonia.Media.FontWeight.Bold : Avalonia.Media.FontWeight.Normal;
        InlineTextEditor.FontStyle = font.Italic ? Avalonia.Media.FontStyle.Italic : Avalonia.Media.FontStyle.Normal;
        // Hollow letters (no fill) are typed in their outline's colour, so they can be seen.
        InlineTextEditor.Foreground = style is { } s && (s.Color ?? s.Outline) is { } visible ? DrawingPalette.BrushOf(visible) : Avalonia.Media.Brushes.Black;
        InlineTextEditor.MaxLength = style is null ? BubbleEditing.MaxTextLength : TextEditing.MaxTextLength;
    }

    private ProjectModel.Bubbles.Bubble? EditedBubble() =>
        _editing is { Bubble: not null } editing && ViewModel is { } vm && FindIndex(editing) is var index and >= 0
            ? vm.Working.Panels[editing.Panel].Bubbles[index]
            : null;

    private TextElement? EditedText() =>
        _editing is { Element: not null } editing && ViewModel is { } vm && FindIndex(editing) is var index and >= 0
            ? vm.Working.Panels[editing.Panel].Elements[index] as TextElement
            : null;

    /// <summary>
    /// Works out what Enter would keep of the words typed so far - the bubble (or text box)
    /// grown to fit them, exactly as <see cref="PageEditorViewModel.SetBubbleText"/> and
    /// <see cref="PageEditorViewModel.SetElementText"/> would leave it - hands it to the canvas
    /// to draw, and puts the editor over its lettering. So the bubble you type into is already
    /// the one you'll get, never one that jumps bigger (and rewraps its words) on Enter.
    /// </summary>
    private void RefreshDraft()
    {
        if (_editing is not { } editing || ViewModel is not { } vm)
            return;
        var index = FindIndex(editing);
        if (index < 0)
            return;

        // Words left as they were are never committed (EndTextEdit), so nothing grows for
        // them either: a bubble hand-sized smaller than its text keeps spilling, as it does
        // on the page.
        var words = InlineTextEditor.Text ?? "";
        var panel = vm.Working.Panels[editing.Panel];
        if (editing.Bubble is { } bubbleId)
        {
            _draftBubble = words == panel.Bubbles[index].Text ? null : vm.PreviewBubbleText(editing.Panel, index, words);
            PageCanvas.EditingBubble = new EditingBubble(editing.Panel, bubbleId, _draftBubble);
        }
        else
        {
            _draftText = panel.Elements[index] is TextElement { } stored && words == stored.Text ? null : vm.PreviewElementText(editing.Panel, index, words);
            PageCanvas.EditingTextDraft = _draftText;
        }
        PositionTextEditor();
    }

    /// <summary>
    /// Puts the editor where the lettering will be and letters it at the size it will be: the
    /// page's own scale (the lettering's size in millimetres times the zoom), not a nudged or
    /// clamped one, so a line breaks at the same word here as on the page.
    /// </summary>
    private void PositionTextEditor()
    {
        if (_editing is not { } editing || ViewModel is not { } vm)
            return;
        var index = FindIndex(editing);
        if (index < 0)
            return;

        Rect rect;
        LetteringFont font;
        var frame = default(ProjectModel.Geometry.RotatedRect); // how a text's box is turned; bubbles never are
        var panel = vm.Working.Panels[editing.Panel];
        if (editing.Element is not null && (_draftText ?? panel.Elements[index] as TextElement) is { } text)
        {
            rect = PageCanvas.PageToControl(ElementRenderer.TextArea(text));
            font = LetteringFont.Of(text.Style);
            frame = PanelElements.Frame(text);
        }
        else
        {
            var bubble = _draftBubble ?? panel.Bubbles[index];
            rect = PageCanvas.PageToControl(BubbleTextRenderer.TextArea(bubble));
            font = LetteringFont.Of(bubble);
        }
        var fontSize = Math.Max(FontPoints.ToMm(font.SizePt) * PageCanvas.Zoom, 1);

        // Height follows the text, so no line is ever clipped: when there's more text than
        // fits it grows past the area - but it's transparent, so only the typed text spills
        // over, never a box. A line is never narrower than a few letters, so a tiny bubble
        // doesn't break words apart; the box then stays on the side the lines line up to.
        var width = Math.Max(rect.Width, fontSize * 3);
        InlineTextEditor.Width = width;
        InlineTextEditor.MinHeight = rect.Height;
        InlineTextEditor.FontSize = fontSize;
        var height = Math.Max(InlineTextEditor.Bounds.Height, rect.Height);
        var left = font.Align switch
        {
            TextAlign.Left => rect.Left,
            TextAlign.Right => rect.Right - width,
            _ => rect.Center.X - width / 2
        };
        Avalonia.Controls.Canvas.SetLeft(InlineTextEditor, left);
        var top = rect.Center.Y - height / 2;
        Avalonia.Controls.Canvas.SetTop(InlineTextEditor, top);

        // Turned text is typed turned, right where it'll be, about the same middle.
        InlineTextEditor.RenderTransform = frame.Rotation == 0 ? null : new Avalonia.Media.RotateTransform(frame.Rotation);
        if (frame.Rotation != 0)
        {
            var middle = PageCanvas.PageToControl(frame.Rect).Center;
            InlineTextEditor.RenderTransformOrigin = new RelativePoint(middle.X - left, middle.Y - top, RelativeUnit.Absolute);
        }
    }

    private void OnInlineEditorKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Enter when !e.KeyModifiers.HasFlag(KeyModifiers.Shift):
                EndTextEdit(commit: true);
                e.Handled = true;
                break;
            case Key.Escape:
                EndTextEdit(commit: false);
                e.Handled = true;
                break;
        }
    }

    /// <remarks>
    /// Bare text left with nothing typed in it (placed, then Esc, or cleared) is removed:
    /// it would print as nothing and only clutter the panel. A boxed caption stays, like an
    /// empty bubble - you can see it.
    /// </remarks>
    private void EndTextEdit(bool commit)
    {
        if (_editing is not { } editing)
            return;

        _editing = null;
        var text = InlineTextEditor.Text ?? "";
        InlineTextEditor.IsVisible = false;
        TextEditHintText.IsVisible = false;
        HintText.IsVisible = true;
        PageCanvas.EditingBubble = null;
        PageCanvas.EditingText = null;
        PageCanvas.EditingTextDraft = null;
        _draftBubble = null;
        _draftText = null;

        if (ViewModel is { } vm && FindIndex(editing) is var index and >= 0)
        {
            if (editing.Bubble is not null)
            {
                if (commit && vm.Working.Panels[editing.Panel].Bubbles[index].Text != text)
                    vm.SetBubbleText(editing.Panel, index, text);
            }
            else if (vm.Working.Panels[editing.Panel].Elements[index] is TextElement element)
            {
                var result = commit ? text : element.Text;
                if (string.IsNullOrWhiteSpace(result) && element.Style is { BoxFill: null, BoxStroke: null })
                    vm.DeleteElement(editing.Panel, index);
                else if (result != element.Text)
                    vm.SetElementText(editing.Panel, index, result);
            }
        }

        PageCanvas.Focus();
    }

    private int FindIndex((PanelId Panel, BubbleId? Bubble, ElementId? Element) editing)
    {
        if (ViewModel is not { } vm || !vm.Working.Panels.TryGetValue(editing.Panel, out var panel))
            return -1;
        if (editing.Bubble is { } bubbleId)
        {
            for (var i = 0; i < panel.Bubbles.Count; i++)
            {
                if (panel.Bubbles[i].Id.Equals(bubbleId))
                    return i;
            }
        }
        else if (editing.Element is { } elementId)
        {
            for (var i = 0; i < panel.Elements.Count; i++)
            {
                if (panel.Elements[i].Id == elementId)
                    return i;
            }
        }
        return -1;
    }
}

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The newer bubble styles, a bubble's fill, joined bubbles and bent text (docs/bubble-styles.md)
/// through the real window, in both layouts: the canvas layout's inspector and top bar, the
/// ribbon's tabs, the right-click menu and the dot on the page.
/// </summary>
[Collection("Page Editor Tests")]
public class BubbleStylesUiTests
{
    private static (MainWindow Window, PageEditorViewModel Editor, PanelId Panel, Rect2D Bounds) OpenCanvas()
    {
        var window = CanvasLayoutHarness.Open();
        var panelId = window.Editor.Working.PanelOrder[0];
        return (window, window.Editor, panelId, window.Editor.PanelBounds(panelId));
    }

    private static (MainWindow Window, PageEditorViewModel Editor, PanelId Panel, Rect2D Bounds) OpenRibbon()
    {
        var window = new MainWindow();
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var panelId = window.Editor.Working.PanelOrder[0];
        return (window, window.Editor, panelId, window.Editor.PanelBounds(panelId));
    }

    private static T Section<T>(MainWindow window) where T : UserControl
    {
        Dispatcher.UIThread.RunJobs();
        return CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<T>().Single();
    }

    private static T Named<T>(Control scope, string name) where T : Control =>
        scope.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static T Tab<T>(MainWindow window, string tabName) where T : UserControl
    {
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == tabName);
        Dispatcher.UIThread.RunJobs();
        return ribbon.GetVisualDescendants().OfType<T>().Single();
    }

    private static void Execute(Button button)
    {
        Assert.True(button.Command!.CanExecute(button.CommandParameter), $"{button.Name} can't do anything now");
        button.Command.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Click(MainWindow window, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var middle = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Point At(MainWindow window, PageCanvasControl canvas, Point2D page) =>
        canvas.TranslatePoint(canvas.PageToControl(page), window)!.Value;

    private static IReadOnlyList<Bubble> Bubbles(PageEditorViewModel editor, PanelId panel) => editor.Working.Panels[panel].Bubbles;

    // ---------------------------------------------------------------- canvas layout

    [Fact]
    public void The_inspectors_second_row_of_styles_restyles_the_selected_bubble()
    {
        var (window, editor, panelId, bounds) = OpenCanvas();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.MidY));
        var section = Section<BubbleSection>(window);
        Assert.True(section.IsVisible);

        foreach (var (name, style) in new[]
                 {
                     ("RadioStyleButton", BubbleStylePreset.Radio), ("CaptionStyleButton", BubbleStylePreset.Caption),
                     ("BurstStyleButton", BubbleStylePreset.Burst), ("WobblyStyleButton", BubbleStylePreset.Wobbly),
                 })
        {
            var button = Named<RadioButton>(section, name);
            Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(button) as string), $"{name} has no tooltip");
            Click(window, button);
            Assert.Equal(style, Bubbles(editor, panelId)[0].Style);
            Assert.True(button.IsChecked);
            Assert.Equal(BubbleStylePresets.Name(style), Named<TextBlock>(section, "BubbleStyleName").Text);
        }
        // Back to one of the first four: the second row lets go.
        Click(window, Named<RadioButton>(section, "SpeechStyleButton"));
        Assert.Equal(BubbleStylePreset.Speech, Bubbles(editor, panelId)[0].Style);
        Assert.False(Named<RadioButton>(section, "WobblyStyleButton").IsChecked);

        // Nothing in the new rows pokes out of the column.
        var column = CanvasLayoutHarness.InspectorColumn(window);
        var right = column.TranslatePoint(new Point(column.Bounds.Width, 0), window)!.Value.X;
        foreach (var name in new[] { "WobblyStyleButton", "SeparateBubblesButton" })
        {
            var control = section.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
            Assert.True(control.TranslatePoint(new Point(control.Bounds.Width, 0), window)!.Value.X <= right - 11.5, $"{name} pokes out of the inspector");
        }
        Assert.True(Named<ColorMenuButton>(section, "BubbleFillButton").IsVisible);
    }

    [Fact]
    public void The_inspectors_Fill_button_is_wired_to_the_bubbles_fill()
    {
        var (window, editor, panelId, bounds) = OpenCanvas();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.MidY));
        var fill = Named<ColorMenuButton>(Section<BubbleSection>(window), "BubbleFillButton");

        Assert.Same(editor.SetBubbleFillCommand, fill.Command);
        Assert.Equal("Automatic", fill.NoneLabel);
        Assert.Equal(BubbleStylePresets.White, fill.CurrentColor);
        editor.SetBubbleFill(panelId, 0, ColorValue.FromHex("#ffccdd"));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(ColorValue.FromHex("#ffccdd"), fill.CurrentColor);
    }

    [Fact]
    public void The_inspectors_Join_adds_a_joined_bubble_then_joins_a_picked_pair_and_Separate_parts_them()
    {
        var (window, editor, panelId, bounds) = OpenCanvas();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.3));
        var section = Section<BubbleSection>(window);
        var join = Named<Button>(section, "JoinBubblesButton");
        var separate = Named<Button>(section, "SeparateBubblesButton");
        Assert.Equal("Add joined", join.Content);
        Assert.False(separate.IsEffectivelyEnabled);

        Execute(join);

        Assert.Equal(2, Bubbles(editor, panelId).Count);
        Assert.Equal(Bubbles(editor, panelId)[0].Id, Bubbles(editor, panelId)[1].JoinedTo);
        Assert.True(separate.IsEffectivelyEnabled);

        Execute(separate);
        Assert.All(Bubbles(editor, panelId), b => Assert.Null(b.JoinedTo));

        editor.Select(panelId, 0);
        editor.ToggleSelect(panelId, bubbleIndex: 1);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Join", join.Content);
        Execute(join);
        Assert.Equal(2, Bubbles(editor, panelId).Count);
        Assert.True(editor.IsBubbleJoined(panelId, 0));
    }

    [Fact]
    public void The_top_bars_bubble_and_text_menus_offer_the_new_kinds()
    {
        var (window, editor, panelId, _) = OpenCanvas();
        var toolbar = CanvasLayoutHarness.PageToolbar(window);
        var bubbles = ((MenuFlyout)Named<Button>(toolbar, "BubbleMenuButton").Flyout!).Items.OfType<MenuItem>().ToDictionary(i => i.Name!, i => i);
        var texts = ((MenuFlyout)Named<Button>(toolbar, "TextMenuButton").Flyout!).Items.OfType<MenuItem>().ToDictionary(i => i.Name!, i => i);

        Assert.Equal(BubbleStylePreset.Radio, bubbles["InsertRadioItem"].CommandParameter);
        Assert.Equal(BubbleStylePreset.Caption, bubbles["InsertCaptionBoxItem"].CommandParameter);
        Assert.Equal(BubbleStylePreset.Burst, bubbles["InsertBurstItem"].CommandParameter);
        Assert.Equal(BubbleStylePreset.Wobbly, bubbles["InsertWobblyItem"].CommandParameter);
        Assert.Equal(TextStylePreset.Boom, texts["InsertBoomItem"].CommandParameter);
        Assert.Equal(TextStylePreset.Zap, texts["InsertZapItem"].CommandParameter);
        Assert.All(bubbles.Values.Concat(texts.Values), item => Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(item) as string)));

        // The same command the menu items are bound to, with their parameter.
        editor.Select(panelId);
        editor.InsertBubbleCommand.Execute(bubbles["InsertCaptionBoxItem"].CommandParameter);
        Assert.Equal(BubbleStylePreset.Caption, Assert.Single(Bubbles(editor, panelId)).Style);
    }

    [Fact]
    public void The_inspectors_Text_section_has_the_sound_effect_kinds_and_a_Bend_slider()
    {
        var (window, editor, panelId, bounds) = OpenCanvas();
        var index = editor.CreateText(panelId, new Point2D(bounds.MidX, bounds.MidY), style: TextStylePresets.Style(TextStylePreset.Plain));
        editor.SetElementText(panelId, index, "BOOM");
        editor.SelectElement(panelId, index);
        var section = Section<TextSection>(window);
        TextElement Text() => (TextElement)editor.Working.Panels[panelId].Elements[index];

        Execute(Named<Button>(section, "BoomKindButton"));
        Assert.Equal(TextStylePreset.Boom, TextStylePresets.Of(Text().Style));
        var slider = Named<Slider>(section, "TextBendSlider");
        Assert.Equal(editor.TextBend, slider.Value);
        Assert.True(slider.Value > 0);

        slider.Value = -50;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(-0.25, Text().Style.Bend, 6);

        Execute(Named<Button>(section, "ZapKindButton"));
        Assert.Equal(TextStylePreset.Zap, TextStylePresets.Of(Text().Style));
        Assert.Equal(editor.TextBend, slider.Value);
    }

    // ---------------------------------------------------------------- ribbon layout

    [Fact]
    public void The_ribbons_Bubble_tab_has_the_new_styles_Fill_and_Join()
    {
        var (window, editor, panelId, bounds) = OpenRibbon();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.3));
        Dispatcher.UIThread.RunJobs();
        var tab = Tab<BubbleRibbonTab>(window, "BubbleTab");

        var radio = Named<RadioButton>(tab, "RadioStyleButton");
        radio.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(BubbleStylePreset.Radio, Bubbles(editor, panelId)[0].Style);
        editor.SetBubbleStyle(panelId, 0, BubbleStylePreset.Burst);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<RadioButton>(tab, "BurstStyleButton").IsChecked);
        Assert.False(radio.IsChecked);
        Assert.NotNull(Named<RadioButton>(tab, "CaptionStyleButton"));
        Assert.NotNull(Named<RadioButton>(tab, "WobblyStyleButton"));
        Assert.Same(editor.SetBubbleFillCommand, Named<ColorMenuButton>(tab, "BubbleFillButton").Command);

        Execute(Named<Button>(tab, "JoinBubblesButton"));
        Assert.Equal(2, Bubbles(editor, panelId).Count);
        Assert.True(editor.IsBubbleJoined(panelId, 0));
        Execute(Named<Button>(tab, "SeparateBubblesButton"));
        Assert.False(editor.IsBubbleJoined(panelId, 0));
    }

    [Fact]
    public void The_ribbons_Insert_tab_adds_the_new_bubbles_and_sound_effects()
    {
        var (window, editor, panelId, _) = OpenRibbon();
        var tab = Tab<InsertRibbonTab>(window, "InsertTab");

        foreach (var (name, style) in new[]
                 {
                     ("InsertRadioButton", BubbleStylePreset.Radio), ("InsertCaptionBoxButton", BubbleStylePreset.Caption),
                     ("InsertBurstButton", BubbleStylePreset.Burst), ("InsertWobblyButton", BubbleStylePreset.Wobbly),
                 })
        {
            editor.Select(panelId);
            var button = Named<Button>(tab, name);
            Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(button) as string));
            Execute(button);
            Assert.Equal(style, Bubbles(editor, panelId)[^1].Style);
        }

        editor.Select(panelId);
        Execute(Named<Button>(tab, "InsertBoomButton"));
        Assert.True(Assert.IsType<TextElement>(editor.Working.Panels[panelId].Elements[^1]).Style.Bend > 0);
        editor.Select(panelId);
        Execute(Named<Button>(tab, "InsertZapButton"));
        Assert.True(Assert.IsType<TextElement>(editor.Working.Panels[panelId].Elements[^1]).Style.Bend < 0);
    }

    [Fact]
    public void The_ribbons_Text_tab_has_Boom_Zap_and_a_Bend_slider()
    {
        var (window, editor, panelId, bounds) = OpenRibbon();
        var index = editor.CreateText(panelId, new Point2D(bounds.MidX, bounds.MidY), style: TextStylePresets.Style(TextStylePreset.Plain));
        editor.SetElementText(panelId, index, "BOOM");
        editor.SelectElement(panelId, index);
        Dispatcher.UIThread.RunJobs();
        var tab = Tab<TextRibbonTab>(window, "TextTab");
        TextElement Text() => (TextElement)editor.Working.Panels[panelId].Elements[index];

        var slider = Named<Slider>(tab, "TextBendSlider");
        slider.Value = 40;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.2, Text().Style.Bend, 6);

        Execute(Named<Button>(tab, "ZapKindButton"));
        Assert.Equal(TextStylePreset.Zap, TextStylePresets.Of(Text().Style));
        Execute(Named<Button>(tab, "BoomKindButton"));
        Assert.Equal(TextStylePreset.Boom, TextStylePresets.Of(Text().Style));
        Assert.Equal(editor.TextBend, slider.Value);
    }

    // ---------------------------------------------------------------- on the page

    [Fact]
    public void Dragging_the_dot_in_a_sound_effect_arches_it_in_one_undo_step()
    {
        var (window, editor, panelId, bounds) = OpenRibbon();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        var index = editor.CreateText(panelId, new Point2D(bounds.MidX, bounds.MidY), style: TextStylePresets.Style(TextStylePreset.SoundEffect));
        editor.SetElementText(panelId, index, "WHAM");
        editor.SelectElement(panelId, index);
        Dispatcher.UIThread.RunJobs();
        TextElement Text() => (TextElement)editor.Working.Panels[panelId].Elements[index];
        var dot = Assert.NotNull(editor.TextBendHandle);
        var box = Text().Bounds;

        window.MouseDown(At(window, canvas, dot), MouseButton.Left);
        window.MouseMove(At(window, canvas, new Point2D(dot.X, dot.Y - 4)));
        window.MouseMove(At(window, canvas, new Point2D(dot.X, dot.Y - 12)));
        window.MouseUp(At(window, canvas, new Point2D(dot.X, dot.Y - 12)), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(12 / box.Width, Text().Style.Bend, 2);
        Assert.Equal(box, Text().Bounds); // bent, not moved
        window.History.Undo();
        Assert.Equal(0, Text().Style.Bend);
    }

    [Fact]
    public void Right_clicking_a_bubble_offers_every_style_by_name_and_joining()
    {
        var (window, editor, panelId, bounds) = OpenRibbon();
        var canvas = window.GetVisualDescendants().OfType<PageCanvasControl>().First();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.3));
        var box = AnchorRing.BoundingBox(Bubbles(editor, panelId)[0].Shape.Anchors);

        var items = canvas.ContextMenuItems(new Point2D(box.MidX, box.MidY)).OfType<MenuItem>().ToList();

        var styles = items.Single(i => i.Header as string == "Style").ItemsSource!.OfType<MenuItem>().ToList();
        Assert.Equal(BubbleStylePresets.All.Select(BubbleStylePresets.Name), styles.Select(s => s.Header as string));
        Assert.All(styles, s => Assert.False(string.IsNullOrWhiteSpace(ToolTip.GetTip(s) as string)));
        Assert.DoesNotContain(items, i => i.Header as string == "Separate from joined bubbles");

        items.Single(i => i.Header as string == "Add joined bubble").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, Bubbles(editor, panelId).Count);

        var second = AnchorRing.BoundingBox(Bubbles(editor, panelId)[1].Shape.Anchors);
        Assert.Contains(canvas.ContextMenuItems(new Point2D(second.MidX, second.MidY)).OfType<MenuItem>(), i => i.Header as string == "Separate from joined bubbles");
    }

    [Fact]
    public void The_Layers_pane_says_which_bubbles_are_joined()
    {
        var (window, editor, panelId, bounds) = OpenRibbon();
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.3));
        editor.AddJoinedBubble(panelId, 0);
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.Top + bounds.Height * 0.8));
        Dispatcher.UIThread.RunJobs();

        var layers = window.GetVisualDescendants().OfType<LayersView>().Single();
        var names = ((LayersViewModel)layers.DataContext!).Rows.Where(r => r.Kind == LayerRowKind.Bubble).Select(r => r.Label).ToList();

        Assert.Equal(2, names.Count(n => n == "Speech bubble, joined"));
        Assert.Equal(1, names.Count(n => n == "Speech bubble"));
    }
}

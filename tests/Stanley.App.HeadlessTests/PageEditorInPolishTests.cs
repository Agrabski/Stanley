using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.Localization;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The page editor in Polish (docs/localisation.md): its ribbon tabs, its inspector and toolbar in the canvas
/// layout, the Layers pane, the right-click menus' words and the status bar's hint. With
/// <c>STANLEY_SNAPSHOTS</c> naming a folder it also saves a picture of each, to look the layout over by eye.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class PageEditorInPolishTests
{
    private static IEnumerable<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "");

    private static void Snapshot(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("STANLEY_SNAPSHOTS") is not { Length: > 0 } folder)
            return;
        Dispatcher.UIThread.RunJobs();
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"));
    }

    private static int PlaceCharacter(MainWindow window, PanelId panelId)
    {
        var created = window.ViewModel.Characters!.CreateCharacter();
        var index = window.Editor.InsertCharacter(created.Id, panelId);
        Dispatcher.UIThread.RunJobs();
        return index;
    }

    private static int DrawRectangle(PageEditorViewModel editor, PanelId panelId)
    {
        editor.Tool = PageEditorTool.Rectangle;
        editor.BeginDrawShape(panelId);
        var bounds = editor.PanelBounds(panelId);
        editor.UpdateDrawShape(new Point2D(bounds.Left + 10, bounds.Top + 10), new Point2D(bounds.Left + 30, bounds.Top + 22));
        var index = editor.CommitDrawShape();
        Dispatcher.UIThread.RunJobs();
        return index;
    }

    /// <summary>Selects one thing of each kind in turn, calling <paramref name="look"/> with a name for it once the UI has caught up.</summary>
    private static void WalkSelections(MainWindow window, Action<string> look)
    {
        var editor = window.Editor;
        var panelId = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panelId);

        look("page");
        editor.Select(panelId);
        Dispatcher.UIThread.RunJobs();
        look("panel");
        editor.CreateBubble(panelId, new Point2D(bounds.MidX, bounds.MidY));
        Dispatcher.UIThread.RunJobs();
        look("bubble");
        PlaceCharacter(window, panelId);
        look("character");
        DrawRectangle(editor, panelId);
        look("shape");
        editor.Select(panelId);
        editor.InsertText(Stanley.Editing.TextStylePreset.Caption);
        Dispatcher.UIThread.RunJobs();
        look("text");
        editor.Select(panelId);
        editor.InsertSpeedLines();
        Dispatcher.UIThread.RunJobs();
        look("speedlines");
    }

    [Fact]
    public void The_ribbon_and_the_status_hint_read_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        TabItem Tab(string name) => ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == name);
        void Show(string tab)
        {
            ribbon.TabControl.SelectedItem = Tab(tab);
            Dispatcher.UIThread.RunJobs();
            Snapshot(window, "pl-page-ribbon-" + tab.ToLowerInvariant());
        }

        Assert.Equal(["Narzędzia główne", "Wstawianie", "Układ", "Widok"],
            ribbon.TabControl.Items.OfType<TabItem>().Where(t => t.IsVisible).Select(t => t.Header as string));
        Assert.StartsWith("Wybierz układ strony na wstążce", window.Editor.Hint);
        Assert.Equal("Strona 1", window.Editor.TabName);

        var homeTexts = Texts(ribbon).ToList();
        Assert.Contains("Schowek", homeTexts);
        Assert.Contains("Wklej", homeTexts);
        Assert.DoesNotContain("Clipboard", homeTexts);
        Assert.DoesNotContain("Paste", homeTexts);

        foreach (var tab in new[] { "HomeTab", "InsertTab", "LayoutTab", "ViewTab" })
            Show(tab);

        WalkSelections(window, what =>
        {
            var contextual = what switch
            {
                "panel" => "PanelTab",
                "bubble" => "BubbleTab",
                "character" => "CharacterTab",
                "shape" => "ShapeTab",
                "text" => "TextTab",
                "speedlines" => "SpeedLinesTab",
                _ => null
            };
            if (contextual is null)
                return;
            Assert.True(Tab(contextual).IsVisible);
            Show(contextual);
            if (what == "bubble")
            {
                Assert.Contains("Dodaj ogonek", ribbon.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string));
                Assert.StartsWith("Przeciągnij, aby przesunąć dymek", window.Editor.Hint);
            }
        });
        Show("HomeTab");
        window.Close();
    }

    [Fact]
    public void The_canvas_layouts_toolbar_inspector_and_Layers_pane_read_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open();
        var titles = new List<string>();

        Assert.StartsWith("Wybierz układ strony w inspektorze", window.Editor.Hint);
        WalkSelections(window, what =>
        {
            titles.Add(PageInspector.TitleFor(window.Editor));
            Snapshot(window, "pl-page-canvas-" + what);
        });

        Assert.Equal("Strona", titles[0]);
        Assert.Equal("Kadr", titles[1]);
        Assert.Equal("Dymek", titles[2]);
        Assert.Equal("Kształt", titles[4]);
        Assert.Equal("Tekst", titles[5]);
        Assert.Equal("Linie ruchu", titles[6]);
        Assert.Equal("Usuń ten tekst", ArrangeSection.DeleteTip(SelectText(window)));

        var inspector = Texts(CanvasLayoutHarness.InspectorColumn(window)).ToList();
        Assert.DoesNotContain("Rotate", inspector);
        Assert.Contains("Obróć", inspector);

        var layers = window.GetVisualDescendants().OfType<LayersView>().First();
        var rows = ((LayersViewModel)layers.DataContext!).Rows;
        Assert.Equal("Kadr 1", rows[0].Label);
        Assert.Contains(rows, row => row.Label == "Dymek mowy");
        Assert.Contains(rows, row => row.Label == "Tło");
        window.Close();
    }

    private static PageEditorViewModel SelectText(MainWindow window)
    {
        var editor = window.Editor;
        var panelId = editor.Working.PanelOrder[0];
        var index = editor.Working.Panels[panelId].Elements.ToList().FindIndex(e => e is Stanley.ProjectModel.Issues.TextElement);
        editor.SelectElement(panelId, index);
        Dispatcher.UIThread.RunJobs();
        return editor;
    }
}

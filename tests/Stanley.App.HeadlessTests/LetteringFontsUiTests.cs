using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.EditorFramework;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.Rendering;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The fonts Stanley ships with and the ones a comic carries (docs/lettering-fonts.md), in the
/// window: the font box's headings in both layouts, Avalonia's own text (the inline editor)
/// drawing in them, and the user being told what happened to a comic's fonts.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class LetteringFontsUiTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-lettering-fonts-ui").FullName;

    public void Dispose()
    {
        ComicFonts.Use(null);
        Directory.Delete(_root, recursive: true);
    }

    private static byte[] FontBytes => BundledFonts.Faces().First(f => f.Family.Name == "Patrick Hand").Data;

    private static InstalledFont Font(FontEmbedding permission = FontEmbedding.Allowed) => new([new FontFile("font-Regular.ttf", FontBytes)], permission);

    /// <summary>A comic saved under the test's folder with one bubble lettered in <paramref name="family"/>, which this "computer" has only if <paramref name="installed"/> says so.</summary>
    private string SavedComic(string name, string family, InstalledFont? installed)
    {
        var project = ComicProject.CreateNew();
        project.Fonts.Installed = _ => installed;
        var page = project.Pages[0];
        var editor = new PageEditorViewModel(new EditorHistory(), page.Bounds, page.Document);
        var panel = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panel);
        var index = editor.CreateBubble(panel, new Point2D(bounds.MidX, bounds.MidY));
        editor.SetBubbleText(panel, index, "Zażółć gęślą jaźń");
        editor.SetBubbleFont(panel, index, family);
        var saved = project.SaveAs(Path.Combine(_root, name), [(page.Id, editor.Working)]);
        project.Fonts.TakeNotes();
        return saved;
    }

    private static ComboBox FontBox(MainWindow window, InterfaceLayout layout)
    {
        if (layout == InterfaceLayout.Canvas)
            return CanvasLayoutHarness.PageInspector(window).GetVisualDescendants().OfType<LetteringRows>().First().Fonts;
        var ribbon = window.RibbonBarControl.GetVisualDescendants().OfType<PageEditorRibbon>().Single();
        ribbon.TabControl.SelectedItem = ribbon.TabControl.Items.OfType<TabItem>().Single(t => t.Name == "BubbleTab");
        Dispatcher.UIThread.RunJobs();
        return ribbon.GetVisualDescendants().OfType<FontGroup>().Single().Fonts;
    }

    private static (PanelId Panel, int Index) NewBubble(MainWindow window)
    {
        var editor = window.Editor;
        var panel = editor.Working.PanelOrder[0];
        var bounds = editor.PanelBounds(panel);
        var index = editor.CreateBubble(panel, new Point2D(bounds.MidX, bounds.MidY));
        editor.SetBubbleText(panel, index, "Zażółć gęślą jaźń!");
        Dispatcher.UIThread.RunJobs();
        return (panel, index);
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public void The_font_box_offers_Stanleys_own_fonts_under_a_heading_and_letters_a_bubble_in_one(InterfaceLayout layout)
    {
        var window = CanvasLayoutHarness.Open(layout: layout);
        var (panel, index) = NewBubble(window);
        var box = FontBox(window, layout);

        // Headings say where each lot comes from; Stanley's own come first, the default at their head.
        var items = box.Items.OfType<FontBoxItem>().ToList();
        Assert.Equal("Comes with Stanley", Assert.IsType<FontHeading>(items[0]).Title);
        Assert.Equal(LetteringFonts.Inter, Assert.IsType<FontChoice>(items[1]).Name);
        Assert.Equal(BundledFonts.Families.Select(f => f.Name), items.Skip(2).Take(BundledFonts.Families.Count).Select(i => ((FontChoice)i).Name));
        Assert.Equal("On this computer", items.OfType<FontHeading>().Last().Title);
        Assert.DoesNotContain(items.OfType<FontHeading>(), h => h.Title == "In this comic"); // a new comic carries none

        var bangers = items.OfType<FontChoice>().Single(c => c.Name == "Bangers");
        box.SelectedItem = bangers;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Bangers", window.Editor.Working.Panels[panel].Bubbles[index].FontFamily);
        Assert.Same(bangers, box.SelectedItem);

        // A heading is there to be read, not picked.
        box.IsDropDownOpen = true;
        Dispatcher.UIThread.RunJobs();
        LookTabTests.Snapshot(window, $"lettering-fonts-box-{layout}");
        var heading = Assert.IsType<ComboBoxItem>(box.ContainerFromIndex(0));
        Assert.False(heading.IsEnabled);
        Assert.True(Assert.IsType<ComboBoxItem>(box.ContainerFromIndex(1)).IsEnabled);
        box.SelectedItem = items[0];
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("Bangers", window.Editor.Working.Panels[panel].Bubbles[index].FontFamily);
        box.IsDropDownOpen = false;
        Dispatcher.UIThread.RunJobs();

        // Typing in the bubble is in the same face the page draws: Avalonia has the font too.
        var view = window.GetVisualDescendants().OfType<PageEditorView>().Single();
        window.Editor.EditTextCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(view.TextEditor.IsVisible);
        Assert.Equal("Bangers", view.TextEditor.FontFamily.Name);
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(view.TextEditor.FontFamily), out var face));
        Assert.Equal("Bangers", face.FamilyName);
        LookTabTests.Snapshot(window, $"lettering-fonts-editing-{layout}");
    }

    [Fact]
    public void Every_bundled_font_is_one_Avalonia_can_draw_the_previews_and_the_inline_editor_in()
    {
        CanvasLayoutHarness.Open();

        foreach (var family in BundledFonts.Families)
        {
            Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(LetteringFonts.AvaloniaFamily(family.Name)), out var face), family.Name);
            Assert.Equal(family.Name, face.FamilyName);
        }
    }

    [Fact]
    public async Task Opening_a_comic_lettered_in_a_font_that_is_nowhere_says_which()
    {
        const string family = "Stanley Test Lost Ui 4eb";
        var folder = SavedComic("lost", family, installed: null);
        var window = CanvasLayoutHarness.Open();
        var vm = window.ViewModel;

        await vm.OpenAsync(folder);
        Dispatcher.UIThread.RunJobs();

        Assert.True(vm.IsMessageProblem);
        Assert.Contains($"\"{family}\"", vm.Message, StringComparison.Ordinal);
        Assert.Contains("isn't on this computer or kept with the comic", vm.Message, StringComparison.Ordinal);
        Assert.False(vm.IsBackstageOpen); // said over the page, which is open and usable
        LookTabTests.Snapshot(window, "lettering-fonts-missing");
    }

    [Fact]
    public async Task A_comic_that_carries_its_font_opens_lettered_in_it_and_offers_it_in_the_font_box()
    {
        const string family = "Stanley Test Carried Ui 5fc";
        var folder = SavedComic("carried", family, Font());
        Assert.False(Lettering.IsAvailable(family)); // not on this computer
        var window = CanvasLayoutHarness.Open();
        var vm = window.ViewModel;

        await vm.OpenAsync(folder);
        Dispatcher.UIThread.RunJobs();

        Assert.Null(vm.Message);
        Assert.True(Lettering.IsFromComic(family));
        window.Editor.Select(window.Editor.Working.PanelOrder[0], 0);
        Dispatcher.UIThread.RunJobs();
        var box = FontBox(window, InterfaceLayout.Canvas);
        var items = box.Items.OfType<FontBoxItem>().ToList();
        var heading = items.FindIndex(i => i is FontHeading { Title: "In this comic" });
        Assert.True(heading > 0);
        Assert.Equal(family, Assert.IsType<FontChoice>(items[heading + 1]).Name);
        Assert.Same(items[heading + 1], box.SelectedItem);
        Assert.Null(window.Editor.FontPlaceholder);

        // Avalonia's text has the comic's copy too, under the name the font gives itself.
        Assert.True(FontManager.Current.TryGetGlyphTypeface(new Typeface(LetteringFonts.AvaloniaFamily(family)), out var face));
        Assert.Equal("Patrick Hand", face.FamilyName);
        LookTabTests.Snapshot(window, "lettering-fonts-carried");
    }

    [Fact]
    public async Task Saving_says_when_a_font_went_into_the_comic_and_when_one_may_not()
    {
        const string allowed = "Stanley Test Kept Ui 6ad", restricted = "Stanley Test Restricted Ui 7be";
        var folder = SavedComic("saving", "Bangers", installed: null);
        var window = CanvasLayoutHarness.Open();
        var vm = window.ViewModel;
        await vm.OpenAsync(folder);
        Dispatcher.UIThread.RunJobs();
        vm.Project!.Fonts.Installed = f => f == allowed ? Font() : f == restricted ? Font(FontEmbedding.Restricted) : null;
        var panel = window.Editor.Working.PanelOrder[0];

        window.Editor.SetBubbleFont(panel, 0, allowed);
        Assert.True(await vm.SaveAsync());

        Assert.False(vm.IsMessageProblem);
        Assert.Contains($"\"{allowed}\" is now kept with the comic", vm.Message, StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(Path.Combine(folder, "fonts", allowed)));

        window.Editor.SetBubbleFont(panel, 0, restricted);
        Assert.True(await vm.SaveAsync());

        Assert.True(vm.IsMessageProblem);
        Assert.Contains($"\"{restricted}\" isn't kept with the comic", vm.Message, StringComparison.Ordinal);
        Assert.Contains("doesn't allow copies", vm.Message, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(folder, "fonts", restricted)));
        Assert.False(vm.IsBackstageOpen);
    }
}

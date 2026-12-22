using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.Editors.Tests;

/// <summary>#36: a page is "Page 3", by its place, until it's given a name of its own.</summary>
public sealed class PageNameTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-page-name-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void A_name_stays_with_its_page_wherever_it_moves_and_the_automatic_one_follows_the_order()
    {
        var navigator = PageEditorHost.CreateWorkspace(ComicProject.CreateNew()).Navigator;
        var first = navigator.CurrentPage;
        var second = navigator.AddPageAfter(first);

        first.Editor.TabName = "  The chase ";
        Assert.Equal("The chase", first.Editor.Title);
        first.Editor.TabName = " ";
        Assert.Equal("The chase", first.Editor.Title);

        navigator.MovePage(0, 1);
        Assert.Equal("The chase", first.Editor.Title);
        Assert.Equal("2 · The chase", first.Caption);
        Assert.Equal("Page 1", second.Editor.Title);

        // Typing the automatic name goes back to it.
        first.Editor.TabName = "Page 2";
        navigator.MovePage(1, 0);
        Assert.Equal("Page 1", first.Editor.Title);
    }

    [Fact]
    public void Laying_the_page_out_again_keeps_its_name_and_a_copy_starts_without_one()
    {
        var navigator = PageEditorHost.CreateWorkspace(ComicProject.CreateNew()).Navigator;
        var page = navigator.CurrentPage;
        page.Editor.TabName = "The chase";

        page.Editor.ApplyLayoutPreset(Stanley.Editing.PanelLayoutPresets.All[^1]);
        page.Editor.DeletePanel(page.Editor.Working.PanelOrder[0]);
        Assert.Equal("The chase", page.Editor.Title);

        Assert.Equal("Page 2", navigator.DuplicatePage(page).Editor.Title);
    }

    [Fact]
    public void A_title_page_laid_out_again_is_still_the_title_page()
    {
        var navigator = PageEditorHost.CreateWorkspace(ComicProject.CreateNew()).Navigator;
        var title = navigator.InsertTitlePage(Stanley.Editing.TitlePageDesign.Cover);

        title.Editor.DeletePanel(title.Editor.Working.PanelOrder[0]);

        Assert.True(title.Editor.Committed.IsTitlePage);
        Assert.Equal("Title", title.Caption);
    }

    [Fact]
    public void Names_are_saved_with_the_comic_and_an_unnamed_page_writes_none()
    {
        var project = ComicProject.CreateNew();
        var navigator = PageEditorHost.CreateWorkspace(project).Navigator;
        var title = navigator.InsertTitlePage(Stanley.Editing.TitlePageDesign.Cover);
        title.Editor.TabName = "Cover";
        navigator.Pages[1].Editor.TabName = "The chase";
        navigator.AddPageAfter(navigator.Pages[1]);

        var folder = project.SaveAs(_root, navigator.Snapshot());

        var reopened = PageEditorHost.CreateWorkspace(ComicProject.Open(folder)).Navigator;
        Assert.Equal(["Cover", "The chase", "Page 3"], reopened.Pages.Select(p => p.Editor.Title));

        var unnamed = ProjectJson.Serialize(new Page(PageId.New(), "Page 3", null, []));
        Assert.DoesNotContain("\"name\"", unnamed, StringComparison.OrdinalIgnoreCase);
    }
}

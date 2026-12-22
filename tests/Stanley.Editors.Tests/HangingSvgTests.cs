using System.Text;
using SkiaSharp;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.Rendering;

namespace Stanley.Editors.Tests;

/// <summary>SVGs that would hang the reader or crash Stanley, however they come in: imported, or lying in a comic's folder (docs/sticker-system.md §6.5).</summary>
public sealed class HangingSvgTests : IDisposable
{
    private const int Hangs = 60_000;

    private readonly string _root = Directory.CreateTempSubdirectory("stanley-hanging-svg-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static string Doc(string body) => $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">{body}</svg>""";

    private static readonly string Loop = Doc("""<g id="a"><rect width="9" height="9"/><use href="#a"/></g>""");
    private static readonly string Deep = Doc(string.Concat(Enumerable.Repeat("<g>", 20_000)) + string.Concat(Enumerable.Repeat("</g>", 20_000)));
    private static readonly string Doubling = Doc("""<g><g id="l0"><rect width="9" height="9"/></g>""" + string.Concat(Enumerable.Range(0, 45).Select(n => $"""<g id="l{n + 1}"><use href="#l{n}"/></g>""")) + "</g>");

    public static TheoryData<string> Bad => [Loop, Deep, Doubling];

    private static Task Run(Action work) => Task.Factory.StartNew(work, TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    [Theory(Timeout = Hangs)]
    [MemberData(nameof(Bad), DisableDiscoveryEnumeration = true)]
    public Task Imported_it_is_refused_with_one_message_and_nothing_is_added(string svg) => Run(() =>
    {
        var project = ComicProject.CreateNew();
        var history = new EditorHistory();
        var pictures = new PictureLibrary(project.Pictures);
        var page = new PageNavigatorViewModel(history, project.Pages, pictures: pictures).CurrentPage.Editor;
        foreach (var background in new[] { false, true })
        {
            Assert.False(page.ImportPicture(new PictureImportRequest(page.Working.PanelOrder[0], background), "odd.svg", Encoding.UTF8.GetBytes(svg)));
            Assert.Equal("Couldn't import odd.svg: it can't be used, because it refers to itself or is far too complicated.", page.LastError);
        }
        Assert.Empty(pictures.Files);
        Assert.False(history.CanUndo);

        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        session.Characters.NewShapeCharacterCommand.Execute(null);
        var editor = session.Characters.Items.Single().Editor;
        var before = editor.Working;
        Assert.False(editor.ImportArt(StickerSlots.Accessory, "odd.svg", ArtFile.Svg(svg)));
        Assert.Contains("odd.svg: it can't be used", editor.Hint, StringComparison.Ordinal);
        Assert.False(editor.ImportTile("top", "odd.svg", ArtFile.Svg(svg), texture: false));
        Assert.Contains("odd.svg: it can't be used", editor.Hint, StringComparison.Ordinal);
        Assert.False(editor.ImportShape(ModulePart.Head, null, "odd.svg", ArtFile.Svg(svg)));
        Assert.Contains("odd.svg: it can't be used", editor.Hint, StringComparison.Ordinal);
        Assert.Same(before, editor.Working);
    });

    [Fact(Timeout = Hangs)]
    public async Task A_picture_is_read_before_it_is_imported_and_the_status_bar_says_so()
    {
        var project = ComicProject.CreateNew();
        var history = new EditorHistory();
        var page = new PageNavigatorViewModel(history, project.Pages, pictures: new PictureLibrary(project.Pictures)).CurrentPage.Editor;
        var request = new PictureImportRequest(page.Working.PanelOrder[0], AsBackground: false);
        var hints = new List<string>();
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(page.Hint))
                hints.Add(page.Hint);
        };

        Assert.False(await page.ImportPictureAsync(request, "odd.svg", Encoding.UTF8.GetBytes(Loop)));
        Assert.Contains("odd.svg: it can't be used", page.LastError, StringComparison.Ordinal);
        Assert.False(history.CanUndo);
        Assert.Equal("Reading odd.svg…", hints[0]);
        Assert.DoesNotContain("Reading", page.Hint, StringComparison.Ordinal);

        Assert.True(await page.ImportPictureAsync(request, "good.svg", Encoding.UTF8.GetBytes(Doc("""<rect width="9" height="9"/>"""))));
        Assert.Single(page.Working.Panels[request.Panel].Elements);
        history.Undo();
        Assert.Empty(page.Working.Panels[request.Panel].Elements);
        Assert.False(history.CanUndo);
    }

    [Theory(Timeout = Hangs)]
    [MemberData(nameof(Bad), DisableDiscoveryEnumeration = true)]
    public Task A_comic_with_it_opens_draws_and_keeps_the_file_as_it_is(string svg) => Run(() =>
    {
        // A comic using a picture, a background, a sticker and a pattern tile...
        var project = ComicProject.CreateNew();
        var session = PageEditorHost.CreateWorkspace(project);
        var page = session.Navigator.CurrentPage.Editor;
        var panel = page.Working.PanelOrder[0];
        var good = ArtFile.Svg(Doc("""<rect width="9" height="9" fill="#00f"/>"""));
        Assert.True(page.ImportPicture(new PictureImportRequest(panel, AsBackground: true), "good.svg", good));
        Assert.True(page.ImportPicture(new PictureImportRequest(panel, AsBackground: false), "good.svg", good));
        var created = session.Characters.CreateCharacter();
        var character = session.Characters.Items.Single(i => i.Id == created.Id).Editor;
        character.WearCommand.Execute(character.Gallery(StickerSlots.Top).Choices.Single(c => c.Label == "T-shirt"));
        Assert.True(character.ImportTile("top", "mine.svg", good, texture: false));
        Assert.True(character.ImportArt(StickerSlots.Accessory, "badge.svg", good));
        var folder = project.SaveAs(Path.Combine(_root, "Comic"), session.Navigator.Snapshot(), null, session.Characters.Snapshot(), pictures: session.Pictures.Files);

        // ...in which someone changed them all.
        var files = Directory.EnumerateFiles(folder, "*.svg", SearchOption.AllDirectories).Where(f => File.ReadAllText(f) == good.Text).ToList();
        Assert.Equal(3, files.Count);
        foreach (var file in files)
            File.WriteAllText(file, svg);

        var opened = ComicProject.Open(folder);
        var characters = opened.Characters.ToDictionary(c => c.Id);
        using var bitmap = new SKBitmap(210, 297);
        using (var canvas = new SKCanvas(bitmap))
        {
            foreach (var p in opened.Pages)
                PageRenderer.Draw(canvas, new Rect2D(0, 0, 210, 297), p.Document.PanelOrder.Select(id => p.Document.Panels[id]), characters: characters, pictures: opened.Pictures);
            foreach (var c in opened.Characters)
                CharacterRenderers.Default.Draw(canvas, c, new CharacterPlacement(new Point2D(100, 200), 150, Mirrored: false), 1, ViewAngle.Front);
        }
        Assert.Contains(bitmap.Pixels, p => p == new SKColor(0xE5, 0xE7, 0xE9)); // the box of a missing picture

        var again = PageEditorHost.CreateWorkspace(opened);
        opened.Save(again.Navigator.Snapshot(), characters: again.Characters.Snapshot(), pictures: again.Pictures.Files);
        Assert.All(files, f => Assert.Equal(svg, File.ReadAllText(f)));
    });

    [Fact(Timeout = Hangs)]
    public Task A_sticker_of_thousands_of_dots_is_worn_without_a_wait_of_minutes() => Run(() =>
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        var created = session.Characters.CreateCharacter();
        var editor = session.Characters.Items.Single(i => i.Id == created.Id).Editor;
        var random = new Random(1);
        var dots = Doc(string.Concat(Enumerable.Range(0, 3000).Select(_ => $"""<circle cx="{random.Next(1, 9)}.{random.Next(10)}" cy="{random.Next(1, 9)}.{random.Next(10)}" r="0.5" fill="#f00"/>""")));
        Assert.True(editor.ImportArt(StickerSlots.Accessory, "dots.svg", ArtFile.Svg(dots)));
        using var bitmap = new SKBitmap(200, 300);
        using var canvas = new SKCanvas(bitmap);
        CharacterRenderers.Default.Draw(canvas, editor.Working, new CharacterPlacement(new Point2D(100, 280), 250, Mirrored: false), 1, ViewAngle.Front);
        Assert.Contains(new SKColor(0xFF, 0, 0), bitmap.Pixels);
    });

    [Fact(Timeout = Hangs)]
    public Task A_shared_file_with_one_the_rules_for_strangers_let_by_is_refused() => Run(() =>
    {
        Assert.Null(SharedSvg.Problem(Doubling));
        var art = ArtFile.Svg(Doubling);
        var name = ProjectModel.Storage.IssueArt.NameFor(art, "svg");
        var group = new ObjectGroup(ProjectModel.Ids.ObjectGroupId.New(), "Odd", [new PictureElement(ProjectModel.Ids.ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name)]) { ArtFiles = new Dictionary<string, ArtFile> { [name] = art } };
        var path = Path.Combine(_root, "odd.stpack");
        File.WriteAllBytes(path, AssetShareFile.Pack(new SharedAssets([], [group], []), "1.0"));
        Assert.Contains("can't be read", Assert.Throws<ShareFileException>(() => AssetSharing.Read(path)).Reason, StringComparison.Ordinal);
    });
}

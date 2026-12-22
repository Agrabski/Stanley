using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;

namespace Stanley.Editors.Tests;

/// <summary>What File › Export and <c>stanley export</c> both write (docs/export.md).</summary>
public sealed class ComicExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-export-tests-" + Guid.NewGuid().ToString("N"));

    public ComicExportTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string At(string name) => Path.Combine(_root, name);

    /// <summary>A comic of <paramref name="pageCount"/> small blank pages (100 × 150 mm), numbered at the bottom.</summary>
    private static ExportSource Comic(int pageCount, int? exportWidthPx = null, string issueTitle = "") =>
        new("Moon Pie", "2", issueTitle,
            Enumerable.Range(0, pageCount).Select(i => new ExportPage(new Rect2D(0, 0, 100, 150), new PageDocument([], new Dictionary<ProjectModel.Ids.PanelId, Panel>()),
                new PageFolio((i + 1).ToString(), PageNumberPosition.BottomCenter, i % 2 == 0))).ToList(),
            PageArt.None, exportWidthPx);

    private static ExportResult Export(ExportSource source, ExportOptions options, string path, IProgress<ExportProgress>? progress = null) =>
        ComicExport.Run(source, options, path, progress, TestContext.Current.CancellationToken);

    private static (int Width, int Height) SizeOf(string path)
    {
        using var image = SkiaSharp.SKBitmap.Decode(path);
        return (image.Width, image.Height);
    }

    [Fact]
    public void Pdf_HoldsEveryPage_OrJustTheOnesAsked()
    {
        var all = Export(Comic(5), new ExportOptions(), At("all.pdf"));
        var some = Export(Comic(5), new ExportOptions(ExportKind.Pdf, [0, 1, 2, 4]), At("some.pdf"));

        Assert.Equal(new ExportResult(At("all.pdf"), false, 5), all);
        Assert.Contains("/Count 5", Encoding.ASCII.GetString(File.ReadAllBytes(all.Path)), StringComparison.Ordinal);
        Assert.Equal(4, some.PageCount);
        Assert.Contains("/Count 4", Encoding.ASCII.GetString(File.ReadAllBytes(some.Path)), StringComparison.Ordinal);
        Assert.Equal(["all.pdf", "some.pdf"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName).Order()); // no .part left behind
    }

    [Fact]
    public void Images_GoIntoAFolder_NumberedAsInTheComic_AndZeroPaddedSoTheySort()
    {
        var result = Export(Comic(12), new ExportOptions(ExportKind.Images, [0, 1, 9, 11], Dpi: 96), At("pages"));

        Assert.Equal(new ExportResult(At("pages"), true, 4), result);
        var files = Directory.EnumerateFiles(result.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(["page-001.png", "page-002.png", "page-010.png", "page-012.png"], files);
        Assert.Equal((378, 567), SizeOf(Path.Combine(result.Path, "page-010.png"))); // 100 × 150 mm at 96 dpi
        Assert.Equal("page-0007.jpg", ComicExport.PageFileName(6, 1200, PageImageFormat.Jpeg));
    }

    [Theory]
    [InlineData(PageImageFormat.Jpeg, "jpg")]
    [InlineData(PageImageFormat.WebP, "webp")]
    public void Images_CanBeJpegOrWebP(PageImageFormat format, string extension)
    {
        var result = Export(Comic(2), new ExportOptions(ExportKind.Images, Dpi: 96, Image: format), At("pages"));

        Assert.Equal([$"page-001.{extension}", $"page-002.{extension}"], Directory.EnumerateFiles(result.Path).Select(Path.GetFileName).Order());
        Assert.Equal(format, PageImages.FormatOf(Directory.EnumerateFiles(result.Path).First()));
        Assert.Equal((378, 567), SizeOf(Path.Combine(result.Path, $"page-001.{extension}")));
    }

    [Fact]
    public void OnePage_CanBeOnePictureFile_ButSeveralCant()
    {
        var one = Export(Comic(3), new ExportOptions(ExportKind.Images, [1], Dpi: 96), At("second.png"));

        Assert.Equal(new ExportResult(At("second.png"), false, 1), one);
        Assert.True(File.Exists(one.Path));
        var problem = Assert.Throws<ArgumentException>(() => Export(Comic(3), new ExportOptions(ExportKind.Images, Dpi: 96), At("all.png")));
        Assert.Contains("3 pages can't go into one picture file", problem.Message, StringComparison.Ordinal);
        Assert.False(ComicExport.WritesFolder(new ExportOptions(ExportKind.Images, [1]), 3));
        Assert.True(ComicExport.WritesFolder(new ExportOptions(ExportKind.Images), 3));
        Assert.False(ComicExport.WritesFolder(new ExportOptions(ExportKind.Cbz), 3));
    }

    [Fact]
    public void TheDpi_SetsThePictureSize_PrintQualityUnlessChosen()
    {
        var comic = Comic(1);

        Assert.Equal((1181, 1772), ComicExport.PixelSize(comic, new ExportOptions(ExportKind.Images)));
        Assert.Equal((2362, 3543), ComicExport.PixelSize(comic, new ExportOptions(ExportKind.Images, Dpi: 600)));
        Export(comic, new ExportOptions(ExportKind.Images, [0], Dpi: 150), At("page.png"));
        Assert.Equal((591, 886), SizeOf(At("page.png")));
        Assert.Equal([96, 150, 300, 600], ExportQuality.All.Select(q => q.Dpi));
        Assert.Equal("Print (300 dpi)", ExportQuality.Print.ToString());
    }

    [Fact]
    public void AWebcomicsOwnPixelWidth_IsHonoured_UntilADpiIsChosen()
    {
        var webcomic = Comic(2, exportWidthPx: 800);

        Export(webcomic, new ExportOptions(ExportKind.Images), At("own"));
        Export(webcomic, new ExportOptions(ExportKind.Images, Dpi: 96), At("chosen"));
        Export(webcomic, new ExportOptions(ExportKind.Strip), At("strip.png"));

        Assert.Equal((800, 1200), SizeOf(Path.Combine(At("own"), "page-001.png")));
        Assert.Equal((378, 567), SizeOf(Path.Combine(At("chosen"), "page-001.png")));
        Assert.Equal((800, 2400), SizeOf(At("strip.png")));
    }

    [Fact]
    public void Cbz_IsAZipOfThePagePictures_WithAComicInfoThatNamesTheComic()
    {
        var result = Export(Comic(4, issueTitle: "The Long Way Home"), new ExportOptions(ExportKind.Cbz, [0, 2, 3], Dpi: 96), At("moon.cbz"));

        Assert.Equal(new ExportResult(At("moon.cbz"), false, 3), result);
        using var zip = ZipFile.OpenRead(result.Path);
        Assert.Equal(["page-001.png", "page-003.png", "page-004.png", "ComicInfo.xml"], zip.Entries.Select(e => e.FullName));
        using (var page = zip.GetEntry("page-003.png")!.Open())
        using (var bytes = new MemoryStream())
        {
            page.CopyTo(bytes);
            using var image = SkiaSharp.SKBitmap.Decode(bytes.ToArray());
            Assert.Equal((378, 567), (image.Width, image.Height));
        }
        using var info = zip.GetEntry(ComicExport.ComicInfoName)!.Open();
        var xml = XDocument.Load(info).Root!;
        Assert.Equal("ComicInfo", xml.Name.LocalName);
        Assert.Equal("Moon Pie", xml.Element("Series")!.Value);
        Assert.Equal("2", xml.Element("Number")!.Value);
        Assert.Equal("The Long Way Home", xml.Element("Title")!.Value);
        Assert.Equal("3", xml.Element("PageCount")!.Value);
    }

    [Fact]
    public void AComicInfo_LeavesOutAnIssueTitleThereIsnt_AndEscapesWhatIsThere()
    {
        var comic = Comic(1) with { Title = "Cats & <Dogs>" };

        Export(comic, new ExportOptions(ExportKind.Cbz, Dpi: 96, Image: PageImageFormat.Jpeg), At("c.cbz"));

        using var zip = ZipFile.OpenRead(At("c.cbz"));
        Assert.Equal(["page-001.jpg", "ComicInfo.xml"], zip.Entries.Select(e => e.FullName));
        using var info = zip.GetEntry(ComicExport.ComicInfoName)!.Open();
        var xml = XDocument.Load(info).Root!;
        Assert.Equal("Cats & <Dogs>", xml.Element("Series")!.Value);
        Assert.Null(xml.Element("Title"));
    }

    [Fact]
    public void AStrip_IsThePagesAskedFor_AsOneTallPicture()
    {
        var comic = Comic(6);
        var options = new ExportOptions(ExportKind.Strip, [1, 2, 3], Dpi: 96, Image: PageImageFormat.Jpeg);

        var result = Export(comic, options, At("strip.jpg"));

        Assert.Equal(new ExportResult(At("strip.jpg"), false, 3), result);
        Assert.Equal((378, 567 * 3), SizeOf(result.Path));
        Assert.Equal((378, 567 * 3), ComicExport.PixelSize(comic, options));
    }

    [Fact]
    public void AStripTooTallToBeOnePicture_FailsWithItsSize_AndWritesNoFile()
    {
        // 60 pages 150 mm tall at 300 dpi: 106,000 pixels.
        var problem = Assert.Throws<PageImageTooLargeException>(() => Export(Comic(60), new ExportOptions(ExportKind.Strip), At("strip.png")));

        Assert.Contains("The strip would be 1181 × 106320 px", problem.Message, StringComparison.Ordinal);
        Assert.Contains("fewer pages or a lower quality", problem.Message, StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
        // The same pages fit at screen quality, or a few at a time.
        Assert.Equal(60, Export(Comic(60), new ExportOptions(ExportKind.Strip, Dpi: 96), At("strip.png")).PageCount);
    }

    [Fact]
    public void PagesTooBigToMake_AreRefusedBeforeTheFirstIsWritten()
    {
        var big = Comic(3) with { Pages = [.. Comic(2).Pages, new ExportPage(new Rect2D(0, 0, 2000, 3000), new PageDocument([], new Dictionary<ProjectModel.Ids.PanelId, Panel>()))] };

        var folder = Assert.Throws<PageImageTooLargeException>(() => Export(big, new ExportOptions(ExportKind.Images), At("pages")));
        Assert.Contains("Page 3 would be", folder.Message, StringComparison.Ordinal);
        Assert.Throws<PageImageTooLargeException>(() => Export(big, new ExportOptions(ExportKind.Cbz), At("big.cbz")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void OptionsThatMakeNoSense_AreRefused()
    {
        Assert.Contains("no page 4", Assert.Throws<ArgumentException>(() => Export(Comic(3), new ExportOptions(Pages: [3]), At("a.pdf"))).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Export(Comic(3), new ExportOptions(Pages: []), At("a.pdf")));
        Assert.Contains("5 dpi", Assert.Throws<ArgumentException>(() => Export(Comic(3), new ExportOptions(ExportKind.Images, Dpi: 5), At("p"))).Message, StringComparison.Ordinal);
        Assert.Throws<ArgumentException>(() => Export(Comic(3), new ExportOptions(ExportKind.Images, Dpi: 100_000), At("p")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public void Progress_CountsEveryPage_AndCancellingLeavesNoFile_NorSpoilsTheOneThatWasThere()
    {
        var reports = new List<ExportProgress>();
        Export(Comic(3), new ExportOptions(ExportKind.Cbz, Dpi: 96), At("moon.cbz"), new Immediate(reports.Add));
        Assert.Equal([new(0, 3), new(1, 3), new(2, 3), new(3, 3)], reports);
        var before = File.ReadAllBytes(At("moon.cbz"));

        foreach (var kind in Enum.GetValues<ExportKind>())
        {
            using var cancel = new CancellationTokenSource();
            var path = kind == ExportKind.Cbz ? At("moon.cbz") : At("cancelled-" + kind);
            Assert.Throws<OperationCanceledException>(() =>
                ComicExport.Run(Comic(5), new ExportOptions(kind, Dpi: 96), path, new Immediate(p => { if (p.Done == 2) cancel.Cancel(); }), cancel.Token));
            if (kind != ExportKind.Images) // the pictures already written stay in their folder
                Assert.False(File.Exists(path) && kind != ExportKind.Cbz, kind.ToString());
        }
        Assert.Equal(before, File.ReadAllBytes(At("moon.cbz")));
        Assert.DoesNotContain(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories), f => f.EndsWith(".part", StringComparison.Ordinal));
        Assert.Equal(["page-001.png", "page-002.png"], Directory.EnumerateFiles(At("cancelled-Images")).Select(Path.GetFileName).Order());
    }

    private sealed class Immediate(Action<ExportProgress> report) : IProgress<ExportProgress>
    {
        public void Report(ExportProgress value) => report(value);
    }

    /// <summary>
    /// The command line reads the comic from disk and the window from its editors; both must hand
    /// <see cref="ComicExport"/> the same pages, in the same order, with the same numbers.
    /// </summary>
    [Fact]
    public void ASavedComic_ExportsFromDiskExactlyAsFromTheEditor_TitlePageAndPageNumbersIncluded()
    {
        var project = ComicProject.CreateNew();
        var session = PageEditorHost.CreateWorkspace(project);
        var navigator = session.Navigator;
        var first = navigator.CurrentPage.Editor;
        first.SetBubbleText(first.Working.PanelOrder[0], first.CreateBubble(first.Working.PanelOrder[0], new Point2D(60, 60)), "Hello from {title}!");
        navigator.AddPageAfter(navigator.CurrentPage);
        navigator.InsertTitlePage(TitlePageDesign.Cover);
        navigator.SetPageNumbering(new PageNumbering(PageNumberPosition.BottomOuter, StartAt: 5, NumberFirstPage: false));
        var folder = project.SaveAs(Path.Combine(_root, "Saved Comic"), navigator.Snapshot(), navigator.PageNumbering);

        var fromEditor = new ExportSource(project.Title, project.IssueNumber, project.IssueTitle,
            navigator.Pages.Select(p => new ExportPage(p.Editor.PageBounds, p.Editor.Committed, p.Editor.Folio)).ToList(),
            new PageArt(session.Characters.Snapshot().ToDictionary(c => c.Id), navigator.IssueLooks, session.Pictures.Files, project.Fields));
        var fromDisk = ExportSource.From(ComicProject.Open(folder));

        Assert.Equal(3, fromDisk.Pages.Count);
        Assert.True(fromDisk.Pages[0].Document.IsTitlePage);
        Assert.Equal(fromEditor.Pages.Select(p => p.Folio), fromDisk.Pages.Select(p => p.Folio));
        Assert.Equal([null, "6", "7"], fromDisk.Pages.Select(p => p.Folio?.Text));
        Assert.Equal("Saved Comic", fromDisk.Title);

        var options = new ExportOptions(ExportKind.Images, Dpi: 50);
        Export(fromEditor, options, At("editor"));
        Export(fromDisk, options, At("disk"));
        foreach (var name in new[] { "page-001.png", "page-002.png", "page-003.png" })
            Assert.Equal(File.ReadAllBytes(Path.Combine(At("editor"), name)), File.ReadAllBytes(Path.Combine(At("disk"), name)));
    }
}

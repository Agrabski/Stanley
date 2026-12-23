using System.IO.Compression;
using System.Text;
using Stanley.App.Commands;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel.Geometry;
using Stanley.Rendering;

namespace Stanley.App.Tests;

/// <summary><c>stanley export</c> (docs/export.md): File › Export without a window - or a display.</summary>
[Collection(ConsoleOutput.Name)]
public sealed class ExportCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-export-command-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string At(string name) => Path.Combine(_root, name);

    private static (int ExitCode, string Output, string Error) Run(params string[] args)
    {
        var (originalOut, originalError) = (Console.Out, Console.Error);
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCode = ExportCommand.Build().Parse(args).Invoke();
            return (exitCode, output.ToString().Trim(), error.ToString().Trim());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    /// <summary>A saved comic, "Moon Pie", of <paramref name="pageCount"/> pages, the first with a speech bubble. Returns its folder.</summary>
    private string Comic(int pageCount = 3, Stanley.Editing.ComicTemplate? template = null)
    {
        var project = template is null ? ComicProject.CreateNew() : ComicProject.CreateNew(template);
        var navigator = PageEditorHost.CreateWorkspace(project).Navigator;
        var first = navigator.CurrentPage.Editor;
        first.SetBubbleText(first.Working.PanelOrder[0], first.CreateBubble(first.Working.PanelOrder[0], new Point2D(60, 60)), "Is this {title}?");
        for (var i = 1; i < pageCount; i++)
            navigator.AddPageAfter(navigator.Pages[^1]);
        return project.SaveAs(At("Moon Pie"), navigator.Snapshot());
    }

    private static (int Width, int Height) SizeOf(string path)
    {
        using var image = SkiaSharp.SKBitmap.Decode(path);
        return (image.Width, image.Height);
    }

    [Fact]
    public void WithNothingElseSaid_TheWholeComicIsExportedAsAPdf_AndItsPathPrinted()
    {
        var (exitCode, output, error) = Run(Comic(), "-o", At("out.pdf"));

        Assert.Equal(0, exitCode);
        Assert.Equal("", error);
        Assert.Equal(At("out.pdf"), output);
        Assert.Contains("/Count 3", Encoding.ASCII.GetString(File.ReadAllBytes(At("out.pdf"))), StringComparison.Ordinal);
    }

    [Fact]
    public void AFileNamedWithoutItsExtension_GetsIt()
    {
        var comic = Comic();

        Assert.Equal(At("book.pdf"), Run(comic, "-o", At("book")).Output);
        Assert.Equal(At("book.cbz"), Run(comic, "--format", "cbz", "--dpi", "50", "-o", At("book")).Output);
        Assert.Equal(At("long.png"), Run(comic, "--format", "strip", "--dpi", "50", "-o", At("long")).Output);
    }

    [Fact]
    public void Png_PutsANumberedPictureOfEachPageInAFolder_AtTheDpiAsked()
    {
        var (exitCode, output, _) = Run(Comic(), "--format", "png", "--dpi", "96", "-o", At("pages"));

        Assert.Equal(0, exitCode);
        Assert.Equal(At("pages"), output);
        Assert.Equal(["page-001.png", "page-002.png", "page-003.png"], Directory.EnumerateFiles(At("pages")).Select(Path.GetFileName).Order());
        Assert.Equal((794, 1123), SizeOf(Path.Combine(At("pages"), "page-002.png"))); // A4 at 96 dpi
    }

    [Fact]
    public void Pages_PicksARange_ForEveryFormat()
    {
        var comic = Comic(5);

        Assert.Equal(0, Run(comic, "--pages", "1-2,5", "-o", At("some.pdf")).ExitCode);
        Assert.Equal(0, Run(comic, "--pages", "4-", "-f", "jpg", "--dpi", "50", "-o", At("pages")).ExitCode);
        Assert.Equal(0, Run(comic, "--pages", "2", "-f", "cbz", "--dpi", "50", "-o", At("one.cbz")).ExitCode);
        Assert.Equal(0, Run(comic, "--pages", "1-2", "-f", "strip", "--dpi", "50", "-o", At("strip.png")).ExitCode);

        Assert.Contains("/Count 3", Encoding.ASCII.GetString(File.ReadAllBytes(At("some.pdf"))), StringComparison.Ordinal);
        Assert.Equal(["page-004.jpg", "page-005.jpg"], Directory.EnumerateFiles(At("pages")).Select(Path.GetFileName).Order());
        using (var zip = ZipFile.OpenRead(At("one.cbz")))
            Assert.Equal(["page-002.png", ComicExport.ComicInfoName], zip.Entries.Select(e => e.FullName));
        Assert.Equal((413, 585 * 2), SizeOf(At("strip.png")));
    }

    [Fact]
    public void OnePage_CanBeWrittenAsOnePictureFile_ButSeveralNeedAFolder()
    {
        var comic = Comic();

        Assert.Equal(At("cover.png"), Run(comic, "-f", "png", "--pages", "1", "--dpi", "50", "-o", At("cover.png")).Output);
        Assert.True(File.Exists(At("cover.png")));

        var (exitCode, _, error) = Run(comic, "-f", "png", "--dpi", "50", "-o", At("all.png"));
        Assert.Equal(1, exitCode);
        Assert.Contains("3 pages can't go into one picture file", error, StringComparison.Ordinal);
        Assert.False(File.Exists(At("all.png")));
    }

    [Fact]
    public void Cbz_HoldsThePagesAndAComicInfo_InThePictureKindAsked()
    {
        Assert.Equal(0, Run(Comic(), "-f", "cbz", "--image", "webp", "--dpi", "50", "-o", At("moon.cbz")).ExitCode);

        using var zip = ZipFile.OpenRead(At("moon.cbz"));
        Assert.Equal(["page-001.webp", "page-002.webp", "page-003.webp", "ComicInfo.xml"], zip.Entries.Select(e => e.FullName));
        using var info = new StreamReader(zip.GetEntry("ComicInfo.xml")!.Open());
        var xml = info.ReadToEnd();
        Assert.Contains("<Series>Moon Pie</Series>", xml, StringComparison.Ordinal);
        Assert.Contains("<PageCount>3</PageCount>", xml, StringComparison.Ordinal);
    }

    [Fact]
    public void AStripsFileName_DecidesItsPictureKind_AndAWebcomicKeepsItsOwnWidth()
    {
        var comic = Comic(2, Stanley.Editing.ComicTemplates.All.Single(t => t.Name == "Vertical scroll"));

        Assert.Equal(0, Run(comic, "-f", "strip", "-o", At("episode.jpg")).ExitCode);
        Assert.Equal(0, Run(comic, "-f", "png", "-o", At("pages")).ExitCode);

        Assert.Equal(PageImageFormat.Jpeg, PageImages.FormatOf(At("episode.jpg")));
        using (var codec = SkiaSharp.SKCodec.Create(At("episode.jpg")))
            Assert.Equal(SkiaSharp.SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal((800, 2560), SizeOf(At("episode.jpg")));
        Assert.Equal((800, 1280), SizeOf(Path.Combine(At("pages"), "page-001.png")));
    }

    [Fact]
    public void AStripTooTallToBeOnePicture_FailsSayingSo_AndWritesNothing()
    {
        var (exitCode, output, error) = Run(Comic(40), "-f", "strip", "-o", At("strip.png"));

        Assert.Equal(1, exitCode);
        Assert.Equal("", output);
        Assert.Contains("Couldn't export: The strip would be 2480 × 140320 px", error, StringComparison.Ordinal);
        Assert.Equal(["Moon Pie"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void WhatIsAlreadyThere_IsLeftAlone_UnlessForced()
    {
        var comic = Comic();
        Run(comic, "-o", At("out.pdf"));
        Run(comic, "-f", "png", "--dpi", "50", "--pages", "1", "-o", At("pages"));
        var before = File.ReadAllBytes(At("out.pdf"));

        var file = Run(comic, "--pages", "1", "-o", At("out.pdf"));
        var folder = Run(comic, "-f", "png", "--dpi", "50", "-o", At("pages"));

        Assert.Equal(1, file.ExitCode);
        Assert.Contains("already exists. Pass --force", file.Error, StringComparison.Ordinal);
        Assert.Equal(before, File.ReadAllBytes(At("out.pdf")));
        Assert.Equal(1, folder.ExitCode);
        Assert.Single(Directory.EnumerateFiles(At("pages")));

        Assert.Equal(0, Run(comic, "--pages", "1", "-o", At("out.pdf"), "--force").ExitCode);
        Assert.Equal(0, Run(comic, "-f", "png", "--dpi", "50", "-o", At("pages"), "--force").ExitCode);
        Assert.NotEqual(before, File.ReadAllBytes(At("out.pdf")));
        Assert.Equal(3, Directory.EnumerateFiles(At("pages")).Count());
    }

    [Fact]
    public void WhatCantBeDone_FailsWithExitCodeOne_AndAReason()
    {
        var comic = Comic();

        void Fails(string reason, params string[] args)
        {
            var (exitCode, output, error) = Run(args);
            Assert.Equal(1, exitCode);
            Assert.Equal("", output);
            Assert.Contains(reason, error, StringComparison.Ordinal);
        }

        Fails("isn't a Stanley project", _root, "-o", At("a.pdf"));
        Fails("no page 9", comic, "--pages", "9", "-o", At("a.pdf"));
        Fails("isn't a page number", comic, "--pages", "first", "-o", At("a.pdf"));
        Fails("--dpi must be between", comic, "-f", "png", "--dpi", "0", "-o", At("p"));
        Fails("--dpi must be between", comic, "-f", "png", "--dpi", "99999", "-o", At("p"));
        Fails("No issue with the id or number '7'", comic, "--issue", "7", "-o", At("a.pdf"));
        Assert.NotEqual(0, Run(comic, "--format", "docx", "-o", At("a.docx")).ExitCode);
        Assert.Equal(["Moon Pie"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName));
    }

    [Fact]
    public void Issue_PicksAnotherIssue_ByItsIdOrItsNumber()
    {
        var comic = Comic(3);
        var second = ComicProject.Open(comic).NewIssue(title: "The Long Way Home"); // issue 2: one blank page

        Assert.Equal(0, Run(comic, "--issue", second.Value, "-o", At("by-id.pdf")).ExitCode);
        Assert.Equal(0, Run(comic, "--issue", "2", "-o", At("by-number.pdf")).ExitCode);
        Assert.Equal(0, Run(comic, "--issue", "1", "-o", At("first.pdf")).ExitCode);

        Assert.Contains("/Count 1", Encoding.ASCII.GetString(File.ReadAllBytes(At("by-id.pdf"))), StringComparison.Ordinal);
        Assert.Contains("/Count 1", Encoding.ASCII.GetString(File.ReadAllBytes(At("by-number.pdf"))), StringComparison.Ordinal);
        Assert.Contains("/Count 3", Encoding.ASCII.GetString(File.ReadAllBytes(At("first.pdf"))), StringComparison.Ordinal);
    }

    /// <summary>
    /// The command never starts Avalonia, which is what registers the bundled lettering font for
    /// the window - so it registers it itself, and a page comes out the same from both.
    /// </summary>
    [Fact]
    public async Task ThePagesAreLetteredInTheBundledFont_ExactlyAsTheWindowExportsThem()
    {
        var comic = Comic(1);

        Assert.Equal(0, Run(comic, "-f", "png", "--pages", "1", "--dpi", "72", "-o", At("cli.png")).ExitCode);

        Assert.True(Lettering.IsBundled(LetteringFonts.Inter));
        Assert.Equal(LetteringFonts.Inter, Lettering.DefaultFamily);
        var dialogs = new FakeFileDialogs { ExportPath = At("gui.png") };
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(storePath: null));
        await vm.OpenAsync(comic);
        vm.SelectedExportKind = vm.ExportKinds.Single(k => k.Kind == ExportKind.Images);
        vm.SelectedExportQuality = new ExportQualityChoice("72", 72, "");
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal(File.ReadAllBytes(At("gui.png")), File.ReadAllBytes(At("cli.png")));
    }
}

using System.IO.Compression;
using System.Text;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.Rendering;

namespace Stanley.App.Tests;

/// <summary>File › Export's choices (docs/export.md): what, which pages, what quality - and that the defaults still mean "the whole comic as a PDF".</summary>
public sealed class MainWindowExportTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-vm-export-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileDialogs _dialogs = new();
    private readonly FakeFileLauncher _launcher = new();

    public MainWindowExportTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string At(string name) => Path.Combine(_root, name);

    /// <summary>A window on a new comic of <paramref name="pageCount"/> pages, the last one current.</summary>
    private MainWindowViewModel NewViewModel(int pageCount = 1)
    {
        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(storePath: null), launcher: _launcher);
        for (var i = 1; i < pageCount; i++)
            vm.Navigator!.AddPageCommand.Execute(null);
        return vm;
    }

    private static void Choose(MainWindowViewModel vm, ExportKind kind) => vm.SelectedExportKind = vm.ExportKinds.Single(k => k.Kind == kind);

    private static void ChooseDpi(MainWindowViewModel vm, int dpi) => vm.SelectedExportQuality = vm.ExportQualities.Single(q => q.Dpi == dpi);

    private static (int Width, int Height) SizeOf(string path)
    {
        using var image = SkiaSharp.SKBitmap.Decode(path);
        return (image.Width, image.Height);
    }

    private static string PdfText(string path) => Encoding.ASCII.GetString(File.ReadAllBytes(path));

    [Fact]
    public async Task TheExportButtonAlone_ExportsTheWholeComicAsAPdf()
    {
        var vm = NewViewModel(pageCount: 3);
        vm.ShowBackstage(BackstagePage.Export);
        _dialogs.ExportPath = At("comic.pdf");

        Assert.Equal(ExportKind.Pdf, vm.SelectedExportKind.Kind);
        Assert.True(vm.ExportAllPages);
        Assert.False(vm.ExportMakesPictures);
        Assert.Equal("All (3 pages)", vm.ExportAllPagesText);
        Assert.Equal("This page (3)", vm.ExportCurrentPageText);
        Assert.Equal("All 3 pages, as one PDF file.", vm.ExportSummary);
        Assert.True(vm.ExportCommand.CanExecute(null));

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Contains("/Count 3", PdfText(At("comic.pdf")), StringComparison.Ordinal);
        Assert.Equal(At("comic.pdf"), vm.ExportedPath);
        Assert.False(vm.IsBackstageOpen);
        Assert.False(vm.IsExporting);
        Assert.Null(vm.Message);
    }

    [Fact]
    public async Task ThisPage_AndARange_ApplyToWhateverIsExported()
    {
        var vm = NewViewModel(pageCount: 5);
        _dialogs.ExportPath = At("some.pdf");

        vm.ExportRangeText = "1-2, 5"; // typing picks Pages
        Assert.True(vm.ExportPageRange);
        Assert.False(vm.ExportAllPages);
        Assert.Equal("3 pages (1-2, 5), as one PDF file.", vm.ExportSummary);
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Contains("/Count 3", PdfText(At("some.pdf")), StringComparison.Ordinal);

        vm.ExportCurrentPage = true;
        Assert.False(vm.ExportPageRange);
        Assert.Equal("Page 5, as one PDF file.", vm.ExportSummary);
        _dialogs.ExportPath = At("one.pdf");
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Contains("/Count 1", PdfText(At("one.pdf")), StringComparison.Ordinal);

        vm.ExportAllPages = true;
        Assert.False(vm.ExportCurrentPage);
        Assert.Equal("All 5 pages, as one PDF file.", vm.ExportSummary);
    }

    [Fact]
    public async Task PagesThatMakeNoSense_AreSaidInTheSummary_AndTheButtonWaits()
    {
        var vm = NewViewModel(pageCount: 2);
        _dialogs.ExportPath = At("never.pdf");

        vm.ExportRangeText = "1-9";

        Assert.True(vm.IsExportSummaryProblem);
        Assert.Equal("There's no page 9: the comic has 2 pages.", vm.ExportSummary);
        Assert.False(vm.ExportCommand.CanExecute(null));
        await vm.ExportAsync("pdf"); // the main menu's quick PDF doesn't read the choices
        Assert.True(File.Exists(At("never.pdf")));

        vm.ExportRangeText = "2";
        Assert.False(vm.IsExportSummaryProblem);
        Assert.True(vm.ExportCommand.CanExecute(null));
    }

    [Fact]
    public async Task Pictures_GoIntoANewFolderNamedForTheComic_AtTheQualityChosen_AndTheNoticeOpensIt()
    {
        var vm = NewViewModel(pageCount: 3);
        Choose(vm, ExportKind.Images);
        Assert.True(vm.ExportMakesPictures);
        Assert.Equal(["Screen (96 dpi)", "Web (150 dpi)", "Print (300 dpi)", "Fine print (600 dpi)"], vm.ExportQualities.Select(q => q.Name));
        Assert.Equal(300, vm.SelectedExportQuality.Dpi);
        Assert.Equal("All 3 pages, as numbered pictures in a new folder: 2480 × 3508 px each.", vm.ExportSummary);
        ChooseDpi(vm, 96);
        Assert.Equal("All 3 pages, as numbered pictures in a new folder: 794 × 1123 px each.", vm.ExportSummary);
        Directory.CreateDirectory(At("pages"));
        File.WriteAllText(Path.Combine(At("pages"), "mine.txt"), "something already here");
        _dialogs.Folders.Enqueue(At("pages"));

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(["Untitled comic pages"], _dialogs.SuggestedNames);
        var folder = At("pages (2)"); // never in among other files
        Assert.Equal(folder, vm.ExportedPath);
        Assert.Equal("Exported pages (2)", vm.ExportNoticeText);
        Assert.Equal(["page-001.png", "page-002.png", "page-003.png"], Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order());
        Assert.Equal((794, 1123), SizeOf(Path.Combine(folder, "page-002.png")));

        await vm.OpenExportCommand.ExecuteAsync(null);
        await vm.ShowExportInFolderCommand.ExecuteAsync(null);
        Assert.Equal([folder], _launcher.Opened);
        Assert.Equal([folder], _launcher.Shown);
        Assert.Null(vm.Message);
    }

    [Fact]
    public async Task OnePageAsAPicture_IsOneFile_InThePictureTypeChosen()
    {
        var vm = NewViewModel(pageCount: 2);
        Choose(vm, ExportKind.Images);
        ChooseDpi(vm, 96);
        vm.SelectedExportImageFormat = vm.ExportImageFormats.Single(f => f.Format == PageImageFormat.Jpeg);
        vm.ExportCurrentPage = true;
        Assert.Equal("Page 2, as one picture: 794 × 1123 px.", vm.ExportSummary);
        _dialogs.ExportPath = At("second"); // typed without an extension

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.Equal(At("second.jpg"), vm.ExportedPath);
        using var codec = SkiaSharp.SKCodec.Create(At("second.jpg"));
        Assert.Equal(SkiaSharp.SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
    }

    [Fact]
    public async Task AComicArchive_AndALongStrip_AreOneFileEach()
    {
        var vm = NewViewModel(pageCount: 3);
        vm.DocumentTitle = "Moon Pie";
        Choose(vm, ExportKind.Cbz);
        ChooseDpi(vm, 96);
        Assert.Equal("All 3 pages, in one CBZ file: 794 × 1123 px each.", vm.ExportSummary);
        _dialogs.ExportPath = At("moon.cbz");
        await vm.ExportCommand.ExecuteAsync(null);

        using (var zip = ZipFile.OpenRead(At("moon.cbz")))
        {
            Assert.Equal(["page-001.png", "page-002.png", "page-003.png", "ComicInfo.xml"], zip.Entries.Select(e => e.FullName));
            using var info = new StreamReader(zip.GetEntry("ComicInfo.xml")!.Open());
            Assert.Contains("<Series>Moon Pie</Series>", info.ReadToEnd(), StringComparison.Ordinal);
        }

        Choose(vm, ExportKind.Strip);
        vm.ExportRangeText = "2-3";
        Assert.Equal("2 pages (2-3), as one picture 794 × 2246 px.", vm.ExportSummary);
        _dialogs.ExportPath = At("strip.png");
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal((794, 2246), SizeOf(At("strip.png")));
    }

    [Fact]
    public async Task AStripTooBigToMake_SaysSoOnTheExportPage_AndWritesNothing()
    {
        var vm = NewViewModel(pageCount: 30);
        Choose(vm, ExportKind.Strip);
        _dialogs.ExportPath = At("strip.png");

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.True(vm.IsMessageProblem);
        Assert.Contains("Couldn't export: The strip would be 2480 × 105240 px", vm.Message, StringComparison.Ordinal);
        Assert.True(vm.IsBackstageOpen);
        Assert.Equal(BackstagePage.Export, vm.BackstagePage);
        Assert.False(vm.HasExportNotice);
        Assert.False(vm.IsExporting);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_root));
    }

    [Fact]
    public async Task AWebcomic_OffersItsOwnSizeFirst_AndExportsAtIt()
    {
        var vm = NewViewModel();
        await vm.NewFromTemplateAsync(Stanley.Editing.ComicTemplates.All.Single(t => t.Name == "Vertical scroll"));
        vm.Navigator!.AddPageCommand.Execute(null);
        Choose(vm, ExportKind.Strip);

        Assert.Equal("This comic's size (800 px wide)", vm.ExportQualities[0].Name);
        Assert.Same(vm.ExportQualities[0], vm.SelectedExportQuality);
        Assert.Equal(5, vm.ExportQualities.Count);
        Assert.Equal("All 2 pages, as one picture 800 × 2560 px.", vm.ExportSummary);
        _dialogs.ExportPath = At("episode.png");
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal((800, 2560), SizeOf(At("episode.png")));
    }

    [Fact]
    public async Task AnotherComic_StartsFromTheDefaultsAgain()
    {
        var vm = NewViewModel(pageCount: 2);
        Choose(vm, ExportKind.Cbz);
        ChooseDpi(vm, 96);
        vm.ExportRangeText = "2";
        _dialogs.SaveChangesAnswers.Enqueue(SaveChangesChoice.DontSave);

        await vm.NewAsync(null);

        Assert.Equal(ExportKind.Pdf, vm.SelectedExportKind.Kind);
        Assert.True(vm.ExportAllPages);
        Assert.Equal("", vm.ExportRangeText);
        Assert.Equal(300, vm.SelectedExportQuality.Dpi);
        Assert.Equal("The one page, as one PDF file.", vm.ExportSummary);
    }

    [Fact]
    public async Task ALongExport_RunsInTheBackground_ShowsItsProgress_AndCanBeCancelled()
    {
        var vm = NewViewModel(pageCount: 4);
        Choose(vm, ExportKind.Images);
        ChooseDpi(vm, 96);
        var folder = At("pages");
        _dialogs.Folders.Enqueue(folder);
        var seen = new List<string>();
        var cancelled = false;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainWindowViewModel.ExportProgressText))
                return;
            seen.Add(vm.ExportProgressText);
            // Stop once the first page is written.
            if (!cancelled && vm.ExportProgress >= 0.25)
            {
                cancelled = true;
                Assert.True(vm.IsExporting);
                Assert.False(vm.ExportCommand.CanExecute(null)); // one at a time
                Assert.False(vm.ExportPdfCommand.CanExecute(null));
                Assert.True(vm.CancelExportCommand.CanExecute(null));
                vm.CancelExportCommand.Execute(null);
            }
        };

        await vm.ExportCommand.ExecuteAsync(null);

        Assert.True(cancelled);
        Assert.Contains("Exporting…", seen);
        Assert.Contains(seen, text => text.StartsWith("Exporting page ", StringComparison.Ordinal) && text.EndsWith(" of 4…", StringComparison.Ordinal));
        Assert.False(vm.IsExporting);
        Assert.False(vm.CancelExportCommand.CanExecute(null));
        Assert.True(vm.ExportCommand.CanExecute(null));
        Assert.Equal("Export cancelled.", vm.Message);
        Assert.False(vm.IsMessageProblem);
        Assert.False(vm.HasExportNotice);
        Assert.Equal(["page-001.png"], Directory.EnumerateFiles(folder).Select(Path.GetFileName)); // stopped after the first page

        // And left to finish, it does.
        _dialogs.Folders.Enqueue(At("again"));
        cancelled = true;
        await vm.ExportCommand.ExecuteAsync(null);
        Assert.Equal(4, Directory.EnumerateFiles(At("again")).Count());
        Assert.Equal(At("again"), vm.ExportedPath);
    }

    [Fact]
    public async Task TheQuickExports_StillMakeAPdfOfEveryPage_AndAPngOfThisOne_WhateverIsChosen()
    {
        var vm = NewViewModel(pageCount: 2);
        Choose(vm, ExportKind.Strip);
        vm.ExportRangeText = "1";

        _dialogs.ExportPath = At("quick.pdf");
        await vm.ExportPdfCommand.ExecuteAsync(null);
        _dialogs.ExportPath = At("quick.png");
        await vm.ExportPngCommand.ExecuteAsync(null);

        Assert.Contains("/Count 2", PdfText(At("quick.pdf")), StringComparison.Ordinal);
        Assert.Equal((2480, 3508), SizeOf(At("quick.png")));
        Assert.Equal(ExportKind.Strip, vm.SelectedExportKind.Kind); // the choices are left as they were
    }
}

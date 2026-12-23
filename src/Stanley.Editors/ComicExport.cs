using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using Stanley.ProjectModel.Geometry;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>What an export makes (docs/export.md).</summary>
public enum ExportKind
{
    /// <summary>One vector PDF, every page at its real size.</summary>
    Pdf,

    /// <summary>A picture per page: numbered files in a folder, or one file for one page.</summary>
    Images,

    /// <summary>A comic book archive: a zip of the page pictures and a ComicInfo.xml, which comic readers open.</summary>
    Cbz,

    /// <summary>One long picture, the pages under each other - a webcomic's vertical scroll.</summary>
    Strip
}

/// <summary>A named resolution for the picture formats: what File › Export's Quality box lists.</summary>
public sealed record ExportQuality(string Name, int Dpi, string Hint)
{
    /// <summary>What pictures are made at when nothing is chosen and the comic has no pixel size of its own.</summary>
    public const int DefaultDpi = 300;

    public const int MinDpi = 10;
    public const int MaxDpi = 2400;

    public static ExportQuality Screen { get; } = new(N("Screen"), 96, N("small files, for a quick look or a message"));
    public static ExportQuality Web { get; } = new(N("Web"), 150, N("sharp on screens, for posting online"));
    public static ExportQuality Print { get; } = new(N("Print"), 300, N("what printers ask for"));
    public static ExportQuality FinePrint { get; } = new(N("Fine print"), 600, N("for fine line art; big files"));

    public static IReadOnlyList<ExportQuality> All { get; } = [Screen, Web, Print, FinePrint];

    public override string ToString() => T("{0} ({1} dpi)", T(Name), Dpi);
}

/// <summary>
/// What to export. <paramref name="Pages"/> are 0-based indexes into the comic's pages (null:
/// every page; see <see cref="PageRanges"/>). <paramref name="Dpi"/> is for the picture
/// formats - a PDF is vector and has none; null means the comic's own pixel size if it has one
/// (a webcomic's <see cref="ComicProject.ExportWidthPx"/>), else <see cref="ExportQuality.DefaultDpi"/>.
/// </summary>
public sealed record ExportOptions(ExportKind Kind = ExportKind.Pdf, IReadOnlyList<int>? Pages = null, int? Dpi = null, PageImageFormat Image = PageImageFormat.Png);

/// <summary>One page to export: its box, what's on it, and the number it prints.</summary>
public sealed record ExportPage(Rect2D Bounds, PageDocument Document, PageFolio? Folio = null);

/// <summary>
/// A comic as an export reads it: its pages in reading order and everything they draw with.
/// The window builds one from what's being edited, the command line from what's on disk
/// (<see cref="From"/>), and both hand it to <see cref="ComicExport.Run"/> - one way out.
/// It holds only immutable values, so it can be drawn on another thread while editing goes on.
/// </summary>
public sealed record ExportSource(string Title, string IssueNumber, string IssueTitle, IReadOnlyList<ExportPage> Pages, PageArt Art, int? ExportWidthPx = null)
{
    /// <summary>
    /// The comic as saved, laid out as the editor would open it: the comic's title page first
    /// unless the issue has its own, then the issue's pages, each with the number the issue's
    /// page numbering gives it.
    /// </summary>
    public static ExportSource From(ComicProject project)
    {
        var pages = project.Pages.ToList();
        if (project.TitlePage is { } title && !pages.Any(p => p.Document.TitlePage == TitlePageScope.Issue))
            pages.Insert(0, title);
        return new ExportSource(project.Title, project.IssueNumber, project.IssueTitle,
            pages.Select((p, i) => new ExportPage(p.Bounds, p.Document, PageFolios.For(project.PageNumbering, i))).ToList(),
            new PageArt(project.Characters.ToDictionary(c => c.Id), project.IssueLooks, project.Pictures, project.Fields),
            project.ExportWidthPx);
    }
}

/// <summary>How far an export has got: <paramref name="Done"/> of <paramref name="Total"/> pages drawn.</summary>
public readonly record struct ExportProgress(int Done, int Total);

/// <summary>What an export wrote: the file, or the folder of page pictures.</summary>
public sealed record ExportResult(string Path, bool IsFolder, int PageCount);

/// <summary>
/// Everything File › Export and <c>stanley export</c> write (docs/export.md): a PDF, a picture
/// per page, a CBZ, or one long strip, of all the pages or some. Avalonia-free - it draws
/// through <see cref="PageRenderer"/> and <see cref="PageImages"/> - so it runs on any thread
/// and without a display. A file is written beside where it's going and moved into place when
/// it's whole, so a failed or cancelled export never leaves half a file or spoils the one that
/// was there.
/// </summary>
public static class ComicExport
{
    /// <summary>The name inside a CBZ that comic readers look for.</summary>
    public const string ComicInfoName = "ComicInfo.xml";

    /// <summary>The extension (no dot) of the file <paramref name="options"/> writes; for <see cref="ExportKind.Images"/>, of each picture.</summary>
    public static string Extension(ExportOptions options) => options.Kind switch
    {
        ExportKind.Pdf => "pdf",
        ExportKind.Cbz => "cbz",
        _ => PageImages.Extension(options.Image)
    };

    /// <summary>
    /// Whether <paramref name="options"/> on a comic of <paramref name="pageCount"/> pages write
    /// a folder of pictures rather than one file: a picture per page, of more than one page.
    /// </summary>
    public static bool WritesFolder(ExportOptions options, int pageCount) =>
        options.Kind == ExportKind.Images && (options.Pages?.Count ?? pageCount) != 1;

    /// <summary>The file name of page <paramref name="pageIndex"/>'s picture in a folder or CBZ: numbered as in the comic and zero-padded, so they sort in reading order ("page-007.png").</summary>
    public static string PageFileName(int pageIndex, int pageCount, PageImageFormat format)
    {
        var digits = Math.Max(3, pageCount.ToString(CultureInfo.InvariantCulture).Length);
        return $"page-{(pageIndex + 1).ToString(CultureInfo.InvariantCulture).PadLeft(digits, '0')}.{PageImages.Extension(format)}";
    }

    /// <summary>The pixels per millimetre a page of <paramref name="bounds"/> is drawn at: the chosen dpi, else the comic's own pixel width, else <see cref="ExportQuality.DefaultDpi"/>.</summary>
    public static double PixelsPerMm(ExportSource source, ExportOptions options, Rect2D bounds) =>
        options.Dpi is { } dpi ? dpi / 25.4
        : source.ExportWidthPx is { } width && bounds.Width > 0 ? width / bounds.Width
        : ExportQuality.DefaultDpi / 25.4;

    /// <summary>The size in pixels <paramref name="options"/> would make page <paramref name="pageIndex"/>, or the whole strip for <see cref="ExportKind.Strip"/>.</summary>
    public static (int Width, int Height) PixelSize(ExportSource source, ExportOptions options, int pageIndex = 0)
    {
        if (options.Kind != ExportKind.Strip)
            return PageImages.PixelSize(source.Pages[pageIndex].Bounds, PixelsPerMm(source, options, source.Pages[pageIndex].Bounds));
        return PageImages.StripSize(Chosen(source, options).Select(p => Image(p.Page)).ToList(), p => PixelsPerMm(source, options, p.Bounds));
    }

    /// <summary>
    /// Writes <paramref name="source"/> to <paramref name="path"/> as <paramref name="options"/>
    /// say. For <see cref="ExportKind.Images"/> the path is a folder (made if need be) that gets
    /// a numbered picture per page - or, for a single page and a path ending in the picture's
    /// extension, that one file. Throws <see cref="ArgumentException"/> for options that make no
    /// sense (no such page, a silly dpi), <see cref="PageImageTooLargeException"/> for a picture
    /// too big to make, the usual <see cref="IOException"/>s for a disk that won't take it, and
    /// <see cref="OperationCanceledException"/> when <paramref name="cancel"/> stops it.
    /// </summary>
    public static ExportResult Run(ExportSource source, ExportOptions options, string path, IProgress<ExportProgress>? progress = null, CancellationToken cancel = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (options.Dpi is { } dpi && dpi is < ExportQuality.MinDpi or > ExportQuality.MaxDpi)
            throw new ArgumentException(T("{0} dpi isn't a resolution Stanley can export at: choose between {1} and {2}.", dpi, ExportQuality.MinDpi, ExportQuality.MaxDpi));
        var pages = Chosen(source, options);
        path = Path.GetFullPath(path);
        var done = 0;
        progress?.Report(new ExportProgress(0, pages.Count));

        void Step()
        {
            progress?.Report(new ExportProgress(++done, pages.Count));
            cancel.ThrowIfCancellationRequested();
        }

        cancel.ThrowIfCancellationRequested();
        switch (options.Kind)
        {
            case ExportKind.Pdf:
                WriteFile(path, stream => PageRenderer.ExportPdf(stream, pages.Select(p =>
                {
                    var page = (p.Page.Bounds, (IEnumerable<ProjectModel.Issues.Panel>)InOrder(p.Page.Document), p.Page.Folio);
                    Step(); // counted as it's handed over: the PDF writer draws it before asking for the next
                    return page;
                }), source.Art.Characters, source.Art.IssueLooks, source.Art.Pictures, source.Art.Fields));
                return new ExportResult(path, IsFolder: false, pages.Count);

            case ExportKind.Images when pages.Count == 1 && PageImages.FormatOf(path) is not null:
                CheckSizes(source, options, pages);
                WriteFile(path, stream => WritePage(stream, source, options, pages[0]));
                Step();
                return new ExportResult(path, IsFolder: false, 1);

            case ExportKind.Images:
                if (PageImages.FormatOf(path) is not null)
                    throw new ArgumentException(Tn(pages.Count, "{0} page can't go into one picture file. Give a folder for it, or choose one page.", "{0} pages can't go into one picture file. Give a folder for them, or choose one page."));
                if (File.Exists(path))
                    throw new IOException(T("'{0}' is a file. The pages need a folder.", path));
                CheckSizes(source, options, pages);
                Directory.CreateDirectory(path);
                foreach (var page in pages)
                {
                    WriteFile(Path.Combine(path, PageFileName(page.Index, source.Pages.Count, options.Image)), stream => WritePage(stream, source, options, page));
                    Step();
                }
                return new ExportResult(path, IsFolder: true, pages.Count);

            case ExportKind.Cbz:
                CheckSizes(source, options, pages);
                WriteFile(path, stream =>
                {
                    using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                    foreach (var page in pages)
                    {
                        // The pictures are compressed already; squeezing them again only takes time.
                        using (var entry = zip.CreateEntry(PageFileName(page.Index, source.Pages.Count, options.Image), CompressionLevel.NoCompression).Open())
                            WritePage(entry, source, options, page);
                        Step();
                    }
                    using var info = zip.CreateEntry(ComicInfoName, CompressionLevel.Optimal).Open();
                    WriteComicInfo(info, source, pages.Count);
                });
                return new ExportResult(path, IsFolder: false, pages.Count);

            case ExportKind.Strip:
                var images = pages.Select(p => Image(p.Page)).ToList();
                var (stripWidth, stripHeight) = PageImages.StripSize(images, p => PixelsPerMm(source, options, p.Bounds));
                PageImages.Check(stripWidth, stripHeight, options.Image, T("The strip"));
                WriteFile(path, stream => PageImages.WriteStrip(stream, images, p => PixelsPerMm(source, options, p.Bounds), options.Image, source.Art, _ => Step()));
                return new ExportResult(path, IsFolder: false, pages.Count);

            default:
                throw new ArgumentException($"Unknown kind of export: {options.Kind}.");
        }
    }

    /// <summary>The pages <paramref name="options"/> pick, in page order, each with its index in the comic.</summary>
    private static List<(int Index, ExportPage Page)> Chosen(ExportSource source, ExportOptions options)
    {
        if (source.Pages.Count == 0)
            throw new ArgumentException(T("The comic has no pages to export."));
        var indexes = options.Pages ?? Enumerable.Range(0, source.Pages.Count).ToList();
        if (indexes.Count == 0)
            throw new ArgumentException(T("No pages were chosen to export."));
        foreach (var index in indexes)
        {
            if (index < 0 || index >= source.Pages.Count)
                throw new ArgumentException(T("There's no page {0}: the comic has {1}.", index + 1, source.Pages.Count));
        }
        return indexes.Distinct().Order().Select(i => (i, source.Pages[i])).ToList();
    }

    /// <summary>Every page's size checked before the first is drawn, so a job that can't finish doesn't start.</summary>
    private static void CheckSizes(ExportSource source, ExportOptions options, List<(int Index, ExportPage Page)> pages)
    {
        foreach (var (index, page) in pages)
        {
            var (width, height) = PageImages.PixelSize(page.Bounds, PixelsPerMm(source, options, page.Bounds));
            PageImages.Check(width, height, options.Image, T("Page {0}", index + 1));
        }
    }

    private static void WritePage(Stream stream, ExportSource source, ExportOptions options, (int Index, ExportPage Page) page) =>
        PageImages.Write(stream, Image(page.Page), PixelsPerMm(source, options, page.Page.Bounds), options.Image, source.Art, T("Page {0}", page.Index + 1));

    private static PageImage Image(ExportPage page) => new(page.Bounds, InOrder(page.Document), page.Folio);

    private static List<ProjectModel.Issues.Panel> InOrder(PageDocument document) =>
        document.PanelOrder.Where(document.Panels.ContainsKey).Select(id => document.Panels[id]).ToList();

    /// <summary>
    /// ComicInfo.xml, the de facto metadata comic readers and libraries read from a CBZ: the
    /// comic's title as the series, the issue's number and (if it has one) its title, and how
    /// many pages are inside.
    /// </summary>
    private static void WriteComicInfo(Stream stream, ExportSource source, int pageCount)
    {
        using var xml = XmlWriter.Create(stream, new XmlWriterSettings { Indent = true, Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false) });
        xml.WriteStartDocument();
        xml.WriteStartElement("ComicInfo");
        if (!string.IsNullOrWhiteSpace(source.IssueTitle))
            xml.WriteElementString("Title", source.IssueTitle.Trim());
        xml.WriteElementString("Series", source.Title);
        if (!string.IsNullOrWhiteSpace(source.IssueNumber))
            xml.WriteElementString("Number", source.IssueNumber.Trim());
        xml.WriteElementString("PageCount", pageCount.ToString(CultureInfo.InvariantCulture));
        xml.WriteEndElement();
        xml.WriteEndDocument();
    }

    /// <summary>Writes a file whole or not at all: into a ".part" beside it, moved over <paramref name="path"/> once <paramref name="write"/> is through.</summary>
    private static void WriteFile(string path, Action<Stream> write)
    {
        if (Directory.Exists(path))
            throw new IOException(T("'{0}' is a folder. Give the file a name.", path));
        if (Path.GetDirectoryName(path) is { Length: > 0 } folder)
            Directory.CreateDirectory(folder);
        var part = path + ".part";
        try
        {
            using (var stream = File.Create(part))
                write(stream);
            File.Move(part, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(part);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The export's own failure is the one to report.
            }
            throw;
        }
    }
}

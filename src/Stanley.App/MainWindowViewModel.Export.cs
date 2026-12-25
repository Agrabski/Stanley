using System.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Stanley.App.Diagnostics;
using Stanley.Editors;
using Stanley.ProjectModel.Storage;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.App;

/// <summary>One of File › Export's "What" choices.</summary>
public sealed record ExportKindChoice(ExportKind Kind, string Name, string Hint)
{
    public override string ToString() => Name;
}

/// <summary>
/// One of File › Export's Quality choices: a named resolution, or - <see cref="Dpi"/> null -
/// the comic's own pixel size (a webcomic's).
/// </summary>
public sealed record ExportQualityChoice(string Name, int? Dpi, string Hint)
{
    public override string ToString() => Name;
}

/// <summary>One of File › Export's "Picture type" choices.</summary>
public sealed record ExportImageChoice(PageImageFormat Format, string Name, string Hint)
{
    public override string ToString() => Name;
}

/// <summary>
/// File › Export (docs/export.md): what to make (a PDF, a picture per page, a CBZ, one long
/// strip), of which pages (all, this one, a range) and - for pictures - at what quality. The
/// choices start as "the whole comic as a PDF", so the Export button alone does what most people
/// want. Everything is written by <see cref="ComicExport"/>, which the command line uses too;
/// an export of more than one page runs off the UI thread, with its progress shown and a Cancel.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private ComicProject? _exportChoicesFor;
    private CancellationTokenSource? _exportCancel;
    private bool _exportCurrentPage;
    private bool _exportPageRange;

    // ---------------------------------------------------------------- what

    public IReadOnlyList<ExportKindChoice> ExportKinds { get; } =
    [
        new(ExportKind.Pdf, "PDF", T("One file, every page at its real size. For printers and for sharing.")),
        new(ExportKind.Images, T("Pictures"), T("A numbered picture of each page, in a folder. For posting pages online.")),
        new(ExportKind.Cbz, T("Comic archive"), T("One CBZ file, which comic reader apps open like a book.")),
        new(ExportKind.Strip, T("Long strip"), T("All the pages as one tall picture, for sites that scroll."))
    ];

    public ExportKindChoice SelectedExportKind
    {
        get => field ??= ExportKinds[0];
        set
        {
            if (value is null || !SetProperty(ref field, value))
                return;
            OnPropertyChanged(nameof(ExportMakesPictures));
            RefreshExportSummary();
        }
    }

    /// <summary>Whether the chosen kind is made of pictures, so Quality and Picture type apply; a PDF is vector.</summary>
    public bool ExportMakesPictures => SelectedExportKind.Kind != ExportKind.Pdf;

    // ---------------------------------------------------------------- which pages

    /// <summary>Every page (the default).</summary>
    public bool ExportAllPages
    {
        get => !ExportCurrentPage && !ExportPageRange;
        set
        {
            if (value)
                SetExportPages(current: false, range: false);
        }
    }

    /// <summary>Just the page being edited.</summary>
    public bool ExportCurrentPage
    {
        get => _exportCurrentPage;
        set
        {
            if (value)
                SetExportPages(current: true, range: false);
        }
    }

    /// <summary>The pages typed into <see cref="ExportRangeText"/>.</summary>
    public bool ExportPageRange
    {
        get => _exportPageRange;
        set
        {
            if (value)
                SetExportPages(current: false, range: true);
        }
    }

    /// <summary>The pages to export, as typed: "1-3,7". Typing here picks <see cref="ExportPageRange"/>.</summary>
    public string ExportRangeText
    {
        get;
        set
        {
            if (!SetProperty(ref field, value ?? ""))
                return;
            if (field.Length > 0 && !ExportPageRange)
                SetExportPages(current: false, range: true);
            else
                RefreshExportSummary();
        }
    } = "";

    // The three are one choice: a setter only ever turns its own on, which turns the others off here.
    private void SetExportPages(bool current, bool range)
    {
        SetProperty(ref _exportCurrentPage, current, nameof(ExportCurrentPage));
        SetProperty(ref _exportPageRange, range, nameof(ExportPageRange));
        OnPropertyChanged(nameof(ExportAllPages));
        RefreshExportSummary();
    }

    public string ExportAllPagesText => _navigator is { Pages.Count: var count } ? Tn(count, "All ({0} page)", "All ({0} pages)") : T("All");

    public string ExportCurrentPageText => _navigator is { } navigator ? T("This page ({0})", navigator.CurrentPage.Number) : T("This page");

    // ---------------------------------------------------------------- quality

    /// <summary>The Quality box: a webcomic's own pixel size first, then the named resolutions.</summary>
    public IReadOnlyList<ExportQualityChoice> ExportQualities
    {
        get => field ??= QualitiesFor(_project);
        private set => SetProperty(ref field, value);
    }

    public ExportQualityChoice SelectedExportQuality
    {
        get => field ??= DefaultQuality(ExportQualities);
        set
        {
            if (value is null || !SetProperty(ref field, value))
                return;
            RefreshExportSummary();
        }
    }

    // Made when asked for, not once for the process: the names are in the UI's language.
    private static IReadOnlyList<ExportQualityChoice> NamedQualities =>
        ExportQuality.All.Select(q => new ExportQualityChoice(q.ToString(), q.Dpi, T(q.Hint))).ToList();

    private static IReadOnlyList<ExportQualityChoice> QualitiesFor(ComicProject? project) =>
        project?.ExportWidthPx is { } width
            ? [new ExportQualityChoice(T("This comic's size ({0} px wide)", width), null, T("the size it was set up to be posted at")), .. NamedQualities]
            : NamedQualities;

    private static ExportQualityChoice DefaultQuality(IReadOnlyList<ExportQualityChoice> choices) =>
        choices.FirstOrDefault(q => q.Dpi is null) ?? choices.First(q => q.Dpi == ExportQuality.DefaultDpi);

    public IReadOnlyList<ExportImageChoice> ExportImageFormats { get; } =
    [
        new(PageImageFormat.Png, "PNG", T("exact, the usual choice")),
        new(PageImageFormat.Jpeg, "JPEG", T("smaller files, very slightly soft")),
        new(PageImageFormat.WebP, "WebP", T("smallest files; not every site takes it"))
    ];

    public ExportImageChoice SelectedExportImageFormat
    {
        get => field ??= ExportImageFormats[0];
        set
        {
            if (value is null || !SetProperty(ref field, value))
                return;
            RefreshExportSummary();
        }
    }

    // ---------------------------------------------------------------- what that comes to

    /// <summary>The choices as <see cref="ComicExport"/> takes them; null (with <paramref name="problem"/>) while the typed pages make no sense.</summary>
    private ExportOptions? ChosenExport(out string problem)
    {
        problem = "";
        if (_navigator is null)
            return null;
        IReadOnlyList<int>? pages = null;
        if (ExportCurrentPage)
            pages = [_navigator.Pages.IndexOf(_navigator.CurrentPage)];
        else if (ExportPageRange && !PageRanges.TryParse(ExportRangeText, _navigator.Pages.Count, out pages, out problem))
            return null;
        return new ExportOptions(SelectedExportKind.Kind, pages, ExportMakesPictures ? SelectedExportQuality.Dpi : null, SelectedExportImageFormat.Format);
    }

    /// <summary>Under the choices: what the Export button will make - how many pages, how big - or what's wrong with the pages typed.</summary>
    public string ExportSummary
    {
        get
        {
            if (_navigator is null || _project is null)
                return "";
            if (ChosenExport(out var problem) is not { } options)
                return problem;

            var source = ExportSourceNow(withArt: false);
            var pages = options.Pages ?? Enumerable.Range(0, source.Pages.Count).ToList();
            var which = pages.Count == source.Pages.Count ? Tn(pages.Count, "The one page", "All {0} pages")
                : pages.Count == 1 ? T("Page {0}", pages[0] + 1) : Tn(pages.Count, "{0} page ({1})", "{0} pages ({1})", PageRanges.Describe(pages));
            switch (options.Kind)
            {
                case ExportKind.Pdf:
                    return T("{0}, as one PDF file.", which);
                case ExportKind.Strip:
                {
                    var (width, height) = ComicExport.PixelSize(source, options);
                    return T("{0}, as one picture {1} × {2} px.", which, width, height);
                }
                default:
                {
                    var (width, height) = ComicExport.PixelSize(source, options, pages[0]);
                    // Whole sentences, so each can be put another way round in another language.
                    return options.Kind == ExportKind.Cbz
                        ? pages.Count == 1 ? T("{0}, in one CBZ file: {1} × {2} px.", which, width, height) : T("{0}, in one CBZ file: {1} × {2} px each.", which, width, height)
                        : pages.Count == 1 ? T("{0}, as one picture: {1} × {2} px.", which, width, height)
                        : T("{0}, as numbered pictures in a new folder: {1} × {2} px each.", which, width, height);
                }
            }
        }
    }

    /// <summary>Whether <see cref="ExportSummary"/> is saying what's wrong rather than what will be made.</summary>
    public bool IsExportSummaryProblem => _navigator is not null && ChosenExport(out _) is null;

    private void RefreshExportSummary()
    {
        OnPropertyChanged(nameof(ExportSummary));
        OnPropertyChanged(nameof(IsExportSummaryProblem));
        OnPropertyChanged(nameof(ExportAllPagesText));
        OnPropertyChanged(nameof(ExportCurrentPageText));
        ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>
    /// Brings File › Export up to date with the comic: another comic (or issue) starts from the
    /// defaults again - the whole comic as a PDF - and the page counts follow the one that's open.
    /// </summary>
    private void RefreshExport()
    {
        if (!ReferenceEquals(_exportChoicesFor, _project))
        {
            _exportChoicesFor = _project;
            ExportQualities = QualitiesFor(_project);
            SelectedExportKind = ExportKinds[0];
            SelectedExportQuality = DefaultQuality(ExportQualities);
            OnPropertyChanged(nameof(SelectedExportQuality)); // the box lost its pick with its list, even when the pick is the same
            SelectedExportImageFormat = ExportImageFormats[0];
            ExportRangeText = "";
            SetExportPages(current: false, range: false);
        }
        RefreshExportSummary();
        QuickExportChanged();
    }

    private void QuickExportChanged()
    {
        ExportCommand.NotifyCanExecuteChanged();
        ExportPdfCommand.NotifyCanExecuteChanged();
        ExportPngCommand.NotifyCanExecuteChanged();
        CancelExportCommand.NotifyCanExecuteChanged();
    }

    private void OnExportRelevantChange(object? sender, PropertyChangedEventArgs e)
    {
        // Pages come and go, and the current one changes, while the File view is closed: catch up when Export shows.
        if (e.PropertyName is nameof(BackstagePage) or nameof(IsBackstageOpen) && IsBackstageOpen && IsExportPage)
            RefreshExportSummary();
    }

    // ---------------------------------------------------------------- running it

    /// <summary>File › Export's button: exports what's chosen, after asking where to.</summary>
    public IAsyncRelayCommand ExportCommand => field ??= new AsyncRelayCommand(ExportChosenAsync, () => HasDocument && !IsExporting && !IsExportSummaryProblem);

    /// <summary>Stops the export that's running; what it had written of a file is taken away again.</summary>
    public IRelayCommand CancelExportCommand => field ??= new RelayCommand(() => _exportCancel?.Cancel(), () => IsExporting);

    /// <summary>Whether an export is running in the background. Editing carries on meanwhile - it exports the comic as it was when it started.</summary>
    public bool IsExporting
    {
        get;
        private set
        {
            if (!SetProperty(ref field, value))
                return;
            QuickExportChanged();
        }
    }

    /// <summary>While <see cref="IsExporting"/>: "Exporting page 3 of 12…".</summary>
    public string ExportProgressText
    {
        get;
        private set => SetProperty(ref field, value);
    } = "";

    /// <summary>While <see cref="IsExporting"/>: how far along, from 0 to 1.</summary>
    public double ExportProgress
    {
        get;
        private set => SetProperty(ref field, value);
    }

    /// <summary>The comic as it stands - unsaved changes and all - for <see cref="ComicExport"/>: values only, so it can be drawn on another thread.</summary>
    private ExportSource ExportSourceNow(bool withArt = true) =>
        new(_project!.Title, _project.IssueNumber, _project.IssueTitle,
            _navigator!.Pages.Select(p => new ExportPage(p.Editor.PageBounds, p.Editor.Committed, p.Editor.Folio)).ToList(),
            withArt ? new PageArt(CommittedCharacters(), _navigator.IssueLooks.ToDictionary(), _pictures?.Files.ToDictionary(StringComparer.Ordinal), _project.Fields) : PageArt.None,
            _project.ExportWidthPx);

    /// <summary>The main menu's two quick exports: "pdf" is every page as one PDF, "png" the current page as a picture at the comic's usual size.</summary>
    public Task ExportAsync(string format)
    {
        if (_project is null || _navigator is null)
            return Task.CompletedTask;
        return format == "pdf"
            ? ExportAsync(new ExportOptions(ExportKind.Pdf))
            : ExportAsync(new ExportOptions(ExportKind.Images, [_navigator.Pages.IndexOf(_navigator.CurrentPage)]));
    }

    private Task ExportChosenAsync()
    {
        if (ChosenExport(out var problem) is { } options)
            return ExportAsync(options);
        ShowExportProblem(problem);
        return Task.CompletedTask;
    }

    /// <summary>Asks where <paramref name="options"/> should go and exports there. One page is written at once; more are drawn off the UI thread, <see cref="IsExporting"/> meanwhile.</summary>
    public async Task ExportAsync(ExportOptions options)
    {
        if (_project is null || _navigator is null || IsExporting)
            return;

        var source = ExportSourceNow();
        var pageCount = options.Pages?.Count ?? source.Pages.Count;
        if (await PickExportPathAsync(source, options, pageCount) is not { } path)
            return;
        if (_project is null || IsExporting) // closed, or another export started, while the dialog was up
            return;

        var what = $"\"{source.Title}\" as {DescribeKind(options)}";
        try
        {
            ExportResult result;
            if (pageCount <= 1)
            {
                result = ComicExport.Run(source, options, path);
            }
            else
            {
                using var cancel = _exportCancel = new CancellationTokenSource();
                ExportProgress = 0;
                ExportProgressText = T("Exporting…");
                IsExporting = true;
                ShowNotice(T("Exporting…"));
                try
                {
                    var progress = new UiProgress(p => ReportExportProgress(cancel, p));
                    result = await Task.Run(() => ComicExport.Run(source, options, path, progress, cancel.Token), CancellationToken.None);
                }
                finally
                {
                    _exportCancel = null;
                    IsExporting = false;
                }
            }

            ClearMessage();
            AppLog.Info($"Exported {what} to {result.Path}.");
            if (IsExportPage)
                IsBackstageOpen = false;
            ShowExportNotice(result.Path);
        }
        catch (OperationCanceledException)
        {
            AppLog.Info($"Export of {what} to {path} was cancelled.");
            ShowNotice(T("Export cancelled."));
        }
        catch (Exception e) when (IsFileProblem(e) || e is InvalidOperationException)
        {
            AppLog.Error($"Export of {what} to {path} failed.", e);
            ShowExportProblem(T("Couldn't export: {0}", e.Message));
        }
    }

    /// <summary>
    /// Progress told on the thread the export was started from (the UI's), in order - or, where
    /// there's no such thread to go back to (tests), right where it's reported.
    /// </summary>
    private sealed class UiProgress(Action<ExportProgress> report) : IProgress<ExportProgress>
    {
        private readonly SynchronizationContext? _context = SynchronizationContext.Current;

        public void Report(ExportProgress value)
        {
            if (_context is null)
                report(value);
            else
                _context.Post(_ => report(value), null);
        }
    }

    private void ReportExportProgress(CancellationTokenSource run, ExportProgress progress)
    {
        if (!IsExporting || !ReferenceEquals(run, _exportCancel)) // a late report from an export that's over
            return;
        ExportProgress = progress.Total > 0 ? (double)progress.Done / progress.Total : 0;
        ExportProgressText = T("Exporting page {0} of {1}…", Math.Min(progress.Done + 1, progress.Total), progress.Total);
        ShowNotice(ExportProgressText);
    }

    /// <summary>
    /// Where to export to: a file, or - for a picture per page of several pages - a folder to be,
    /// named like the comic ("name (2)" if that's taken, so pictures never land among other files).
    /// </summary>
    private async Task<string?> PickExportPathAsync(ExportSource source, ExportOptions options, int pageCount)
    {
        var name = string.Join("_", source.Title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (ComicExport.WritesFolder(options, source.Pages.Count))
        {
            var folder = await _dialogs.PickSaveLocationAsync(T("Export the pages into a new folder"), Tc("folder name", "{0} pages", name));
            return folder is null ? null : ComicProject.FreeFolder(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)));
        }

        var extension = ComicExport.Extension(options);
        var onePage = options.Pages is [var index] ? " - " + Tc("file name", "page {0}", index + 1) : "";
        var (title, suggested, type) = options.Kind switch
        {
            ExportKind.Pdf => (pageCount == source.Pages.Count ? T("Export all pages as PDF") : T("Export as PDF"), $"{name}{onePage}.pdf", T("PDF document")),
            ExportKind.Cbz => (T("Export as a comic archive"), $"{name}{onePage}.cbz", T("Comic book archive")),
            ExportKind.Strip => (T("Export as one long strip"), $"{name} - {Tc("file name", "strip")}.{extension}", T("{0} image", extension.ToUpperInvariant())),
            _ => (T("Export this page as {0}", extension.ToUpperInvariant()), $"{name}{onePage}.{extension}", T("{0} image", extension.ToUpperInvariant()))
        };
        var path = await _dialogs.PickExportFileAsync(title, suggested, extension, type);
        // A picture file is the kind its name says, so a name typed without one gets the chosen kind's.
        return path is not null && options.Kind is ExportKind.Images or ExportKind.Strip && PageImages.FormatOf(path) != options.Image ? $"{path}.{extension}" : path;
    }

    private static string DescribeKind(ExportOptions options) => options.Kind switch
    {
        ExportKind.Pdf => "PDF",
        ExportKind.Cbz => "CBZ",
        ExportKind.Strip => $"a {ComicExport.Extension(options).ToUpperInvariant()} strip",
        _ => ComicExport.Extension(options).ToUpperInvariant()
    };

    /// <summary>An export that didn't work: said in red on File › Export, where the choices that caused it are.</summary>
    private void ShowExportProblem(string message)
    {
        ShowBackstage(BackstagePage.Export);
        ShowProblem(message);
    }
}

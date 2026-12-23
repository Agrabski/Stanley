using System.CommandLine;
using System.Text.Json;
using Stanley.Editors;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Storage;
using Stanley.Rendering;

namespace Stanley.App.Commands;

/// <summary>
/// The <c>stanley export</c> command: what File &gt; Export does in the GUI, for scripts and
/// machines with no display - a comic built in CI from its git repository (docs/export.md).
/// It reads the comic as saved and goes out through the same <see cref="ComicExport"/> the
/// window uses, lettered in the same bundled fonts.
/// </summary>
internal static class ExportCommand
{
    private const string Pdf = "pdf", Png = "png", Jpg = "jpg", WebP = "webp", Cbz = "cbz", Strip = "strip";

    public static Command Build()
    {
        var pathArgument = new Argument<string>("path")
        {
            Description = "The project's folder."
        };
        var issueOption = new Option<string?>("--issue")
        {
            Description = "The issue to export: its id or its number (from `issue list`). Defaults to the comic's first issue."
        };
        var formatOption = new Option<string>("--format", "-f")
        {
            Description = "What to make: pdf (one vector file), png, jpg or webp (a numbered picture per page, in a folder), "
                + "cbz (a comic book archive for comic readers), or strip (one long picture, the pages under each other).",
            DefaultValueFactory = _ => Pdf
        };
        formatOption.AcceptOnlyFromAmong(Pdf, Png, Jpg, WebP, Cbz, Strip);
        var outputOption = new Option<string?>("--output", "-o")
        {
            Description = "The file to write - for a picture per page, the folder to put them in (or a file name, for a single page). "
                + "Defaults to the comic's title, in the current folder."
        };
        var pagesOption = new Option<string?>("--pages")
        {
            Description = "Which pages, like 1-3,7 (5- is page 5 to the end). Defaults to all of them."
        };
        var dpiOption = new Option<int?>("--dpi")
        {
            Description = $"The pictures' resolution ({string.Join(", ", ExportQuality.All.Select(q => $"{q.Dpi} = {q.Name.ToLowerInvariant()}"))}). "
                + $"Defaults to {ExportQuality.DefaultDpi}, or to a webcomic's own pixel size. A PDF is vector and has none."
        };
        var imageOption = new Option<string>("--image")
        {
            Description = "The kind of picture inside a cbz, or that a strip is.",
            DefaultValueFactory = _ => Png
        };
        imageOption.AcceptOnlyFromAmong(Png, Jpg, WebP);
        var forceOption = new Option<bool>("--force")
        {
            Description = "Overwrite the file, or write into the folder, if it's there already."
        };

        var command = new Command("export", "Export an issue of a comic as a PDF, pictures, a CBZ or one long strip. Prints what it wrote.");
        command.Add(pathArgument);
        command.Add(issueOption);
        command.Add(formatOption);
        command.Add(outputOption);
        command.Add(pagesOption);
        command.Add(dpiOption);
        command.Add(imageOption);
        command.Add(forceOption);

        command.SetAction(parseResult =>
        {
            var path = parseResult.GetRequiredValue(pathArgument);
            if (!ProjectRepository.IsInitialized(path))
                return Fail($"'{Path.GetFullPath(path)}' isn't a Stanley project (it has no stanley.json).");

            try
            {
                if (!TryFindIssue(path, parseResult.GetValue(issueOption), out var issueId, out var problem))
                    return Fail(problem);

                // The fonts the window letters with, so a page comes out the same from here.
                LetteringFonts.Install();
                var project = ComicProject.Open(path, issueId);
                // The comic's own fonts/ folder, so a clone with none of them installed letters the same.
                if (ComicFonts.MissingNote(ComicFonts.Use(project)) is { } missingFonts)
                    Console.Error.WriteLine(missingFonts);
                var source = ExportSource.From(project);

                if (!PageRanges.TryParse(parseResult.GetValue(pagesOption), source.Pages.Count, out var pages, out var rangeProblem))
                    return Fail(rangeProblem);
                var dpi = parseResult.GetValue(dpiOption);
                if (dpi is < ExportQuality.MinDpi or > ExportQuality.MaxDpi)
                    return Fail($"--dpi must be between {ExportQuality.MinDpi} and {ExportQuality.MaxDpi}.");

                var format = parseResult.GetRequiredValue(formatOption);
                var options = new ExportOptions(format switch
                {
                    Pdf => ExportKind.Pdf,
                    Cbz => ExportKind.Cbz,
                    Strip => ExportKind.Strip,
                    _ => ExportKind.Images
                }, pages, dpi, ImageFormat(format is Cbz or Strip ? parseResult.GetRequiredValue(imageOption) : format));

                var output = Output(parseResult.GetValue(outputOption), project, options);
                // One picture file is the kind its name says: `--format strip -o episode.jpg` is a JPEG.
                if (options.Kind is ExportKind.Images or ExportKind.Strip && PageImages.FormatOf(output) is { } named)
                    options = options with { Image = named };
                if (!parseResult.GetValue(forceOption) && (File.Exists(output) || (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())))
                    return Fail($"'{output}' already exists. Pass --force to overwrite it.");

                var result = ComicExport.Run(source, options, output);
                Console.WriteLine(result.Path);
                return 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException
                                          or NotSupportedException or InvalidOperationException)
            {
                return Fail($"Couldn't export: {e.Message}");
            }
        });

        return command;
    }

    /// <summary>The issue <paramref name="asked"/> names by id or, failing that, by number; the comic's first (null) when nothing is asked.</summary>
    private static bool TryFindIssue(string path, string? asked, out IssueId? issue, out string problem)
    {
        issue = null;
        problem = "";
        if (string.IsNullOrWhiteSpace(asked))
            return true;

        var repository = new ProjectRepository(path);
        var ids = repository.LoadManifest().IssueIds;
        if (IssueId.TryParse(asked, null, out var id) && ids.Contains(id))
        {
            issue = id;
            return true;
        }
        var numbered = ids.Where(i => string.Equals(repository.LoadIssue(i).Number, asked.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        if (numbered.Count == 1)
        {
            issue = numbered[0];
            return true;
        }
        problem = numbered.Count > 1
            ? $"More than one issue is numbered '{asked}'. Give its id instead: `stanley issue list` shows them."
            : $"No issue with the id or number '{asked}' was found. `stanley issue list` shows what there is.";
        return false;
    }

    private static PageImageFormat ImageFormat(string name) => name switch
    {
        Jpg => PageImageFormat.Jpeg,
        WebP => PageImageFormat.WebP,
        _ => PageImageFormat.Png
    };

    /// <summary>
    /// Where the export goes: what was asked for (a file given without its extension gets it),
    /// or the comic's title in the current folder. A picture per page always goes into a folder,
    /// however few the pages - unless a picture file is named, which one page can be.
    /// </summary>
    private static string Output(string? asked, ComicProject project, ExportOptions options)
    {
        var extension = "." + ComicExport.Extension(options);
        if (string.IsNullOrWhiteSpace(asked))
        {
            var name = FileName(project.Title);
            if (name.Length == 0)
                name = "comic";
            if (project.Issues.Count > 1 && FileName(project.IssueNumber) is { Length: > 0 } number)
                name += " #" + number;
            // Not the bare title for a folder: that's likely the project's own, where pictures would land among its files.
            return Path.GetFullPath(options.Kind == ExportKind.Images ? name + " pages" : name + extension);
        }

        var output = Path.TrimEndingDirectorySeparator(asked);
        var needsExtension = options.Kind switch
        {
            ExportKind.Images => false,
            ExportKind.Strip => PageImages.FormatOf(output) is null,
            _ => !output.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
        };
        return Path.GetFullPath(needsExtension && !Directory.Exists(output) ? output + extension : output);
    }

    private static string FileName(string text) => string.Join("_", text.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}

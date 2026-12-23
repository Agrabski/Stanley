using SkiaSharp;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Storage;
using Stanley.Rendering;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>Something to tell the user about a comic's fonts: good news (a font is now kept with the comic) or a problem (one couldn't be, or is missing).</summary>
public sealed record FontNote(string Message, bool IsProblem);

/// <summary>
/// The fonts a comic carries with it (docs/lettering-fonts.md §3), so a clone on another
/// computer letters the same: on save, every font the comic is lettered in that Stanley
/// doesn't ship is copied from this computer into the project's <c>fonts/&lt;family&gt;/</c>
/// (<see cref="Keep"/>) - if its maker allows copies (<see cref="FontFiles.Permission(SKTypeface)"/>);
/// when it doesn't, the user is told why, once. On open, <see cref="Use"/> gives that folder's
/// fonts to the page renderer and to Avalonia's text, and says which fonts the comic wants
/// that are nowhere to be had. A font is never deleted from the folder - another issue may
/// be lettered in it.
/// </summary>
public sealed class ComicFonts
{
    // What has been said this session, so an AutoSave every few seconds - or opening the next issue - doesn't say it again.
    private static readonly HashSet<string> Told = new(StringComparer.OrdinalIgnoreCase);

    private readonly HashSet<string> _settled = new(StringComparer.OrdinalIgnoreCase); // "<folder>\n<family>": looked into, nothing more to do
    private readonly List<FontNote> _notes = [];

    /// <summary>Where a family's installed files come from: this computer (<see cref="FontFiles.Installed"/>), unless a test gives its own.</summary>
    public Func<string, InstalledFont?> Installed { get; set; } = FontFiles.Installed;

    /// <summary>
    /// Makes <paramref name="project"/>'s fonts the ones in use: the files in its <c>fonts/</c>
    /// folder (none for a comic never saved, or null) replace the last comic's, for the page
    /// and for Avalonia's text. Returns the fonts the comic is lettered in that aren't shipped
    /// with Stanley, kept with the comic or installed here - drawn in the default until they are.
    /// </summary>
    public static IReadOnlyList<string> Use(ComicProject? project)
    {
        IReadOnlyList<ProjectFontFile> files = [];
        try
        {
            if (project?.Location is { } root && ProjectRepository.IsInitialized(root))
                files = new ProjectRepository(root).LoadFonts();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No fonts folder to be read: whatever needed it is reported missing below.
        }

        var faces = new List<KeyValuePair<string, SKTypeface>>();
        var readable = new List<byte[]>();
        foreach (var family in files.GroupBy(f => f.Family, StringComparer.OrdinalIgnoreCase))
        {
            var found = new List<SKTypeface>();
            foreach (var file in family)
            {
                var inFile = FontFiles.Faces(file.Data);
                if (inFile.Count > 0)
                    readable.Add(file.Data);
                found.AddRange(inFile);
            }
            faces.AddRange(found.Select(f => KeyValuePair.Create(f.FamilyName, f)));
            // The folder is named after what the comic calls the font; a font that calls itself something else answers to both.
            if (!found.Any(f => string.Equals(f.FamilyName, family.Key, StringComparison.OrdinalIgnoreCase)))
                faces.AddRange(found.Select(f => KeyValuePair.Create(family.Key, f)));
        }
        Lettering.SetComicFaces(faces);
        LetteringFonts.UseComicFonts(readable);

        return project is null ? [] : LetteringUse.Distinct(project.FontFamiliesUsed()).Where(f => !Lettering.IsAvailable(f)).ToList();
    }

    /// <summary>The note for fonts a comic wants and can't have (<see cref="Use"/>), or null when there are none. The names come first: the title bar has room for little more.</summary>
    public static string? MissingNote(IReadOnlyList<string> missing) => missing.Count switch
    {
        0 => null,
        _ => Tn(missing.Count, "Missing font: {1} isn't on this computer or kept with the comic - it's shown in {2} until you install it.",
            "Missing fonts: {1} aren't on this computer or kept with the comic - they're shown in {2} until you install them.",
            string.Join(", ", missing.Select(f => T("\"{0}\"", f))), Lettering.DefaultFamily)
    };

    /// <summary>
    /// Copies every font in <paramref name="used"/> that needs it into the project's
    /// <c>fonts/</c> folder: one that's installed here, isn't shipped with Stanley, isn't in
    /// the folder yet and may be copied. What happened is in <see cref="TakeNotes"/>.
    /// </summary>
    internal void Keep(ProjectRepository repository, IEnumerable<string> used)
    {
        IReadOnlyList<string>? kept = null;
        foreach (var family in LetteringUse.Distinct(used))
        {
            if (!_settled.Add(repository.RootDirectory + "\n" + family) || Lettering.IsBundled(family))
                continue;
            kept ??= repository.ListFontFamilies();
            var folder = FontFiles.SafeName(family);
            if (kept.Contains(family, StringComparer.OrdinalIgnoreCase) || kept.Contains(folder, StringComparer.OrdinalIgnoreCase))
                continue;
            if (Installed(family) is not { } installed)
                continue; // not on this computer either: missing, which was said when the comic was opened

            if (installed.Files.Count == 0)
            {
                Note(family, T("\"{0}\" couldn't be copied into the comic's fonts folder (its file can't be read, or is too big), so the comic will only be lettered in it on computers that have it installed.", family), isProblem: true);
                continue;
            }
            if (installed.Permission != FontEmbedding.Allowed)
            {
                Note(family, T("\"{0}\" isn't kept with the comic: {1}. The comic will only be lettered in it on computers that have it installed - or pick a font that comes with Stanley.", family, Why(installed.Permission)), isProblem: true);
                continue;
            }
            foreach (var file in installed.Files)
                repository.SaveFont(new ProjectFontFile(folder, file.FileName, file.Data));
            Note(family, T("\"{0}\" is now kept with the comic (in its fonts folder), so it's lettered the same on any computer.", family), isProblem: false);
        }
    }

    /// <summary>What the last saves found worth saying, each thing once a session; empties the list.</summary>
    public IReadOnlyList<FontNote> TakeNotes()
    {
        var notes = _notes.ToList();
        _notes.Clear();
        return notes;
    }

    private void Note(string family, string message, bool isProblem)
    {
        lock (Told)
        {
            if (!Told.Add(family + "\n" + isProblem))
                return;
        }
        _notes.Add(new FontNote(message, isProblem));
    }

    private static string Why(FontEmbedding permission) => permission switch
    {
        FontEmbedding.Restricted => T("its maker doesn't allow copies of the font file to be passed on"),
        FontEmbedding.ViewOnly => T("its maker only allows copies in finished documents, not in ones still being worked on"),
        _ => T("its maker only allows its bitmaps to be copied, not its outlines")
    };
}

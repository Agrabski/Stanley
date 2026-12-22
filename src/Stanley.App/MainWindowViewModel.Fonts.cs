using Stanley.App.Diagnostics;
using Stanley.Editors;

namespace Stanley.App;

// The fonts a comic carries with it (docs/lettering-fonts.md §3): loaded when a comic is, and
// whatever saving them had to say - a font now kept with the comic, one that may not be
// copied, one that's missing - told through ShowNotice/ShowProblem, never silently.
public sealed partial class MainWindowViewModel
{
    private string? _missingFonts;

    /// <summary>Makes <paramref name="project"/>'s own fonts the ones the page and the font box use, before anything of it is drawn.</summary>
    private void UseFontsOf(ComicProject project)
    {
        var missing = ComicFonts.Use(project);
        _missingFonts = ComicFonts.MissingNote(missing);
        if (missing.Count > 0)
            AppLog.Info($"\"{project.Title}\" is lettered in fonts that aren't here: {string.Join(", ", missing)}.");
    }

    /// <summary>Says which of the comic's fonts are missing, if any - once it's open and the message line is its own.</summary>
    private void TellMissingFonts()
    {
        if (_missingFonts is { } note)
            ShowProblem(note);
        _missingFonts = null;
    }

    /// <summary>After a save: what happened to the fonts it found (each thing once a session). A problem replaces the message; good news only joins a "Saved to" (<paramref name="afterSaved"/>) or fills an empty line.</summary>
    private void TellFontNotes(bool afterSaved = false)
    {
        if (_project?.Fonts.TakeNotes() is not { Count: > 0 } notes)
            return;
        foreach (var note in notes)
            AppLog.Info(note.Message);

        if (notes.Any(n => n.IsProblem))
        {
            ShowProblem(string.Join(" ", notes.Where(n => n.IsProblem).Select(n => n.Message)));
            return;
        }
        if (IsMessageProblem && Message is not null)
            return;
        var news = string.Join(" ", notes.Select(n => n.Message));
        ShowNotice(afterSaved && Message is { Length: > 0 } saved ? $"{saved}. {news}" : news);
    }
}

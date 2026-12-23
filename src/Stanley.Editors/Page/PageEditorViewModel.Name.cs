using System.Globalization;
using Stanley.Editing.Abstractions;
using static Stanley.Localization.Loc;

namespace Stanley.Editors;

/// <summary>
/// The page's name, shown on its tab: "Page 3", following its place in the comic, until
/// someone gives it one of its own ("The chase") - which then stays with it wherever it moves.
/// </summary>
public sealed partial class PageEditorViewModel
{
    private string AutomaticName => T("Page {0}", PageNumber);

    /// <summary>The page's place in the comic, from 1; the navigator keeps it up to date.</summary>
    public int PageNumber
    {
        get;
        set
        {
            field = value;
            ShowName();
        }
    } = 1;

    /// <summary>
    /// What the tab says. Renaming is one undo step; an empty name is ignored, and typing the
    /// automatic one ("Page 3") goes back to it, so the page is numbered by its place again.
    /// </summary>
    public string TabName
    {
        get => Working.Name ?? AutomaticName;
        set
        {
            var name = (value ?? "").Trim();
            if (name.Length == 0 || name == TabName)
                return;
            Apply(EditResult<PageDocument>.Success(Committed with { Name = name == AutomaticName ? null : name }));
        }
    }

    private void ShowName()
    {
        Title = TabName;
        OnPropertyChanged(nameof(TabName));
    }
}

using Stanley.ProjectModel.Characters;

namespace Stanley.ProjectModel.Issues;

/// <summary>
/// Which fonts something is lettered in: the family names its bubbles, texts (those inside
/// groups too) and a character's prints store. The default lettering font has no name
/// (null), so it's never among them. Used to keep a comic's fonts with it and to say which
/// ones are missing (docs/lettering-fonts.md §3).
/// </summary>
public static class LetteringUse
{
    public static IEnumerable<string> Families(Panel panel) =>
        panel.Bubbles.Select(b => b.FontFamily).Concat(panel.Elements.SelectMany(Families)).Where(f => !string.IsNullOrWhiteSpace(f))!;

    public static IEnumerable<string> Families(PanelElement element) => element switch
    {
        TextElement { Style.FontFamily: { Length: > 0 } family } => [family],
        GroupElement group => group.Children.SelectMany(Families),
        _ => []
    };

    public static IEnumerable<string> Families(CharacterDefinition character) =>
        character.Wardrobe.Stickers.Values.SelectMany(a => a.Sticker.Parts).Select(p => p.Text?.FontFamily).Where(f => !string.IsNullOrWhiteSpace(f))!;

    /// <summary>The names in <paramref name="families"/> once each (whatever their case), trimmed, sorted.</summary>
    public static IReadOnlyList<string> Distinct(IEnumerable<string> families) =>
        families.Select(f => f.Trim()).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
}

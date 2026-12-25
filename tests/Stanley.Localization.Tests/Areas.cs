namespace Stanley.Localization.Tests;

/// <summary>
/// The areas the source is split into for translating (docs/localisation.md §2): each has its own catalogue
/// file per language, so people working on different areas never edit the same one. A source file belongs to
/// the area with the longest matching prefix.
/// </summary>
public static class Areas
{
    public sealed record Area(string Name, string Catalogue, string[] Prefixes);

    public static IReadOnlyList<Area> All { get; } =
    [
        new("app", "app.json", ["src/Stanley.App/"]),
        new("editors-page", "editors-page.json",
        [
            "src/Stanley.Editors/Page/", "src/Stanley.Editors/Inspector/Page", "src/Stanley.Editors/Layers/", "src/Stanley.Editors/Toolbar/Page"
        ]),
        new("editors-characters", "editors-characters.json",
        [
            "src/Stanley.Editors/Characters/", "src/Stanley.Editors/Inspector/Character", "src/Stanley.Editors/Toolbar/Character"
        ]),
        new("editors-shared", "editors-shared.json", ["src/Stanley.Editors/"]),
        new("core", "core.json",
        [
            "src/Stanley.Editing/", "src/Stanley.Editing.Abstractions/", "src/Stanley.EditorFramework/", "src/Stanley.ProjectModel/",
            "src/Stanley.Rendering/", "src/Stanley.StickerLibrary/", "src/Stanley.Localization/"
        ])
    ];

    public static IEnumerable<TheoryDataRow<string>> Names => All.Select(a => new TheoryDataRow<string>(a.Name));

    public static Area Named(string name) => All.Single(a => a.Name == name);

    /// <summary>The area <paramref name="file"/> (relative to the root, forward slashes) belongs to; null for a file outside them all.</summary>
    public static Area? Of(string file) =>
        All.SelectMany(a => a.Prefixes.Select(p => (Area: a, Prefix: p)))
            .Where(x => file.StartsWith(x.Prefix, StringComparison.Ordinal))
            .OrderByDescending(x => x.Prefix.Length)
            .Select(x => x.Area)
            .FirstOrDefault();

    /// <summary>Every text the area's source puts through the UI's language.</summary>
    public static IReadOnlyList<SourceString> Strings(Area area) =>
        [.. SourceStrings.In("src").Where(s => Of(s.File) == area)];
}

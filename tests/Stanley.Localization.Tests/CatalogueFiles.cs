using System.Text.Json;

namespace Stanley.Localization.Tests;

/// <summary>The catalogue files as they are on disk (the same ones Stanley.Localization embeds), for the guard-rail tests.</summary>
public static class CatalogueFiles
{
    public static string Directory(string language) => Path.Combine(SourceStrings.Root, "src", "Stanley.Localization", "Languages", language);

    /// <summary>The languages there are catalogues for.</summary>
    public static IEnumerable<string> Languages =>
        System.IO.Directory.EnumerateDirectories(Path.Combine(SourceStrings.Root, "src", "Stanley.Localization", "Languages")).Select(d => Path.GetFileName(d)!).Order();

    public static IEnumerable<string> Files(string language) => System.IO.Directory.EnumerateFiles(Directory(language), "*.json").Order(StringComparer.Ordinal);

    /// <summary>A file's keys in the order they're written, with their forms (one, or one per plural form).</summary>
    public static IReadOnlyList<(string Key, string[] Forms)> Read(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(file));
        return [.. document.RootElement.EnumerateObject().Select(p => (p.Name,
            p.Value.ValueKind == JsonValueKind.Array ? p.Value.EnumerateArray().Select(v => v.GetString() ?? "").ToArray() : [p.Value.GetString() ?? ""]))];
    }

    /// <summary>Every entry of a language, from all its files.</summary>
    public static Dictionary<string, string[]> All(string language)
    {
        var all = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var (key, forms) in Files(language).SelectMany(Read))
            all[key] = forms;
        return all;
    }
}

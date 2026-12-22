namespace Stanley.ProjectModel.Storage;

/// <summary>
/// One font file a comic carries with it: <c>fonts/&lt;Family&gt;/&lt;FileName&gt;</c> at the
/// project's root (docs/lettering-fonts.md §3). <paramref name="Family"/> is the folder's name -
/// the family name bubbles and texts store, so the folder says which font it is for.
/// </summary>
public sealed record ProjectFontFile(string Family, string FileName, byte[] Data);

/// <summary>
/// Reads and writes a project's <c>fonts/</c> folder. Just files: what's in them is the
/// renderer's business (this project knows nothing about fonts). A font is only ever added -
/// another issue than the open one may be lettered in it - so dropping one from a comic is
/// deleting its folder by hand.
/// </summary>
internal static class ProjectFonts
{
    /// <summary>Bigger than any font file worth carrying; a bigger one isn't read (the same limit the renderer copies by).</summary>
    public const long MaxFileBytes = 32 * 1024 * 1024;

    private const int MaxFiles = 256;
    private static readonly string[] Extensions = [".ttf", ".otf", ".ttc"];

    /// <summary>
    /// The lines a new project's <c>.gitattributes</c> gets for font files: binary, but not
    /// LFS - a font is small, never changes, and a clone that came without its LFS files
    /// would letter in the wrong font.
    /// </summary>
    public const string GitAttributes = "*.ttf binary\n*.otf binary\n*.ttc binary\n";

    public static bool IsFontFileName(string name) =>
        name == Path.GetFileName(name) && Extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<ProjectFontFile> Load(string root)
    {
        var fonts = new List<ProjectFontFile>();
        foreach (var (family, path) in Files(root))
        {
            if (fonts.Count >= MaxFiles)
                break;
            try
            {
                if (new FileInfo(path).Length <= MaxFileBytes)
                    fonts.Add(new ProjectFontFile(family, Path.GetFileName(path), File.ReadAllBytes(path)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A font that can't be read is a font the comic doesn't have: it's reported as missing.
            }
        }
        return fonts;
    }

    public static IReadOnlyList<string> Families(string root) =>
        Files(root).Select(f => f.Family).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    public static void Save(string root, ProjectFontFile font)
    {
        if (!IsFontFileName(font.FileName))
            throw new ArgumentException($"'{font.FileName}' isn't a font file name.", nameof(font));
        if (font.Family.Length == 0 || font.Family != Path.GetFileName(font.Family) || font.Family is "." or "..")
            throw new ArgumentException($"'{font.Family}' can't be a folder's name.", nameof(font));

        var dir = Path.Combine(root, ProjectPaths.FontsDirName, font.Family);
        var path = Path.Combine(dir, font.FileName);
        if (File.Exists(path))
            return;
        Directory.CreateDirectory(dir);
        File.WriteAllBytes(path, font.Data);
    }

    private static IEnumerable<(string Family, string Path)> Files(string root)
    {
        var fontsDir = Path.Combine(root, ProjectPaths.FontsDirName);
        if (!Directory.Exists(fontsDir))
            yield break;
        foreach (var dir in Directory.EnumerateDirectories(fontsDir).Order(StringComparer.Ordinal))
        {
            foreach (var file in Directory.EnumerateFiles(dir).Order(StringComparer.Ordinal))
            {
                if (IsFontFileName(Path.GetFileName(file)))
                    yield return (Path.GetFileName(dir), file);
            }
        }
    }
}

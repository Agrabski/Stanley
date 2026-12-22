using System.Globalization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Sharing;

/// <summary>Which names a shared file may use. Stricter than what a comic's own folder allows: a name has to be safe on every system, not just the one it was made on.</summary>
internal static class ShareFileNames
{
    private const int MaxSegmentLength = 200;

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "con", "prn", "aux", "nul",
        "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
    };

    /// <summary>An id as Stanley makes them - lower-case letters, digits, '_' - since it becomes part of a path. Upper case would be another id here and the same folder on Windows.</summary>
    public static bool IsPlainId(string? id) =>
        id is { Length: > 0 and <= 64 } && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '_');

    /// <summary>One part of a path: no separators, drives, streams, control or invisible characters, "..", or names Windows keeps for devices.</summary>
    public static bool IsSafeSegment(string segment) =>
        segment.Length is > 0 and <= MaxSegmentLength
        && segment[0] is not ('.' or ' ') && segment[^1] is not ('.' or ' ')
        && segment.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) < 0
        && !segment.Any(c => char.IsControl(c) || char.GetUnicodeCategory(c) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
        && !Reserved.Contains(segment.Split('.')[0].TrimEnd());

    /// <summary><c>variants/&lt;variant&gt;/&lt;view&gt;.svg</c> or <c>.png</c>, the only art a sticker is drawn from.</summary>
    public static bool IsStickerArt(string path) =>
        path.Split('/') is ["variants", var variant, var file] && IsSafeSegment(variant)
        && IsArtExtension(file)
        && Enum.GetValues<ViewAngle>().Any(v => StickerAsset.ViewFileStem(v) == Path.GetFileNameWithoutExtension(file));

    private static bool IsArtExtension(string file) => Path.GetExtension(file) is ".svg" or ".png";

    public static bool IsTile(string name) => IsSafeSegment(name) && IsArtExtension(name);

    /// <summary>The id of an <c>&lt;id&gt;-slug</c> folder or <c>&lt;id&gt;-slug.json</c> file, or null if it isn't one.</summary>
    public static string? IdOf(string segment) =>
        segment.IndexOf('-') > 0 && ProjectPaths.EntityIdPart(segment) is var id && IsPlainId(id) ? id : null;

    /// <summary>A readable, never too long folder name for something in the file; reading only looks at the id.</summary>
    public static string Folder(string id, string name)
    {
        var slug = ProjectPaths.Slugify(name.Length > 60 ? name[..60] : name);
        return $"{id}-{slug}";
    }
}

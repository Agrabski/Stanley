using System.Security.Cryptography;
using System.Text;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Storage;

/// <summary>
/// Whether a kept asset in a comic still matches its My Assets copy
/// (docs/asset-packs.md §7.3), generalising docs/my-characters.md §6.3's
/// <c>CharacterFingerprint</c> to every kind: only the file set differs per kind, built by
/// <see cref="CharacterFingerprint"/> and <see cref="ObjectGroupFingerprint"/> below.
/// </summary>
public static class AssetFingerprint
{
    /// <summary>
    /// A SHA-256 over every entry's path, content length and content, in sorted-path order.
    /// Paths must be keyed by id, not a cosmetic on-disk slug, so a rename or a re-slugged
    /// folder never changes the fingerprint; callers pass already-canonical bytes (JSON via
    /// <see cref="ProjectJson.Serialize{T}"/>, already sorted-key/indented; art via
    /// <see cref="CanonicalBytes"/>, which normalises SVG line endings) so a Windows
    /// checkout with <c>core.autocrlf</c> doesn't look like a change either.
    /// </summary>
    public static string Compute(IReadOnlyDictionary<string, byte[]> files)
    {
        using var buffer = new MemoryStream();
        foreach (var (path, bytes) in files.OrderBy(kv => kv.Key, StringComparer.Ordinal))
        {
            buffer.Write(Encoding.UTF8.GetBytes(path));
            buffer.Write(BitConverter.GetBytes(bytes.Length));
            buffer.Write(bytes);
        }
        return "sha256:" + Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    /// <summary>The canonical bytes of one art file: raw for a PNG, newline-normalised UTF-8 for an SVG.</summary>
    public static byte[] CanonicalBytes(ArtFile file) =>
        file.IsSvg ? Encoding.UTF8.GetBytes(NormalizeLineEndings(file.Text!)) : file.Bytes ?? [];

    private static string NormalizeLineEndings(string text) => text.Replace("\r\n", "\n").Replace("\r", "\n");

    /// <summary>
    /// <c>character.json</c> (without <see cref="CharacterDefinition.MyAssetsVersion"/>) plus
    /// every sticker's <c>sticker.json</c> and art, the pattern tiles, and every look -
    /// exactly docs/my-characters.md §6.3's file set.
    /// </summary>
    public static string CharacterFingerprint(CharacterDefinition character)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["character.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(character with { MyAssetsVersion = null }))
        };
        foreach (var asset in character.Wardrobe.Stickers.Values)
            AddSticker(files, $"stickers/{asset.Id.Value}/", asset);
        foreach (var (name, tile) in character.Wardrobe.Tiles)
            files[$"patterns/{name}"] = CanonicalBytes(tile);
        foreach (var revision in character.Revisions.Values)
            files[$"revisions/{revision.Id.Value}.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(revision));
        return Compute(files);
    }

    private static void AddSticker(Dictionary<string, byte[]> files, string dir, StickerAsset asset)
    {
        files[dir + "sticker.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(asset.Sticker));
        foreach (var (relative, file) in asset.Files)
            files[dir + relative] = CanonicalBytes(file);
    }

    /// <summary>A kept sticker: <c>sticker.json</c> and its art.</summary>
    public static string StickerFingerprint(StickerAsset asset)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        AddSticker(files, "", asset);
        return Compute(files);
    }

    /// <summary>A kept pattern: <c>pattern.json</c> and its tile.</summary>
    public static string PatternFingerprint(PatternAsset pattern) =>
        Compute(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["pattern.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(pattern)),
            [pattern.TileFileName] = CanonicalBytes(pattern.Tile)
        });

    /// <summary>
    /// A kept shape: its outline and hand-placed sockets only. The name is left out - a
    /// character's copy of the shape has none, so renaming it in My Assets is no change - and
    /// so are <see cref="ModuleShape.Source"/> and <see cref="ModuleShape.MyAssetsVersion"/>.
    /// </summary>
    public static string ShapeFingerprint(ShapeAsset shape) =>
        Compute(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["shape.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(shape.Shape with { Source = null, MyAssetsVersion = null }))
        });

    /// <summary><c>group.json</c> (without <see cref="ObjectGroup.MyAssetsVersion"/>) plus its art files.</summary>
    public static string ObjectGroupFingerprint(ObjectGroup group)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["group.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(group with { MyAssetsVersion = null }))
        };
        AddArt(files, group.ArtFiles);
        return Compute(files);
    }

    private static void AddArt(Dictionary<string, byte[]> files, IReadOnlyDictionary<string, ArtFile> pictures)
    {
        foreach (var (name, art) in pictures)
            files[$"art/{name}"] = CanonicalBytes(art);
    }

    public static string PoseFingerprint(Pose pose) =>
        Compute(new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["pose.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(pose)) });

    /// <summary>A kept background: <c>background.json</c> and its picture.</summary>
    public static string BackgroundFingerprint(BackgroundAsset background)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["background.json"] = Encoding.UTF8.GetBytes(ProjectJson.Serialize(background)) };
        AddArt(files, background.ArtFiles);
        return Compute(files);
    }
}

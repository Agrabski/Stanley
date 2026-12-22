using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Storage;

/// <summary>Reads and writes one sticker's folder - <c>sticker.json</c> and its art, byte for byte - the same in a character's wardrobe as in My Assets.</summary>
internal static class StickerFolder
{
    public static StickerAsset Read(string dir)
    {
        var json = Path.Combine(dir, ProjectPaths.StickerFileName);
        var sticker = ProjectJson.Read<Sticker>(json).Normalized();
        var files = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
            .Where(f => !string.Equals(Path.GetFullPath(f), Path.GetFullPath(json), StringComparison.Ordinal))
            .ToDictionary(f => Path.GetRelativePath(dir, f).Replace('\\', '/'), ArtFileIO.ReadArtFile, StringComparer.Ordinal);
        return new StickerAsset(sticker, files);
    }

    public static void Write(string dir, StickerAsset asset)
    {
        var json = Path.Combine(dir, ProjectPaths.StickerFileName);
        ProjectJson.Write(json, asset.Sticker);
        ArtFileIO.WriteFiles(dir, asset.Files, keep: json);
    }
}

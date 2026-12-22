using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Storage;

/// <summary>Reads and writes one kept background's folder: <c>background.json</c> and, for a picture, its <c>art/</c>.</summary>
internal static class BackgroundFolder
{
    public static BackgroundAsset Read(string dir) =>
        ProjectJson.Read<BackgroundAsset>(Path.Combine(dir, ProjectPaths.BackgroundFileName)) with { ArtFiles = ArtFileIO.ReadFlat(Path.Combine(dir, ProjectPaths.ArtDirName)) };

    public static void Write(string dir, BackgroundAsset asset)
    {
        ProjectJson.Write(Path.Combine(dir, ProjectPaths.BackgroundFileName), asset);
        var art = Path.Combine(dir, ProjectPaths.ArtDirName);
        if (asset.ArtFiles.Count == 0 && !Directory.Exists(art))
            return;
        Directory.CreateDirectory(art);
        ArtFileIO.WriteFiles(art, asset.ArtFiles, keep: null);
    }
}

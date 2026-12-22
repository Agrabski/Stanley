using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Storage;

/// <summary>Reads and writes one kept pattern's folder: <c>pattern.json</c> and its tile.</summary>
internal static class PatternFolder
{
    public static PatternAsset Read(string dir)
    {
        var tile = new[] { ".svg", ".png" }.Select(e => Path.Combine(dir, PatternAsset.TileFileStem + e)).FirstOrDefault(File.Exists)
            ?? throw new FileNotFoundException($"'{dir}' has no tile.");
        return ProjectJson.Read<PatternAsset>(Path.Combine(dir, ProjectPaths.PatternFileName)) with { Tile = ArtFileIO.ReadArtFile(tile) };
    }

    public static void Write(string dir, PatternAsset asset)
    {
        var json = Path.Combine(dir, ProjectPaths.PatternFileName);
        ProjectJson.Write(json, asset);
        ArtFileIO.WriteFiles(dir, new Dictionary<string, ArtFile> { [asset.TileFileName] = asset.Tile }, keep: json);
    }
}

using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Objects;

namespace Stanley.Editing;

/// <summary>Patterns and textures in My Assets (docs/asset-packs.md §10.5).</summary>
public static class KeptPatterns
{
    /// <summary>The pattern as a fabric to draw a piece of cloth in, its tile called <see cref="PatternAsset.TileFileName"/>.</summary>
    public static Fabric AsFabric(PatternAsset pattern) => pattern.ShadesTheColor
        ? new Fabric(Texture: new TextureFill(TextureKind.Tile, 0.9, Tile: pattern.TileFileName))
        : new Fabric(new PatternFill(PatternKind.Tile, [], Tile: pattern.TileFileName));
}

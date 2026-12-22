using System.Text.Json.Serialization;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;

namespace Stanley.ProjectModel.Objects;

/// <summary>
/// <c>patterns/&lt;id&gt;-slug/</c> in My Assets (docs/asset-packs.md §5, §10.5): a tile the user
/// drew or imported for clothes, kept so every character's pattern (or texture) gallery offers
/// it. <c>pattern.json</c> says what it's called; the tile is <c>tile.svg</c> or <c>tile.png</c>
/// beside it.
/// </summary>
/// <param name="IsTexture">Laid over the colour as shade rather than as a pattern in its own colours. Absent for a pattern.</param>
public sealed record PatternAsset(PatternAssetId Id, string Name, bool? IsTexture = null)
{
    [JsonIgnore]
    public ArtFile Tile { get; init; } = ArtFile.Svg("");

    public const string TileFileStem = "tile";

    /// <summary>What <see cref="Tile"/>'s file is called.</summary>
    [JsonIgnore]
    public string TileFileName => TileFileStem + (Tile.IsSvg ? ".svg" : ".png");

    [JsonIgnore]
    public bool ShadesTheColor => IsTexture == true;
}

using System.Text.Json.Serialization;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Issues;

/// <summary>
/// What a generated drawing was made from (docs/generators.md): kept on its
/// <see cref="GroupElement"/> so its settings can still be changed after it's on the page. The
/// same recipe always draws the same thing. The group's shapes stay the drawing itself - nothing
/// is generated when a file is opened, only when somebody changes the recipe.
/// </summary>
/// <param name="Seed">Which of the endless variations this is; "Shuffle" just changes it.</param>
/// <param name="Color">The main colour (leaves, petals, walls); null lets the seed pick one that suits.</param>
/// <param name="Accent">The second colour (trunk, stem, roof); null lets the seed pick one that suits.</param>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "generator")]
[JsonDerivedType(typeof(PlantRecipe), "plant")]
[JsonDerivedType(typeof(BuildingRecipe), "building")]
public abstract record GeneratorRecipe(int Seed, ColorValue? Color, ColorValue? Accent);

/// <summary>The plants <see cref="PlantRecipe"/> can draw.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<PlantKind>))]
public enum PlantKind
{
    Tree,
    Pine,
    BareTree,
    Palm,
    Bush,
    Flowers,
    Grass,
    Cactus
}

/// <param name="Fullness">From sparse (0) to lush (1): the size of a crown, how many tiers, branches, blossoms, blades or arms.</param>
public sealed record PlantRecipe(PlantKind Kind, int Seed, double Fullness = 0.5, ColorValue? Color = null, ColorValue? Accent = null)
    : GeneratorRecipe(Seed, Color, Accent);

/// <summary>The buildings <see cref="BuildingRecipe"/> can draw, all seen from straight in front.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<BuildingKind>))]
public enum BuildingKind
{
    TownHouse,
    Cottage,
    Shop,
    Apartments,
    Skyscraper
}

/// <summary>What a building has on top; not every kind takes every one.</summary>
[JsonConverter(typeof(CamelCaseEnumConverter<BuildingRoof>))]
public enum BuildingRoof
{
    /// <summary>Its gable to the street: a triangle.</summary>
    Gable,

    /// <summary>Sloping up from the street; a point on a skyscraper.</summary>
    Hipped,

    /// <summary>Steep, with dormer windows.</summary>
    Mansard,
    Flat,

    /// <summary>A gable climbing in steps, as in Amsterdam; setbacks on a skyscraper.</summary>
    Stepped
}

[JsonConverter(typeof(CamelCaseEnumConverter<BuildingWalls>))]
public enum BuildingWalls
{
    Plain,
    Brick,
    Stone,

    /// <summary>Half-timbered: dark beams with plaster between.</summary>
    Timber
}

[JsonConverter(typeof(CamelCaseEnumConverter<BuildingWindows>))]
public enum BuildingWindows
{
    Paned,
    Arched,
    Shuttered,
    Wide
}

/// <param name="Floors">How many storeys, the ground floor included.</param>
/// <param name="Bays">How wide, in windows.</param>
public sealed record BuildingRecipe(BuildingKind Kind, int Seed, int Floors, int Bays, BuildingRoof Roof, BuildingWalls Walls = BuildingWalls.Plain,
    BuildingWindows Windows = BuildingWindows.Paned, ColorValue? Color = null, ColorValue? Accent = null)
    : GeneratorRecipe(Seed, Color, Accent);

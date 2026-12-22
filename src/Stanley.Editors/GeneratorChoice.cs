using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;

namespace Stanley.Editors;

/// <summary>One tile of a generator gallery (docs/generators.md): a recipe, its name and the very drawing a click on it gives.</summary>
public sealed record GeneratorChoice(GeneratorRecipe Recipe, string? Label = null)
{
    private ObjectGroup? _preview;

    public string Name => Label ?? GeneratorNames.Of(Recipe);

    /// <summary>The recipe drawn small, so its lines come out as fine as a tile needs.</summary>
    public ObjectGroup Preview
    {
        get
        {
            if (_preview is null)
            {
                var (width, height) = Generators.SizeOf(Recipe);
                var scale = 24 / Math.Max(width, height);
                _preview = new ObjectGroup(ObjectGroupId.New(), Name, Generators.Create(Recipe, new Rect2D(0, 0, width * scale, height * scale)).Children);
            }
            return _preview;
        }
    }
}

/// <summary>What generated things, and the two colours of each, are called.</summary>
public static class GeneratorNames
{
    public static string Of(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => plant.Kind switch
        {
            PlantKind.BareTree => "Bare tree",
            _ => plant.Kind.ToString()
        },
        BuildingRecipe building => building.Kind == BuildingKind.TownHouse ? "Town house" : building.Kind.ToString(),
        _ => "Drawing"
    };

    public static string Of(BuildingRoof roof) => roof switch
    {
        BuildingRoof.Hipped => "Sloping",
        BuildingRoof.Mansard => "With dormers",
        _ => roof.ToString()
    };

    /// <summary>What <see cref="GeneratorRecipe.Color"/> colours.</summary>
    public static string Color(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => plant.Kind switch
        {
            PlantKind.BareTree => "Bark",
            PlantKind.Flowers => "Petals",
            PlantKind.Grass => "Grass",
            PlantKind.Cactus => "Cactus",
            _ => "Leaves"
        },
        BuildingRecipe { Kind: BuildingKind.Skyscraper } => "Glass",
        BuildingRecipe => "Wall color",
        _ => "Color"
    };

    /// <summary>What <see cref="GeneratorRecipe.Accent"/> colours; null for something of one colour.</summary>
    public static string? Accent(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => plant.Kind switch
        {
            PlantKind.BareTree => null,
            PlantKind.Bush => "Blossom",
            PlantKind.Flowers => "Stems",
            PlantKind.Grass => "Seed heads",
            PlantKind.Cactus => "Flower",
            _ => "Trunk"
        },
        BuildingRecipe { Kind: BuildingKind.Skyscraper } => "Frame",
        BuildingRecipe { Roof: BuildingRoof.Stepped } building => building.Kind == BuildingKind.Shop ? "Awning" : null,
        BuildingRecipe { Roof: BuildingRoof.Flat } building => building.Kind == BuildingKind.Apartments ? null : "Cornice",
        BuildingRecipe => "Roof color",
        _ => null
    };
}

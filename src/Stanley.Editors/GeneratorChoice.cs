using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using static Stanley.Localization.Loc;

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
            PlantKind.Tree => T("Tree"),
            PlantKind.Pine => T("Pine"),
            PlantKind.BareTree => T("Bare tree"),
            PlantKind.Palm => T("Palm"),
            PlantKind.Bush => T("Bush"),
            PlantKind.Flowers => T("Flowers"),
            PlantKind.Grass => T("Grass"),
            PlantKind.Cactus => T("Cactus"),
            _ => plant.Kind.ToString()
        },
        BuildingRecipe building => building.Kind switch
        {
            BuildingKind.TownHouse => T("Town house"),
            BuildingKind.Cottage => T("Cottage"),
            BuildingKind.Shop => T("Shop"),
            BuildingKind.Apartments => T("Apartments"),
            BuildingKind.Skyscraper => T("Skyscraper"),
            _ => building.Kind.ToString()
        },
        _ => T("Drawing")
    };

    public static string Of(BuildingRoof roof) => roof switch
    {
        BuildingRoof.Gable => T("Gable"),
        BuildingRoof.Hipped => T("Sloping"),
        BuildingRoof.Mansard => T("With dormers"),
        BuildingRoof.Flat => T("Flat"),
        BuildingRoof.Stepped => T("Stepped"),
        _ => roof.ToString()
    };

    /// <summary>What <see cref="GeneratorRecipe.Color"/> colours.</summary>
    public static string Color(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => plant.Kind switch
        {
            PlantKind.BareTree => T("Bark"),
            PlantKind.Flowers => T("Petals"),
            PlantKind.Grass => T("Grass"),
            PlantKind.Cactus => T("Cactus"),
            _ => T("Leaves")
        },
        BuildingRecipe { Kind: BuildingKind.Skyscraper } => T("Glass"),
        BuildingRecipe => T("Wall color"),
        _ => T("Color")
    };

    /// <summary>What <see cref="GeneratorRecipe.Accent"/> colours; null for something of one colour.</summary>
    public static string? Accent(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => plant.Kind switch
        {
            PlantKind.BareTree => null,
            PlantKind.Bush => T("Blossom"),
            PlantKind.Flowers => T("Stems"),
            PlantKind.Grass => T("Seed heads"),
            PlantKind.Cactus => T("Flower"),
            _ => T("Trunk")
        },
        BuildingRecipe { Kind: BuildingKind.Skyscraper } => T("Frame"),
        BuildingRecipe { Roof: BuildingRoof.Stepped } building => building.Kind == BuildingKind.Shop ? T("Awning") : null,
        BuildingRecipe { Roof: BuildingRoof.Flat } building => building.Kind == BuildingKind.Apartments ? null : T("Cornice"),
        BuildingRecipe => T("Roof color"),
        _ => null
    };
}

using Stanley.Editing;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;

namespace Stanley.Editors;

/// <summary>One tile of a generator gallery (docs/generators.md): a recipe, its name and the very drawing a click on it gives.</summary>
public sealed record GeneratorChoice(GeneratorRecipe Recipe)
{
    private ObjectGroup? _preview;

    public string Name => GeneratorNames.Of(Recipe);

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
        _ => "Drawing"
    };

    /// <summary>What <see cref="GeneratorRecipe.Color"/> colours.</summary>
    public static string Color(GeneratorRecipe recipe) => recipe is PlantRecipe plant
        ? plant.Kind switch
        {
            PlantKind.BareTree => "Bark",
            PlantKind.Flowers => "Petals",
            PlantKind.Grass => "Grass",
            PlantKind.Cactus => "Cactus",
            _ => "Leaves"
        }
        : "Color";

    /// <summary>What <see cref="GeneratorRecipe.Accent"/> colours; null for something of one colour.</summary>
    public static string? Accent(GeneratorRecipe recipe) => recipe is PlantRecipe plant
        ? plant.Kind switch
        {
            PlantKind.BareTree => null,
            PlantKind.Bush => "Blossom",
            PlantKind.Flowers => "Stems",
            PlantKind.Grass => "Seed heads",
            PlantKind.Cactus => "Flower",
            _ => "Trunk"
        }
        : null;
}

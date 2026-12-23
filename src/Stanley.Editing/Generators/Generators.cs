using Stanley.Editing.Abstractions;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using static Stanley.Localization.Loc;

namespace Stanley.Editing;

/// <summary>
/// Drawings Stanley makes by itself from a few settings (docs/generators.md): a
/// <see cref="GeneratorRecipe"/> in, an ordinary <see cref="GroupElement"/> of ordinary shapes out,
/// carrying its recipe so it can be made again with other settings. Pure functions: the same recipe
/// and box always give the same shapes.
/// </summary>
public static class Generators
{
    /// <summary>The smallest a generated drawing can be made, each way.</summary>
    public const double MinSizeMm = 4;

    /// <summary>How much of its panel's height something 100 units tall - a tree - gets when it's put in one.</summary>
    private const double PanelShare = 0.85;

    /// <summary>How big the recipe is drawn, in units a tree is about 100 tall in. Follows from its settings and never from its seed, so shuffling keeps the size and one more floor makes a building taller.</summary>
    public static (double Width, double Height) SizeOf(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => PlantSketcher.Size(plant),
        BuildingRecipe building => BuildingSketcher.Size(building),
        _ => (100, 100)
    };

    /// <summary>The two colours the recipe is drawn in - its own, or the ones its seed picked.</summary>
    public static (ColorValue Main, ColorValue Accent) ColorsOf(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => PlantSketcher.Palette(plant),
        BuildingRecipe building => BuildingSketcher.Palette(building),
        _ => (Sketch.InkColor, Sketch.InkColor)
    };

    internal static Sketch Draw(GeneratorRecipe recipe) => recipe switch
    {
        PlantRecipe plant => PlantSketcher.Draw(plant),
        BuildingRecipe building => BuildingSketcher.Draw(building),
        _ => new Sketch()
    };

    /// <summary>A building of a kind as they come: the seed picks how many floors and bays, what roof, walls and windows.</summary>
    public static BuildingRecipe Building(BuildingKind kind, int seed) => BuildingSketcher.Typical(kind, seed);

    /// <summary>The recipe with whatever its kind of building can't have - twelve floors on a cottage - brought to the nearest it can.</summary>
    public static BuildingRecipe Fitting(BuildingRecipe recipe) => BuildingSketcher.Fitting(recipe);

    /// <summary>The fewest and most storeys a kind of building can have.</summary>
    public static (int Low, int High) FloorsOf(BuildingKind kind) => BuildingSketcher.Floors(kind);

    /// <summary>The narrowest and widest a kind of building can be, in windows.</summary>
    public static (int Low, int High) BaysOf(BuildingKind kind) => BuildingSketcher.Bays(kind);

    /// <summary>The roofs a kind of building can have.</summary>
    public static IReadOnlyList<BuildingRoof> RoofsOf(BuildingKind kind) => BuildingSketcher.RoofsFor(kind);

    /// <summary>The recipe drawn to fill <paramref name="box"/>, page millimetres.</summary>
    public static GroupElement Create(GeneratorRecipe recipe, Rect2D box, ElementLayer layer = ElementLayer.Background)
    {
        var id = ElementId.New();
        return new GroupElement(id, layer, Draw(recipe).ToShapes(box, layer, id)) { Recipe = recipe };
    }

    /// <summary>
    /// The recipe drawn for a panel: standing near the bottom of it, as big as such a thing would be
    /// next to a character, behind the characters like any scenery. Steps aside for what stands
    /// there already (<paramref name="taken"/>), so a few clicks make a row.
    /// </summary>
    public static GroupElement Place(GeneratorRecipe recipe, Rect2D panel, IReadOnlyList<Rect2D>? taken = null)
    {
        var (width, height) = SizeOf(recipe);
        var tall = Math.Min(panel.Height, panel.Width * 1.6);
        var scale = Math.Min(tall * PanelShare / Math.Max(height, 100), panel.Width * (recipe is BuildingRecipe ? 0.6 : 0.9) / width);
        (width, height) = (Math.Max(width * scale, MinSizeMm), Math.Max(height * scale, MinSizeMm));
        var top = panel.Bottom - panel.Height * 0.05 - height;
        var crowded = double.MaxValue;
        var left = 0.0;
        foreach (var across in new[] { 0.5, 0.24, 0.76, 0.37, 0.63, 0.12, 0.88 })
        {
            var x = panel.Left + panel.Width * across;
            // Half a tree is fine at a panel's edge, but a house should show its door.
            if (recipe is BuildingRecipe)
                x = Math.Clamp(x, panel.Left + width / 2, panel.Right - width / 2);
            var here = (taken ?? []).Sum(t => Math.Max(0, 1 - Math.Abs(t.MidX - x) / (width * 0.75)));
            if (here < crowded - 1e-9)
                (crowded, left) = (here, x - width / 2);
        }
        return Create(recipe, new Rect2D(left, top, width, height));
    }

    /// <summary>
    /// The group drawn again to another recipe, in its place: the same box, turn, layer and identity.
    /// Settings that change what size the thing is (a floor more, a fuller crown) grow or shrink the
    /// box by as much, from the middle of its foot - so nothing gets squashed, and a drawing the
    /// user has stretched stays as stretched. Given <paramref name="within"/>, it's kept from
    /// outgrowing that: a cottage made a skyscraper is a small one, not one with its top cut off.
    /// </summary>
    public static GroupElement Change(GroupElement group, GeneratorRecipe recipe, Rect2D? within = null)
    {
        if (group.Recipe is not { } was || recipe == was)
            return group;
        var box = PanelElements.Bounds(group);
        var (before, after) = (SizeOf(was), SizeOf(recipe));
        var width = Math.Max(box.Width * after.Width / before.Width, MinSizeMm);
        var height = Math.Max(box.Height * after.Height / before.Height, MinSizeMm);
        if (within is { } room)
        {
            var fit = Math.Min(1, Math.Min(Math.Max(room.Width, box.Width) / width, Math.Max(room.Height * 0.95, box.Height) / height));
            (width, height) = (Math.Max(width * fit, MinSizeMm), Math.Max(height * fit, MinSizeMm));
        }
        if (Math.Abs(width - box.Width) > 1e-9 || Math.Abs(height - box.Height) > 1e-9)
            box = new Rect2D(box.MidX - width / 2, box.Bottom - height, width, height);
        var drawn = group with { Recipe = recipe, Children = Draw(recipe).ToShapes(box, group.Layer, group.Id) };
        return ElementRotation.KeepAnchored(group, drawn);
    }

    /// <summary>The next variation of the same thing.</summary>
    public static GeneratorRecipe Shuffle(GeneratorRecipe recipe) => recipe with { Seed = unchecked(recipe.Seed + 1) };

    /// <summary>
    /// Stretches a generated group's shapes into <paramref name="bounds"/>, whatever they are -
    /// nothing is drawn again. Unlike other groups its smallest pieces don't stop it getting small,
    /// and its lines get finer or bolder with it, as they would have been drawn at that size.
    /// </summary>
    internal static EditResult<GroupElement> Resize(GroupElement group, Rect2D bounds)
    {
        if (bounds.Width < MinSizeMm - 1e-9 || bounds.Height < MinSizeMm - 1e-9)
            return EditResult<GroupElement>.Failure(T("This must be at least {0}x{0}mm.", MinSizeMm));
        var from = PanelElements.Bounds(group);
        var pen = Sketch.PenMm(bounds.Height) / Sketch.PenMm(from.Height);
        return EditResult<GroupElement>.Success(group with
        {
            Children = group.Children.Select(child => child is ShapeElement shape
                ? shape with { Anchors = AnchorRing.Rescale(shape.Anchors, from, bounds), Style = shape.Style with { StrokeWidthMm = Math.Round(shape.Style.StrokeWidthMm * pen, 3) } }
                : child).ToList()
        });
    }
}

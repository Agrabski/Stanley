using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.Editing.Tests;

/// <summary>Scenery drawn from a recipe (docs/generators.md): always the same for the same recipe, ordinary shapes, never broken whatever the seed, and changed in place.</summary>
public class GeneratorsTests
{
    private static readonly ColorValue Red = ColorValue.FromHex("#ff0000");

    /// <summary>Every kind at a few settings; seeds are gone through in the tests themselves.</summary>
    public static TheoryData<GeneratorRecipe> Recipes()
    {
        var data = new TheoryData<GeneratorRecipe>();
        foreach (var kind in Enum.GetValues<PlantKind>())
            foreach (var fullness in new[] { 0, 0.5, 1 })
                data.Add(new PlantRecipe(kind, 1, fullness));
        foreach (var kind in Enum.GetValues<BuildingKind>())
        {
            data.Add(Generators.Building(kind, 1));
            var (floors, bays, roofs) = (Generators.FloorsOf(kind), Generators.BaysOf(kind), Generators.RoofsOf(kind));
            for (var i = 0; i < Math.Max(4, roofs.Count); i++)
                data.Add(new BuildingRecipe(kind, 1, i % 2 == 0 ? floors.High : floors.Low, i % 2 == 0 ? bays.High : bays.Low, roofs[i % roofs.Count],
                    (BuildingWalls)(i % 4), (BuildingWindows)(i % 4)));
        }
        return data;
    }

    private static IEnumerable<GeneratorRecipe> Seeds(GeneratorRecipe recipe, int count) => Enumerable.Range(1, count).Select(seed => recipe with { Seed = seed * 37 });

    private static Rect2D NaturalBox(GeneratorRecipe recipe, double x = 20, double y = 30)
    {
        var (width, height) = Generators.SizeOf(recipe);
        return new Rect2D(x, y, width * 0.6, height * 0.6);
    }

    /// <summary>What's drawn, whatever its ids.</summary>
    private static string Drawing(GroupElement group) =>
        string.Join("\n", group.Children.Cast<ShapeElement>().Select(s => $"{s.Style} {s.Closed} {string.Join(" ", s.Anchors)}"));

    private static void AssertBox(Rect2D expected, Rect2D actual, double tolerance = 0.03)
    {
        Assert.Equal(expected.Left, actual.Left, tolerance);
        Assert.Equal(expected.Top, actual.Top, tolerance);
        Assert.Equal(expected.Right, actual.Right, tolerance);
        Assert.Equal(expected.Bottom, actual.Bottom, tolerance);
    }

    private static double Area(ShapeElement shape)
    {
        const int samples = 400;
        var points = Enumerable.Range(0, samples).Select(i => AnchorRing.PointAt(shape.Anchors, (double)i / samples)).ToList();
        return Math.Abs(points.Select((p, i) => p.X * points[(i + 1) % samples].Y - points[(i + 1) % samples].X * p.Y).Sum()) / 2;
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void The_same_recipe_always_draws_the_same_and_another_seed_something_else(GeneratorRecipe recipe)
    {
        var box = NaturalBox(recipe);
        Assert.Equal(Drawing(Generators.Create(recipe, box)), Drawing(Generators.Create(recipe, box)));
        Assert.NotEqual(Drawing(Generators.Create(recipe, box)), Drawing(Generators.Create(Generators.Shuffle(recipe), box)));
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void Every_seed_fills_its_box_with_a_modest_number_of_plain_shapes_all_on_one_layer(GeneratorRecipe recipe)
    {
        var box = NaturalBox(recipe);
        foreach (var each in Seeds(recipe, 60))
        {
            var group = Generators.Create(each, box, ElementLayer.Foreground);
            AssertBox(box, PanelElements.Bounds(group));
            Assert.InRange(group.Children.Count, 3, 110);
            Assert.All(group.Children, child =>
            {
                var shape = Assert.IsType<ShapeElement>(child);
                Assert.Equal(ElementLayer.Foreground, shape.Layer);
                Assert.All(shape.Anchors, a => Assert.True(double.IsFinite(a.Point.X + a.Point.Y + a.InHandle.X + a.InHandle.Y + a.OutHandle.X + a.OutHandle.Y)));
                Assert.True(!shape.Closed || shape.Anchors.Count > 2 && shape.Style.Fill is not null);
            });
            Assert.Equal(group.Children.Count, group.Children.Select(c => c.Id).Distinct().Count());
        }
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void No_seed_is_drawn_so_far_from_its_size_that_fitting_the_box_would_squash_it(GeneratorRecipe recipe)
    {
        var (width, height) = Generators.SizeOf(recipe);
        foreach (var each in Seeds(recipe, 200))
        {
            var drawn = Generators.Draw(each).Bounds;
            Assert.InRange(drawn.Width / drawn.Height / (width / height), 0.72, 1.4);
        }
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void Every_piece_stands_on_the_ground_or_is_joined_to_one_that_does(GeneratorRecipe recipe)
    {
        foreach (var each in Seeds(recipe, 40))
        {
            var boxes = Generators.Create(each, NaturalBox(recipe)).Children.Select(PanelElements.Bounds).ToList();
            var ground = boxes.Max(b => b.Bottom);
            var reached = Enumerable.Range(0, boxes.Count).Where(i => boxes[i].Bottom > ground - 1).ToHashSet();
            for (var grew = true; grew;)
            {
                grew = false;
                for (var i = 0; i < boxes.Count; i++)
                    if (!reached.Contains(i) && reached.Any(r => boxes[r].Left <= boxes[i].Right && boxes[i].Left <= boxes[r].Right && boxes[r].Top <= boxes[i].Bottom && boxes[i].Top <= boxes[r].Bottom))
                        grew |= reached.Add(i);
            }
            Assert.Equal(boxes.Count, reached.Count);
        }
    }

    [Theory]
    [InlineData(PlantKind.Tree)]
    [InlineData(PlantKind.Bush)]
    public void A_mass_of_leaves_is_one_sound_ring_whatever_the_seed(PlantKind kind)
    {
        foreach (var each in Seeds(new PlantRecipe(kind, 1), 200))
        {
            var shapes = Generators.Create(each, new Rect2D(0, 0, 100, 100)).Children.Cast<ShapeElement>().ToList();
            var leaves = shapes[kind == PlantKind.Tree ? shapes.FindIndex(1, s => s.Style.Stroke is not null && s.Closed) : 0];
            var box = PanelElements.Bounds(leaves);
            // A disc fills about 0.785 of its box; a ring that crossed itself or lost a scallop would fall well short.
            Assert.InRange(Area(leaves) / (box.Width * box.Height), 0.62, 0.95);
        }
    }

    [Theory]
    [MemberData(nameof(Recipes))]
    public void A_building_stays_within_its_walls_and_its_windows_clear_of_each_other(GeneratorRecipe recipe)
    {
        if (recipe is not BuildingRecipe { Kind: not BuildingKind.Skyscraper } building)
            return;
        var (width, height) = Generators.SizeOf(recipe);
        var glass = new[] { "#a5cbdb", "#f7dc8a" }.Select(ColorValue.FromHex).ToList();
        foreach (var each in Seeds(building, 40))
        {
            var shapes = Generators.Create(each, new Rect2D(0, 0, width, height)).Children.Cast<ShapeElement>().ToList();
            Assert.All(shapes.Select(PanelElements.Bounds), b => Assert.True(b.Left > -0.1 && b.Right < width + 0.1 && b.Top > -0.1 && b.Bottom < height + 0.1));
            var windows = shapes.Where(s => s.Style.Fill is { } fill && glass.Contains(fill)).Select(PanelElements.Bounds).ToList();
            Assert.True(windows.Count >= (building.Kind == BuildingKind.Shop ? 1 : building.Floors - 1));
            Assert.All(windows, w => Assert.True(w.Left > 4 && w.Right < width - 4));
            for (var i = 0; i < windows.Count; i++)
                for (var j = 0; j < i; j++)
                    Assert.False(windows[i].Left < windows[j].Right && windows[j].Left < windows[i].Right && windows[i].Top < windows[j].Bottom && windows[j].Top < windows[i].Bottom);
        }
    }

    [Fact]
    public void A_floor_more_makes_a_building_taller_by_a_floor_and_no_wider()
    {
        var recipe = new BuildingRecipe(BuildingKind.TownHouse, 5, 2, 3, BuildingRoof.Gable);
        var group = Generators.Create(recipe, NaturalBox(recipe));

        var taller = Generators.Change(group, recipe with { Floors = 3 });

        var (before, after) = (PanelElements.Bounds(group), PanelElements.Bounds(taller));
        Assert.Equal((before.Left, before.Right, before.Bottom), (after.Left, after.Right, after.Bottom));
        Assert.Equal(28 * 0.6, after.Height - before.Height, 0.05);
    }

    [Fact]
    public void A_building_takes_only_what_its_kind_can_have_whatever_a_file_says()
    {
        var absurd = new BuildingRecipe(BuildingKind.Cottage, 5, 400, -3, BuildingRoof.Stepped, (BuildingWalls)99, (BuildingWindows)99);

        var fitting = Generators.Fitting(absurd);

        Assert.Equal((2, 2, BuildingRoof.Hipped), (fitting.Floors, fitting.Bays, fitting.Roof));
        Assert.Equal(Generators.SizeOf(fitting), Generators.SizeOf(absurd));
        Assert.InRange(Generators.Create(absurd, new Rect2D(0, 0, 40, 40)).Children.Count, 3, 80);
        Assert.All(Enumerable.Range(1, 200).SelectMany(seed => Enum.GetValues<BuildingKind>().Select(kind => Generators.Building(kind, seed))), b => Assert.Equal(b, Generators.Fitting(b)));
    }

    [Fact]
    public void Made_something_far_bigger_it_can_be_kept_inside_its_panel()
    {
        var panel = new Rect2D(0, 0, 100, 100);
        var cottage = Generators.Place(Generators.Building(BuildingKind.Cottage, 3), panel);
        var tower = Generators.Building(BuildingKind.Skyscraper, 3);

        var (width, height) = Generators.SizeOf(tower);
        var box = PanelElements.Bounds(Generators.Change(cottage, tower, panel));

        Assert.True(box.Top >= -0.01);
        Assert.Equal(PanelElements.Bounds(cottage).Bottom, box.Bottom, 0.01);
        Assert.Equal(width / height, box.Width / box.Height, 0.01);
        Assert.True(PanelElements.Bounds(Generators.Change(cottage, tower)).Top < 0);
    }

    [Fact]
    public void Colours_can_be_pinned_and_otherwise_come_from_the_seed()
    {
        var pinned = Generators.Create(new PlantRecipe(PlantKind.Tree, 3, Color: Red), new Rect2D(0, 0, 40, 50));
        Assert.Contains(pinned.Children.Cast<ShapeElement>(), s => s.Style.Fill == Red);

        var greens = Enumerable.Range(1, 30).Select(seed => Generators.Create(new PlantRecipe(PlantKind.Tree, seed), new Rect2D(0, 0, 40, 50)))
            .Select(g => g.Children.Cast<ShapeElement>().Last(s => s.Closed && s.Style.Stroke is not null).Style.Fill).Distinct().Count();
        Assert.True(greens > 3);
    }

    [Fact]
    public void In_a_panel_it_stands_near_the_bottom_behind_the_characters_and_steps_aside_for_others()
    {
        var panel = new Rect2D(10, 20, 120, 80);
        var row = new List<Rect2D>();
        for (var i = 0; i < 3; i++)
        {
            var tree = Generators.Place(new PlantRecipe(PlantKind.Tree, i), panel, row);
            var box = PanelElements.Bounds(tree);
            Assert.Equal(ElementLayer.Background, tree.Layer);
            Assert.InRange(box.Bottom, panel.Top + panel.Height * 0.9, panel.Bottom);
            Assert.InRange(box.Top, panel.Top, panel.Bottom);
            Assert.All(row, other => Assert.True(Math.Abs(other.MidX - box.MidX) > 10));
            row.Add(box);
        }
        Assert.Equal(panel.MidX, row[0].MidX, 0.05);
    }

    [Fact]
    public void Shuffling_keeps_its_box_turn_layer_and_ids()
    {
        var group = Generators.Create(new PlantRecipe(PlantKind.Pine, 5), new Rect2D(20, 30, 25, 50), ElementLayer.Foreground) with { Rotation = 30, SourceId = ObjectGroupId.New() };

        var shuffled = Generators.Change(group, Generators.Shuffle(group.Recipe!));

        Assert.Equal(6, shuffled.Recipe!.Seed);
        Assert.NotEqual(Drawing(group), Drawing(shuffled));
        AssertBox(PanelElements.Bounds(group), PanelElements.Bounds(shuffled));
        Assert.Equal((group.Id, group.Layer, group.Rotation, group.SourceId), (shuffled.Id, shuffled.Layer, shuffled.Rotation, shuffled.SourceId));
        Assert.All(shuffled.Children, c => Assert.Equal(ElementLayer.Foreground, c.Layer));
        Assert.Equal(group.Children[0].Id, shuffled.Children[0].Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    public void A_setting_that_changes_its_size_grows_it_from_the_middle_of_its_foot(double turn)
    {
        var recipe = new PlantRecipe(PlantKind.Tree, 5, 0.2);
        var group = Generators.Create(recipe, NaturalBox(recipe)) with { Rotation = turn };
        Point2D Foot(GroupElement g)
        {
            var frame = PanelElements.Frame(g);
            return frame.ToPage(new Point2D(PanelElements.Bounds(g).MidX, PanelElements.Bounds(g).Bottom));
        }

        var fuller = Generators.Change(group, recipe with { Fullness = 1 });

        Assert.True(PanelElements.Bounds(fuller).Width > PanelElements.Bounds(group).Width + 5);
        Assert.Equal(PanelElements.Bounds(group).Height, PanelElements.Bounds(fuller).Height, 0.05);
        Assert.Equal(Foot(group).X, Foot(fuller).X, 0.05);
        Assert.Equal(Foot(group).Y, Foot(fuller).Y, 0.05);
        // And back again.
        AssertBox(PanelElements.Bounds(group), PanelElements.Bounds(Generators.Change(fuller, recipe)), 0.1);
    }

    [Fact]
    public void Resizing_scales_the_drawing_and_its_lines_down_to_a_few_millimetres_and_keeps_the_recipe()
    {
        var recipe = new PlantRecipe(PlantKind.Flowers, 4, 1);
        var group = Generators.Create(recipe, new Rect2D(10, 10, 80, 60));

        var small = Assert.IsType<GroupElement>(ElementEditing.Resize(group, new Rect2D(10, 10, 8, 6)).Value);

        AssertBox(new Rect2D(10, 10, 8, 6), PanelElements.Bounds(small));
        Assert.Equal(recipe, small.Recipe);
        Assert.True(((ShapeElement)small.Children[0]).Style.StrokeWidthMm < ((ShapeElement)group.Children[0]).Style.StrokeWidthMm);
        // As it would have been drawn at that size in the first place.
        Assert.Equal(((ShapeElement)Generators.Create(recipe, new Rect2D(10, 10, 8, 6)).Children[0]).Style.StrokeWidthMm, ((ShapeElement)small.Children[0]).Style.StrokeWidthMm, 0.01);
        Assert.False(ElementEditing.Resize(group, new Rect2D(10, 10, 2, 60)).IsValid);
    }

    [Fact]
    public void A_copy_keeps_its_recipe_and_taken_apart_it_is_only_shapes()
    {
        var group = Generators.Create(new PlantRecipe(PlantKind.Bush, 4), new Rect2D(10, 10, 40, 25));

        var copy = Assert.IsType<GroupElement>(Clippings.Copy(group));
        Assert.Equal(group.Recipe, copy.Recipe);
        Assert.NotEqual(group.Id, copy.Id);
        Assert.Empty(group.Children.Select(c => c.Id).Intersect(copy.Children.Select(c => c.Id)));

        Assert.All(Grouping.Ungroup(group), child => Assert.IsType<ShapeElement>(child));
    }

    [Fact]
    public void The_recipe_is_saved_with_the_group_and_absent_from_any_other()
    {
        var group = Generators.Create(new PlantRecipe(PlantKind.BareTree, 4, 0.25, Red), new Rect2D(10, 10, 40, 50));
        var panel = new Panel(PanelId.New(), new PanelShape(AnchorRing.Rectangle(new Rect2D(0, 0, 60, 60))), null, [], [], [group, group with { Recipe = null }]);

        var json = ProjectJson.Serialize(panel);
        var read = ProjectJson.Deserialize<Panel>(json);

        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "\"recipe\""));
        Assert.Contains("\"generator\": \"plant\"", json);
        Assert.Contains("\"kind\": \"bareTree\"", json);
        Assert.DoesNotContain("\"accent\"", json);
        Assert.Equal(group.Recipe, ((GroupElement)read.Elements[0]).Recipe);
        Assert.Null(((GroupElement)read.Elements[1]).Recipe);
        Assert.Equal(json, ProjectJson.Serialize(read));

        GeneratorRecipe shop = Generators.Building(BuildingKind.Shop, 8);
        Assert.Contains("\"generator\": \"building\"", ProjectJson.Serialize(shop));
        Assert.Equal(shop, ProjectJson.Deserialize<GeneratorRecipe>(ProjectJson.Serialize(shop)));
    }
}

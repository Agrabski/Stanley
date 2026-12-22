using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing;

/// <summary>
/// Draws a <see cref="BuildingRecipe"/> (docs/generators.md): a front seen straight on, laid out as
/// a grid of floors and bays with a roof on it, standing on y = 0 around x = 0 in the units
/// <see cref="PlantSketcher"/> uses - a house of two floors is about as tall as a tree. All
/// original work.
/// </summary>
internal static class BuildingSketcher
{
    private static readonly ColorValue[] Plaster = Colors("#f0e2c4", "#e6c596", "#d5dfcf", "#e8b79f", "#b9d0d8", "#f2efe6", "#e5c76e", "#cdb0bd", "#a9c2b0");
    private static readonly ColorValue[] Bricks = Colors("#b9674c", "#a85b47", "#c67d58", "#9d5c50", "#c98f66");
    private static readonly ColorValue[] Stones = Colors("#cfc7b4", "#bfbbb0", "#d9ceb3", "#b9bfc0");
    private static readonly ColorValue[] Limewash = Colors("#f3ead3", "#efdfba", "#f7f3e6", "#ecd3ab");
    private static readonly ColorValue[] Roofs = Colors("#a5523d", "#5d6873", "#7d4d3c", "#50605f", "#b8683f", "#6d5a6b");
    private static readonly ColorValue[] Glazing = Colors("#7fb0c9", "#6f97b0", "#8fbab4", "#6484a6", "#a7b8c4");
    private static readonly ColorValue[] Frames = Colors("#e8eaea", "#46525e", "#cdb68c", "#8c98a0");
    private static readonly ColorValue[] Doors = Colors("#3f7470", "#a83f37", "#32507c", "#d9a53a", "#547f4b", "#6b4431");
    private static readonly ColorValue Trim = ColorValue.FromHex("#f6f1e4");
    private static readonly ColorValue Glass = ColorValue.FromHex("#a5cbdb");
    private static readonly ColorValue LitGlass = ColorValue.FromHex("#f7dc8a");
    private static readonly ColorValue Beam = ColorValue.FromHex("#6b4a35");
    private static readonly ColorValue Pots = ColorValue.FromHex("#c0714e");

    private static ColorValue[] Colors(params string[] hex) => hex.Select(ColorValue.FromHex).ToArray();

    // ---------------------------------------------------------------- what each kind can be

    public static (int Low, int High) Floors(BuildingKind kind) => kind switch
    {
        BuildingKind.Cottage => (1, 2),
        BuildingKind.Shop => (1, 4),
        BuildingKind.Apartments => (3, 8),
        BuildingKind.Skyscraper => (8, 40),
        _ => (2, 5)
    };

    public static (int Low, int High) Bays(BuildingKind kind) => kind switch
    {
        BuildingKind.Skyscraper => (3, 8),
        BuildingKind.TownHouse => (2, 4),
        _ => (2, 5)
    };

    public static IReadOnlyList<BuildingRoof> RoofsFor(BuildingKind kind) => kind switch
    {
        BuildingKind.Cottage => [BuildingRoof.Hipped, BuildingRoof.Gable],
        BuildingKind.Apartments => [BuildingRoof.Flat, BuildingRoof.Hipped, BuildingRoof.Mansard],
        BuildingKind.Skyscraper => [BuildingRoof.Flat, BuildingRoof.Hipped, BuildingRoof.Stepped],
        _ => [BuildingRoof.Gable, BuildingRoof.Hipped, BuildingRoof.Mansard, BuildingRoof.Flat, BuildingRoof.Stepped]
    };

    /// <summary>The recipe with everything its kind can't have brought to the nearest it can.</summary>
    public static BuildingRecipe Fitting(BuildingRecipe recipe)
    {
        var kind = Enum.IsDefined(recipe.Kind) ? recipe.Kind : BuildingKind.TownHouse;
        var (floors, bays, roofs) = (Floors(kind), Bays(kind), RoofsFor(kind));
        return recipe with
        {
            Kind = kind,
            Floors = Math.Clamp(recipe.Floors, floors.Low, floors.High),
            Bays = Math.Clamp(recipe.Bays, bays.Low, bays.High),
            Roof = roofs.Contains(recipe.Roof) ? recipe.Roof : roofs[0]
        };
    }

    /// <summary>A typical building of a kind - the seed picks its floors, width, roof, walls and windows too.</summary>
    public static BuildingRecipe Typical(BuildingKind kind, int seed)
    {
        var dice = new SeededDice(seed);
        var (floors, bays) = kind switch
        {
            BuildingKind.Cottage => (dice.Whole(1, 2, 90), 3),
            BuildingKind.Shop => (dice.Whole(2, 3, 90), dice.Whole(2, 3, 91)),
            BuildingKind.Apartments => (dice.Whole(4, 6, 90), dice.Whole(3, 4, 91)),
            BuildingKind.Skyscraper => (dice.Whole(16, 26, 90), dice.Whole(4, 6, 91)),
            _ => (dice.Whole(2, 4, 90), dice.Whole(2, 3, 91))
        };
        var walls = kind switch
        {
            BuildingKind.Cottage => dice.Pick([BuildingWalls.Plain, BuildingWalls.Timber, BuildingWalls.Stone, BuildingWalls.Brick], 92),
            BuildingKind.Apartments => dice.Pick([BuildingWalls.Plain, BuildingWalls.Brick], 92),
            BuildingKind.Skyscraper => BuildingWalls.Plain,
            _ => dice.Pick([BuildingWalls.Brick, BuildingWalls.Plain, BuildingWalls.Stone, BuildingWalls.Timber, BuildingWalls.Brick], 92)
        };
        var windows = kind switch
        {
            BuildingKind.Apartments => dice.Pick([BuildingWindows.Wide, BuildingWindows.Paned], 93),
            BuildingKind.Skyscraper => BuildingWindows.Wide,
            BuildingKind.Cottage => dice.Pick([BuildingWindows.Paned, BuildingWindows.Shuttered], 93),
            _ => dice.Pick([BuildingWindows.Paned, BuildingWindows.Arched, BuildingWindows.Shuttered, BuildingWindows.Paned], 93)
        };
        return new BuildingRecipe(kind, seed, floors, bays, dice.Pick(RoofsFor(kind), 94), walls, windows);
    }

    public static (ColorValue Main, ColorValue Accent) Palette(BuildingRecipe recipe)
    {
        recipe = Fitting(recipe);
        var dice = new SeededDice(recipe.Seed);
        var tower = recipe.Kind == BuildingKind.Skyscraper;
        var main = tower ? Glazing : recipe.Walls switch
        {
            BuildingWalls.Brick => Bricks,
            BuildingWalls.Stone => Stones,
            BuildingWalls.Timber => Limewash,
            _ => Plaster
        };
        return (recipe.Color ?? dice.Pick(main, 1), recipe.Accent ?? dice.Pick(tower ? Frames : Roofs, 2));
    }

    // ---------------------------------------------------------------- measurements

    /// <summary>A front's measurements: half its width, how tall its walls are, a floor's height, a bay's width and how much the roof adds.</summary>
    private readonly record struct Plan(double Half, double Tall, double Floor, double Bay, double Roof, double Over)
    {
        public double Middle(int bay) => -Half + Side + (bay + 0.5) * Bay;

        /// <summary>The bare wall either side of the bays.</summary>
        public const double Side = 4;
    }

    private const double ChimneyOver = 8;
    private const double Verge = 4;
    private const double Mast = 26;

    private static Plan PlanOf(BuildingRecipe recipe)
    {
        var (floor, bay) = recipe.Kind switch
        {
            BuildingKind.Cottage => (28.0, 25.0),
            BuildingKind.Shop => (29.0, 25.0),
            BuildingKind.Apartments => (23.0, 23.0),
            BuildingKind.Skyscraper => (11.0, 13.0),
            _ => (28.0, 22.0)
        };
        var half = recipe.Bays * bay / 2 + Plan.Side;
        var (roof, over) = recipe.Kind == BuildingKind.Skyscraper
            ? recipe.Roof switch { BuildingRoof.Hipped => (half * 1.7, 2.0), BuildingRoof.Stepped => (34.0, 2.0), _ => (5.0, 2.0) }
            : recipe.Roof switch
            {
                BuildingRoof.Gable => (Math.Min(half * 0.9, 44), 4.0),
                BuildingRoof.Hipped => (recipe.Kind == BuildingKind.Cottage ? 30.0 : 24.0, 4.5),
                BuildingRoof.Mansard => (25.0, 2.0),
                BuildingRoof.Stepped => (Math.Min(half * 0.95, 40), 2.0),
                _ => (7.0, 3.0)
            };
        return new Plan(half, recipe.Floors * floor + 3, floor, bay, roof, over);
    }

    public static (double Width, double Height) Size(BuildingRecipe recipe)
    {
        recipe = Fitting(recipe);
        var plan = PlanOf(recipe);
        var above = (recipe.Kind, recipe.Roof) switch
        {
            (BuildingKind.Skyscraper, _) => Mast,
            (_, BuildingRoof.Gable) => Verge,
            (_, BuildingRoof.Stepped) => 0,
            _ => ChimneyOver
        };
        return (2 * (plan.Half + plan.Over), plan.Tall + plan.Roof + above);
    }

    // ---------------------------------------------------------------- drawing

    public static Sketch Draw(BuildingRecipe recipe)
    {
        recipe = Fitting(recipe);
        var sketch = new Sketch();
        var front = new Front(sketch, new SeededDice(recipe.Seed), recipe, PlanOf(recipe), Palette(recipe));
        if (recipe.Kind == BuildingKind.Skyscraper)
            front.Tower();
        else
            front.House();
        return sketch;
    }

    private static Point2D P(double x, double y) => new(x, y);

    /// <summary>One building being drawn, back to front.</summary>
    private sealed class Front(Sketch s, SeededDice dice, BuildingRecipe recipe, Plan plan, (ColorValue Main, ColorValue Accent) colors)
    {
        private readonly double _w = plan.Half;
        private readonly double _h = plan.Tall;
        private readonly List<Rect2D> _taken = [];

        /// <summary>How wide a shutter is beside half a window.</summary>
        private const double Leaf = 0.7;

        private bool IsShop => recipe.Kind == BuildingKind.Shop;

        /// <summary>Few enough windows for each to have a frame and a sill of its own.</summary>
        private bool IsFine => recipe.Floors * recipe.Bays <= 14;

        public void House()
        {
            Chimneys();
            Walls();
            var door = Door();
            for (var floor = 0; floor < recipe.Floors; floor++)
            {
                var bays = Enumerable.Range(0, recipe.Bays).Where(bay => floor > 0 || !IsShop && !door.Contains(bay)).ToList();
                if (recipe.Windows == BuildingWindows.Shuttered && !IsFine && bays.Count > 0)
                    RowOfShutters(bays, Up(floor));
                foreach (var bay in bays)
                    Window(plan.Middle(bay), Up(floor), floor * 10 + bay);
            }
            // What's drawn over the ground floor next leaves no room for bricks to show.
            _taken.Add(IsShop ? Rect2D.FromEdges(-_w, -plan.Floor - 1.5, _w, 0) : Rect2D.FromEdges(door.Average(plan.Middle) - 12, -plan.Floor * 0.72 - 14, door.Average(plan.Middle) + 12, 0));
            Texture();
            if (recipe.Kind == BuildingKind.Apartments)
                Balconies();
            if (IsShop)
                Shopfront();
            else
                Entrance(door);
            // The far side of the front in shade, over everything on it.
            s.Rect(_w - 4.5, -_h, _w, 0, Sketch.Shade, Ink.None);
            Roof();
        }

        /// <summary>The floor of storey <paramref name="floor"/>.</summary>
        private double Up(int floor) => -3 - floor * plan.Floor;

        // ------------------------------------------------------------ walls

        private void Walls()
        {
            if (recipe.Roof == BuildingRoof.Gable)
                s.Polygon(colors.Main, Ink.Line, P(-_w, 0), P(-_w, -_h), P(0, -_h - plan.Roof), P(_w, -_h), P(_w, 0));
            else if (recipe.Roof == BuildingRoof.Stepped)
                s.Polygon(colors.Main, Ink.Line, [P(-_w, 0), .. Steps(0), P(_w, 0)]);
            else
                s.Rect(-_w, -_h, _w, 0, colors.Main);
            if (recipe.Walls != BuildingWalls.Timber && !IsShop)
                s.Rect(-_w, -4, _w, 0, Sketch.Darker(colors.Main, 0.3));
        }

        private void Texture()
        {
            switch (recipe.Walls)
            {
                case BuildingWalls.Brick:
                    // A few bricks showing here and there, wherever there's bare wall for them.
                    var shown = 0;
                    for (var i = 0; i < 90 && shown < 10; i++)
                    {
                        var (x, y) = (dice.Between(-_w + 1.5, _w - 8, 30, i), Height(31, i));
                        if (!Free(x, y, 6.6, 4.4))
                            continue;
                        s.Polyline(Ink.Fine, P(x, y), P(x + 4.4, y), P(x + 4.4, y + 2.2), P(x + 6.6, y + 2.2), P(x + 6.6, y + 4.4), P(x + 2.2, y + 4.4), P(x + 2.2, y + 2.2), P(x, y + 2.2), P(x, y));
                        shown++;
                    }
                    break;
                case BuildingWalls.Stone:
                    // Dressed stones up both corners, each column of them one outline; a few courses between.
                    foreach (var way in new[] { -1, 1 })
                    {
                        var line = new List<Point2D> { P(way * _w, -4) };
                        var stones = (int)Math.Round((_h - 4) / 6.5);
                        for (var i = 0; i < stones; i++)
                        {
                            var (low, high) = (-4 - (_h - 4) * i / stones, -4 - (_h - 4) * (i + 1) / stones);
                            var deep = i % 2 == 0 ? 6.5 : 4;
                            line.Add(P(way * (_w - deep), low));
                            line.Add(P(way * (_w - deep), high));
                            line.Add(P(way * _w, high));
                        }
                        // Back down the corner itself; the ends of the stones are its lines across.
                        s.Polygon(Sketch.Lighter(colors.Main, 0.4), Ink.Fine, [.. line]);
                    }
                    for (int i = 0, drawn = 0; i < 50 && drawn < 7; i++)
                    {
                        var (x, y, wide) = (dice.Between(-_w + 8, _w - 17, 32, i), Height(33, i), dice.Between(6, 9, 34, i));
                        if (!Free(x, y, wide, 3.6))
                            continue;
                        s.Polyline(Ink.Fine, P(x, y), P(x, y + 3.4), P(x + wide, y + 3.4), P(x + wide, y));
                        drawn++;
                    }
                    break;
                case BuildingWalls.Timber:
                    var first = IsShop ? 1 : 0;
                    var foot = first == 0 ? 0 : Up(1);
                    foreach (var way in new[] { -1, 1 })
                        s.Rect(Math.Min(way * _w, way * (_w - 3)), -_h, Math.Max(way * _w, way * (_w - 3)), foot, Beam, Ink.Fine);
                    for (var bay = 1; bay < recipe.Bays; bay++)
                    {
                        var x = -_w + Plan.Side + bay * plan.Bay;
                        s.Rect(x - 1.2, -_h, x + 1.2, foot, Beam, Ink.Fine);
                    }
                    for (var floor = Math.Max(first, 1); floor <= recipe.Floors; floor++)
                    {
                        var y = floor == recipe.Floors ? -_h + 1.6 : Up(floor);
                        s.Rect(-_w, y - 1.6, _w, y + 1.6, Beam, Ink.Fine);
                    }
                    if (recipe.Roof == BuildingRoof.Gable)
                        foreach (var way in new[] { -1, 1 })
                            s.Polygon(Beam, Ink.Fine, P(way * _w * 0.62, -_h), P(way * (_w * 0.62 - 3), -_h), P(way * (_w * 0.36 - 1.3), -_h - plan.Roof * 0.62), P(way * _w * 0.36, -_h - plan.Roof * 0.64));
                    break;
            }

            // Every other try between two rows of windows, which is most of a front's bare wall.
            double Height(int part, int i) => i % 2 == 0 && recipe.Floors > 1 ? Up(dice.Whole(1, recipe.Floors - 1, part + 5, i)) - 4.2 : -dice.Between(8, _h - 6, part, i);

            bool Free(double x, double y, double width, double height)
            {
                if (_taken.Any(t => x < t.Right + 0.6 && x + width > t.Left - 0.6 && y < t.Bottom + 0.6 && y + height > t.Top - 0.6))
                    return false;
                _taken.Add(new Rect2D(x, y, width, height));
                return true;
            }
        }

        // ------------------------------------------------------------ windows

        /// <summary>A window over <paramref name="x"/> on the floor at <paramref name="floor"/>.</summary>
        private void Window(double x, double floor, int index)
        {
            var wide = recipe.Windows == BuildingWindows.Wide;
            var half = plan.Bay * (wide ? 0.36 : recipe.Windows == BuildingWindows.Shuttered ? 0.2 : 0.23);
            var bottom = floor - plan.Floor * (wide ? 0.3 : 0.27);
            var top = floor - plan.Floor * (wide ? 0.78 : 0.83);
            var lit = dice.Chance(0.14, 10, index);
            var glass = lit ? LitGlass : Glass;
            var frame = IsFine ? 1.3 : 0;
            _taken.Add(Rect2D.FromEdges(x - half - 2.5, top - 3.5, x + half + 2.5, bottom + 2.5));

            if (recipe.Windows == BuildingWindows.Shuttered)
            {
                // Both shutters are one board behind the window.
                var leaf = half * Leaf;
                if (IsFine)
                    s.Rect(x - half - frame - leaf, top - frame * 0.5, x + half + frame + leaf, bottom + frame * 0.5, dice.Pick(Doors, 4), Ink.Fine);
                _taken.Add(Rect2D.FromEdges(x - half - leaf - 1.5, top, x + half + leaf + 1.5, bottom));
            }
            if (recipe.Windows == BuildingWindows.Arched)
            {
                var spring = top + half * 0.75;
                if (frame > 0)
                    s.Closed(new Outline(x - half - frame, bottom).Line(x - half - frame, spring).Arc(P(x + half + frame, spring), 2.55).Line(x + half + frame, bottom).Closed(), Trim, Ink.Fine);
                s.Closed(new Outline(x - half, bottom).Line(x - half, spring).Line(x + half, spring).Line(x - half, spring).Arc(P(x + half, spring), 2.55)
                    .Line(x + half, bottom).Line(x, bottom).Line(x, spring).Line(x, bottom).Closed(), glass, Ink.Fine);
            }
            else
            {
                if (frame > 0)
                    s.Rect(x - half - frame, top - frame, x + half + frame, bottom + frame, Trim, Ink.Fine);
                // The glazing bars are drawn in the same line as the edge, there and back.
                if (wide)
                    s.Polygon(glass, Ink.Fine, P(x - half, top), P(x - half * 0.2, top), P(x - half * 0.2, bottom), P(x - half * 0.2, top), P(x + half, top), P(x + half, bottom), P(x - half, bottom));
                else
                {
                    var bar = top + (bottom - top) * 0.42;
                    s.Polygon(glass, Ink.Fine, P(x - half, top), P(x, top), P(x, bottom), P(x, top), P(x + half, top), P(x + half, bar), P(x - half, bar), P(x + half, bar), P(x + half, bottom), P(x - half, bottom));
                }
            }
            if (IsFine)
                s.Rect(x - half - 2.6, bottom + 0.9, x + half + 2.6, bottom + 2.9, Trim, Ink.Fine);
        }

        /// <summary>
        /// A whole floor's shutters as one shape, joined by a line too thin to see, so that a big
        /// block of flats doesn't take a shape for every pair.
        /// </summary>
        private void RowOfShutters(IReadOnlyList<int> bays, double floor)
        {
            var reach = plan.Bay * 0.2 * (1 + Leaf);
            var (top, bottom) = (floor - plan.Floor * 0.83, floor - plan.Floor * 0.27);
            var row = new List<Point2D>();
            foreach (var x in bays.Select(plan.Middle))
                row.AddRange([P(x - reach, bottom), P(x - reach, top), P(x + reach, top), P(x + reach, bottom)]);
            s.Polygon(dice.Pick(Doors, 4), Ink.None, [.. row]);
        }

        private void Balconies()
        {
            var inner = recipe.Bays > 3 && dice.Chance(0.5, 11);
            int[] columns = recipe.Bays switch { 2 => [dice.Whole(0, 1, 12)], 3 => dice.Chance(0.5, 12) ? [1] : [0, 2], _ => inner ? [1, recipe.Bays - 2] : [0, recipe.Bays - 1] };
            foreach (var bay in columns)
                for (var floor = 1; floor < recipe.Floors; floor++)
                {
                    var (x, y) = (plan.Middle(bay), Up(floor));
                    var half = plan.Bay * 0.44;
                    s.Polygon(Trim, Ink.Fine, P(x - half, y - 7), P(x + half, y - 7), P(x + half, y - 1), P(x - half, y - 1), P(x + half, y - 1), P(x + half, y + 1), P(x - half, y + 1));
                }
        }

        // ------------------------------------------------------------ the ground floor

        /// <summary>The bays the way in takes the place of.</summary>
        private IReadOnlyList<int> Door() => recipe.Kind switch
        {
            BuildingKind.TownHouse => [dice.Chance(0.5, 13) ? 0 : recipe.Bays - 1],
            _ => recipe.Bays % 2 == 1 ? [recipe.Bays / 2] : recipe.Kind == BuildingKind.Apartments ? [recipe.Bays / 2 - 1, recipe.Bays / 2] : [dice.Chance(0.5, 13) ? 0 : 1]
        };

        private void Entrance(IReadOnlyList<int> bays)
        {
            var x = bays.Average(plan.Middle);
            var color = dice.Pick(Doors, 5);
            var top = -3 - plan.Floor * 0.72;
            if (recipe.Kind == BuildingKind.Apartments)
            {
                s.Rect(x - 9.5, top - 1.5, x + 9.5, 0, Trim, Ink.Fine);
                s.Polygon(Sketch.Darker(Glass, 0.25), Ink.Fine, P(x - 7.5, top + 1), P(x, top + 1), P(x, 0), P(x, top + 1), P(x + 7.5, top + 1), P(x + 7.5, 0), P(x - 7.5, 0));
                s.Rect(x - 12, top - 4, x + 12, top - 1, color);
                return;
            }

            const double half = 5.4;
            s.Rect(x - half - 4, -2, x + half + 4, 0, Trim);
            s.Rect(x - half - 1.8, top - 4.5, x + half + 1.8, -2, Trim, Ink.Fine);
            if (dice.Chance(0.5, 6))
            {
                // A light over the door, or a door that goes all the way up.
                s.Rect(x - half, top - 2.7, x + half, top + 2, Glass, Ink.Fine);
                s.Rect(x - half, top + 2, x + half, -2, color);
            }
            else
                s.Rect(x - half, top - 2.7, x + half, -2, color);
            s.Rect(x - half * 0.55, top + 5, x + half * 0.55, top + 10.5, Sketch.Lighter(color, 0.25), Ink.Fine);
            var way = dice.Chance(0.5, 7) ? 1 : -1;
            s.Ellipse(x + way * half * 0.68, (top - 2) * 0.48, 0.8, 0.8, LitGlass, Ink.Fine);
            if (recipe.Kind == BuildingKind.Cottage || dice.Chance(0.4, 8))
                s.Polygon(recipe.Roof == BuildingRoof.Stepped ? color : colors.Accent, Ink.Line, P(x - half - 5, top - 4), P(x, top - 10.5), P(x + half + 5, top - 4));
        }

        private void Shopfront()
        {
            var color = dice.Pick(Doors, 5);
            var (left, right, head) = (-_w + 2, _w - 2, -plan.Floor + 1);
            s.Rect(left, head, right, 0, color);

            // The door at one end or in the middle, plate glass over the rest.
            var doorAt = dice.Whole(0, 2, 13);
            const double wide = 12;
            var x = doorAt == 0 ? left + 3 : doorAt == 1 ? right - 3 - wide : -wide / 2;
            const double sill = -5;
            var lintel = head + 9;
            s.Polygon(Sketch.Darker(Glass, 0.15), Ink.Fine, P(x, lintel), P(x + wide, lintel), P(x + wide, -7), P(x, -7), P(x + wide, -7), P(x + wide, 0), P(x, 0));
            s.Ellipse(x + wide * 0.83, -10.5, 0.8, 0.8, LitGlass, Ink.Fine);
            foreach (var (from, to) in new[] { (left + 3, x - 2), (x + wide + 2, right - 3) })
            {
                if (to - from < 6)
                    continue;
                s.Rect(from, lintel, to, sill, dice.Chance(0.5, 14) ? LitGlass : Glass, Ink.Fine);
                var glint = Math.Min((to - from) * 0.3, 7);
                s.Polygon(Sketch.Light, Ink.None, P(from + glint, lintel), P(from + glint * 2, lintel), P(from + glint, sill), P(from, sill));
            }

            // The sign is left blank for the user's own words.
            s.Rect(left - 1, head - 1.5, right + 1, head + 6, Trim);
            if (recipe.Roof == BuildingRoof.Stepped || dice.Chance(0.72, 15))
                Awning(left + 1.5, right - 1.5, head + 6);
        }

        private void Awning(double left, double right, double top)
        {
            var stripes = 2 * (int)Math.Round((right - left) / 14) + 1;
            // The one coloured thing on a shop with a stepped gable, so it's what the second colour is there.
            var color = recipe.Roof == BuildingRoof.Stepped && recipe.Accent is { } own ? own : dice.Pick(Doors, 16);
            const double drop = 7;
            const double flare = 1.5;
            double High(double i) => left + (right - left) * i / stripes;
            double Low(double i) => left - flare + (right - left + 2 * flare) * i / stripes;
            var whole = new Outline(High(stripes), top).Line(Low(stripes), top + drop);
            for (var i = stripes - 1; i >= 0; i--)
                whole.Arc(P(Low(i), top + drop), 2.4);
            s.Closed(whole.Line(High(0), top).Closed(), Trim);
            for (var i = 0; i < stripes; i += 2)
                s.Closed(new Outline(High(i + 1), top).Line(Low(i + 1), top + drop).Arc(P(Low(i), top + drop), 2.4).Line(High(i), top).Closed(), color, Ink.Fine);
        }

        // ------------------------------------------------------------ roofs

        private void Chimneys()
        {
            if (recipe.Roof == BuildingRoof.Stepped)
                return;
            var way = dice.Chance(0.5, 17) ? 1 : -1;
            if (recipe.Kind == BuildingKind.Apartments && recipe.Roof == BuildingRoof.Flat)
            {
                // The top of the lift, and an aerial.
                var top = -_h - plan.Roof;
                s.Polyline(Ink.Line, P(-way * _w * 0.55, top + 2), P(-way * _w * 0.55, top - ChimneyOver), P(-way * _w * 0.55 - 3, top - ChimneyOver + 1), P(-way * _w * 0.55 + 3, top - ChimneyOver + 1), P(-way * _w * 0.55, top - ChimneyOver + 1),
                    P(-way * _w * 0.55, top - 4), P(-way * _w * 0.55 - 2, top - 4), P(-way * _w * 0.55 + 2, top - 4));
                s.Rect(way * _w * 0.35 - 9, top - 6.5, way * _w * 0.35 + 9, top + 3, Sketch.Darker(colors.Main, 0.18));
                return;
            }
            var x = way * _w * (recipe.Roof == BuildingRoof.Gable ? 0.56 : recipe.Roof == BuildingRoof.Flat ? dice.Between(0.5, 0.75, 18) : dice.Between(0.3, 0.5, 18));
            var peak = recipe.Roof == BuildingRoof.Gable ? -_h - plan.Roof * 0.92 : -_h - plan.Roof - ChimneyOver + 3.5;
            var foot = recipe.Roof == BuildingRoof.Gable ? -_h - plan.Roof * 0.2 : -_h - plan.Roof * 0.4;
            foreach (var pot in new[] { -2.2, 2.2 })
                s.Rect(x + pot - 1.3, peak - 3.5, x + pot + 1.3, peak + 1, Pots, Ink.Fine);
            s.Rect(x - 4.5, peak + 1, x + 4.5, foot, recipe.Walls == BuildingWalls.Brick ? colors.Main : Bricks[0]);
            s.Rect(x + 1.4, peak + 1, x + 4.5, foot, Sketch.Shade, Ink.None);
            s.Rect(x - 5.5, peak, x + 5.5, peak + 2.6, Trim, Ink.Fine);
        }

        private void Roof()
        {
            // What sticks out over the front throws a shadow on it.
            if (recipe.Roof is not BuildingRoof.Gable and not BuildingRoof.Stepped)
                s.Rect(-_w, -_h, _w, -_h + 3.5, Sketch.Shade, Ink.None);
            var top = -_h - plan.Roof;
            switch (recipe.Roof)
            {
                case BuildingRoof.Gable:
                {
                    Oculus(-_h - plan.Roof * 0.38);
                    var slope = plan.Roof / _w;
                    var (x, y) = (_w + plan.Over, -_h + plan.Over * slope);
                    s.Polygon(Sketch.Shade, Ink.None, P(-_w, -_h), P(0, top), P(_w, -_h), P(_w, -_h + 3.5), P(0, top + 3.5), P(-_w, -_h + 3.5));
                    s.Polygon(colors.Accent, Ink.Line, P(-x, y - Verge), P(0, top - Verge), P(x, y - Verge), P(x, y), P(0, top), P(-x, y));
                    break;
                }
                case BuildingRoof.Hipped:
                {
                    var (foot, ridge) = (_w + plan.Over, Math.Max(_w - 13, _w * 0.45));
                    Point2D Edge(double up, int way) => P(way * (foot + (ridge - foot) * up), -_h + 1 + (top - _h * -1 - 1) * up);
                    s.Polygon(colors.Accent, Ink.Line, Edge(0, -1), Edge(1, -1), Edge(1, 1), Edge(0, 1));
                    Tiles(Edge, plan.Roof > 27 ? 5 : 4);
                    s.Polygon(Sketch.Shade, Ink.None, P(ridge - 5, top), P(ridge, top), Edge(0, 1), P(foot - 11, -_h + 1));
                    if (recipe.Bays >= 3 && dice.Chance(0.55, 19))
                        for (var i = 0; i < 2; i++)
                            Dormer((i * 2 - 1) * plan.Bay * (recipe.Bays - 1) / 2 * 0.62, -_h - plan.Roof * 0.16, plan.Roof * 0.52, 20 + i);
                    s.Rect(-foot, -_h - 1, foot, -_h + 2, Trim);
                    break;
                }
                case BuildingRoof.Mansard:
                {
                    var (foot, cap) = (_w + 0.5, _w - 5);
                    Point2D Edge(double up, int way) => P(way * (foot + (cap - foot) * up), -_h + (top + _h + 2) * up);
                    s.Polygon(colors.Accent, Ink.Line, Edge(0, -1), Edge(1, -1), Edge(1, 1), Edge(0, 1));
                    Tiles(Edge, 4);
                    s.Polygon(Sketch.Shade, Ink.None, P(cap - 4, top + 2), Edge(1, 1), Edge(0, 1), P(foot - 6, -_h));
                    s.Rect(-cap - 1.5, top, cap + 1.5, top + 2.6, Sketch.Darker(colors.Accent, 0.25));
                    for (var bay = 0; bay < recipe.Bays; bay++)
                        Dormer(plan.Middle(bay) * 0.9, -_h - 1, plan.Roof * 0.78, 20 + bay);
                    s.Rect(-_w - plan.Over, -_h - 1.5, _w + plan.Over, -_h + 1.8, Trim);
                    break;
                }
                case BuildingRoof.Stepped:
                {
                    Oculus(-_h - plan.Roof * 0.3);
                    var outer = Steps(0);
                    var inner = Steps(2.4);
                    s.Polygon(Trim, Ink.Line, [P(-_w - plan.Over, -_h + 2.4), P(-_w - plan.Over, -_h), .. outer, P(_w + plan.Over, -_h), P(_w + plan.Over, -_h + 2.4), .. Enumerable.Reverse(inner)]);
                    break;
                }
                default:
                {
                    // A cornice, with brackets under it on an older front.
                    s.Rect(-_w - 1, top, _w + 1, -_h, recipe.Kind == BuildingKind.Apartments ? Sketch.Lighter(colors.Main, 0.35) : colors.Accent);
                    s.Rect(-_w - plan.Over, top, _w + plan.Over, top + 2.8, Trim);
                    if (recipe.Kind == BuildingKind.Apartments)
                        break;
                    var brackets = recipe.Bays * 3;
                    var line = new List<Point2D> { P(-_w - 1, -_h) };
                    for (var i = 0; i < brackets; i++)
                    {
                        var (from, to) = (-_w - 1 + (2 * _w + 2) * (i + 0.3) / brackets, -_w - 1 + (2 * _w + 2) * (i + 0.7) / brackets);
                        line.AddRange([P(from, -_h), P(from, -_h - 2.6), P(to, -_h - 2.6), P(to, -_h)]);
                    }
                    line.Add(P(_w + 1, -_h));
                    s.Polyline(Ink.Fine, [.. line]);
                    break;
                }
            }
        }

        /// <summary>A stepped gable's edge, left foot to right, <paramref name="inside"/> it by that much.</summary>
        private Point2D[] Steps(double inside)
        {
            var count = _w > 34 ? 4 : 3;
            var left = new List<Point2D>();
            for (var i = 0; i <= count; i++)
            {
                var x = _w * (1 - i / (count + 0.7));
                left.Add(P(-x + inside, -_h - plan.Roof * i / count + inside));
                if (i < count)
                    left.Add(P(-_w * (1 - (i + 1) / (count + 0.7)) + inside, -_h - plan.Roof * i / count + inside));
            }
            // Up at each step's end, then in: drop the first, which would sit on the wall's own corner.
            return [.. left, .. Enumerable.Reverse(left).Select(p => P(-p.X, p.Y))];
        }

        /// <summary>The round window high in a gable.</summary>
        private void Oculus(double y)
        {
            var r = Math.Clamp(_w * 0.13, 3.2, 4.6);
            s.Ellipse(0, y, r + 1.3, r + 1.3, Trim, Ink.Fine);
            s.Ellipse(0, y, r, r, dice.Chance(0.3, 21) ? LitGlass : Glass, Ink.Fine);
            s.Polyline(Ink.Fine, P(-r, y), P(r, y), P(0, y), P(0, y - r), P(0, y + r));
        }

        /// <summary>Rows of tiles as one line, back and forth along the roof's own two edges.</summary>
        private void Tiles(Func<double, int, Point2D> edge, int rows)
        {
            var line = new List<Point2D>();
            for (var i = 1; i < rows; i++)
            {
                var up = (double)i / rows;
                var way = i % 2 == 1 ? -1 : 1;
                line.Add(edge(up, way));
                line.Add(edge(up, -way));
            }
            s.Polyline(Ink.Fine, [.. line]);
        }

        private void Dormer(double x, double foot, double tall, int index)
        {
            var half = Math.Min(plan.Bay * 0.24, 6);
            var eaves = foot - tall * 0.72;
            s.Rect(x - half, eaves, x + half, foot, Trim, Ink.Fine);
            s.Polygon(dice.Chance(0.2, 22, index) ? LitGlass : Glass, Ink.Fine, P(x - half * 0.62, eaves + 1), P(x, eaves + 1), P(x, foot - 1.5), P(x, eaves + 1), P(x + half * 0.62, eaves + 1), P(x + half * 0.62, foot - 1.5), P(x - half * 0.62, foot - 1.5));
            s.Polygon(Sketch.Darker(colors.Accent, 0.12), Ink.Line, P(x - half - 1.8, eaves), P(x, foot - tall), P(x + half + 1.8, eaves));
        }

        // ------------------------------------------------------------ skyscrapers

        public void Tower()
        {
            var (glass, frame) = colors;
            var lobby = -plan.Floor * 1.7;
            Crown(glass, frame);
            s.Rect(-_w, -_h, _w, 0, glass);

            // Panes with the light on, and some with the blinds down.
            var rows = recipe.Floors - 2;
            for (var i = 0; i < 9 + recipe.Bays; i++)
            {
                var (bay, row) = (dice.Whole(0, recipe.Bays - 1, 23, i), dice.Whole(0, rows - 1, 24, i));
                var (x, y) = (Across(bay), Down(row));
                s.Rect(x, y, Across(bay + 1), Down(row + 1), dice.Chance(0.45, 25, i) ? LitGlass : Sketch.Darker(glass, 0.22), Ink.None);
            }
            // The sky across the glass.
            var slant = _w * 0.9;
            var glint = -_h + dice.Between(0.1, 0.3, 26) * _h;
            s.Polygon(Sketch.Light, Ink.None, P(-_w, glint + slant), P(_w, glint - slant * 0.3), P(_w, glint + slant * 0.35), P(-_w, glint + slant * 1.65));

            var look = dice.Whole(0, 2, 27);
            if (look != 1)
                Weave(Enumerable.Range(1, rows - 1).Select(Down).ToList(), upright: false);
            Weave(Enumerable.Range(1, recipe.Bays - 1).Select(i => Across(i)).ToList(), upright: true);
            if (look == 1)
                for (var i = 1; i < 4; i++)
                    s.Rect(-_w, Down(rows * i / 4) - 1.3, _w, Down(rows * i / 4) + 1.3, frame, Ink.Fine);
            else if (look == 2)
                for (var i = 0; i <= recipe.Bays; i += Math.Max(1, recipe.Bays / 2))
                    s.Rect(Math.Max(Across(i) - 1.4, -_w), -_h, Math.Min(Across(i) + 1.4, _w), lobby, frame, Ink.Fine);
            s.Rect(_w - 5, -_h, _w, 0, Sketch.Shade, Ink.None);

            // The way in.
            s.Rect(-_w - plan.Over, lobby, _w + plan.Over, 0, frame);
            s.Polygon(Sketch.Darker(glass, 0.35), Ink.Fine, P(-9, lobby + 5), P(0, lobby + 5), P(0, 0), P(0, lobby + 5), P(9, lobby + 5), P(9, 0), P(-9, 0));
            s.Rect(-12, lobby + 2, 12, lobby + 5, Trim, Ink.Fine);

            double Across(int bay) => -_w + 2 * _w * bay / recipe.Bays;
            double Down(int row) => -_h + (_h + lobby) * row / rows;

            // Lines right across, as one: over to the edge, along it, and back.
            void Weave(List<double> at, bool upright)
            {
                var line = new List<Point2D>();
                for (var i = 0; i < at.Count; i++)
                {
                    var (a, b) = upright ? (P(at[i], -_h), P(at[i], lobby)) : (P(-_w, at[i]), P(_w, at[i]));
                    line.AddRange(i % 2 == 0 ? [a, b] : [b, a]);
                }
                s.Polyline(Ink.Fine, [.. line]);
            }
        }

        private void Crown(ColorValue glass, ColorValue frame)
        {
            var top = -_h - plan.Roof;
            s.Polyline(Ink.Line, P(0, top + 2), P(0, top - Mast));
            s.Rect(-1.1, top - Mast * 0.45, 1.1, top + 2, frame, Ink.Fine);
            switch (recipe.Roof)
            {
                case BuildingRoof.Hipped:
                    s.Polygon(glass, Ink.Line, P(-_w + 1, -_h), P(0, top), P(_w - 1, -_h));
                    s.Polygon(Sketch.Shade, Ink.None, P(0, top), P(_w - 1, -_h), P(_w * 0.25, -_h));
                    s.Polyline(Ink.Fine, P(-_w * 0.36, -_h), P(0, top), P(_w * 0.36, -_h));
                    break;
                case BuildingRoof.Stepped:
                    for (var i = 1; i >= 0; i--)
                    {
                        var (half, foot, tall) = (_w * (0.74 - 0.28 * i), -_h - plan.Roof * 0.5 * i, plan.Roof * 0.5);
                        s.Rect(-half, foot - tall, half, foot, glass);
                        Weave(half, foot, tall);
                        s.Rect(half - 4, foot - tall, half, foot, Sketch.Shade, Ink.None);
                        s.Rect(-half - 1, foot - tall, half + 1, foot - tall + 2.4, frame, Ink.Fine);
                    }
                    break;
                default:
                    var way = dice.Chance(0.5, 28) ? 1 : -1;
                    s.Rect(way * _w * 0.45 - _w * 0.3, top - 5, way * _w * 0.45 + _w * 0.3, top + 2, Sketch.Darker(frame, 0.15));
                    break;
            }
            s.Rect(-_w - plan.Over, -_h - 5, _w + plan.Over, -_h, frame);

            void Weave(double half, double foot, double tall) =>
                s.Polyline(Ink.Fine, P(-half * 0.34, foot), P(-half * 0.34, foot - tall), P(half * 0.34, foot - tall), P(half * 0.34, foot), P(half * 0.34, foot - tall * 0.5), P(-half, foot - tall * 0.5), P(half, foot - tall * 0.5));
        }
    }
}

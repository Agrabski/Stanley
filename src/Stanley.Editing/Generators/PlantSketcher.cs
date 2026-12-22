using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editing;

/// <summary>Draws a <see cref="PlantRecipe"/> (docs/generators.md): a tree is about 100 units tall, everything else is drawn to a size that suits it, standing on y = 0 around x = 0. All original work, like the sticker library's.</summary>
internal static class PlantSketcher
{
    private static readonly ColorValue[] LeafGreens = Colors("#6fa84b", "#5b9a4f", "#86b250", "#4f8f5b", "#7aa63f", "#98b84e");
    private static readonly ColorValue[] PineGreens = Colors("#3f7d5a", "#4a8a5a", "#39735f", "#568c55");
    private static readonly ColorValue[] Barks = Colors("#8a5f3f", "#79563d", "#97704c", "#806a55");
    private static readonly ColorValue[] BareBarks = Colors("#7c6656", "#6f5a4c", "#8a7360", "#75695f");
    private static readonly ColorValue[] PalmBarks = Colors("#b08a5c", "#a57f56", "#bb9768");
    private static readonly ColorValue[] Petals = Colors("#e8574f", "#f2a33c", "#f5cf47", "#f4f1ea", "#e67fa8", "#8f6fc4", "#5b8fd6");
    private static readonly ColorValue[] SunnyPetals = Colors("#e8574f", "#f2a33c", "#f5cf47");
    private static readonly ColorValue[] SeedHeads = Colors("#c9a45c", "#a97a4a");
    private static readonly ColorValue[] StemGreens = Colors("#5f9e4b", "#4f8f4d", "#74a84a");
    private static readonly ColorValue[] GrassGreens = Colors("#7db04b", "#6aa24d", "#93b84f", "#a9b657");
    private static readonly ColorValue[] CactusGreens = Colors("#5a9e6b", "#6aa564", "#4f9270", "#7dab66");
    private static readonly ColorValue Pollen = ColorValue.FromHex("#e9b93a");
    private static readonly ColorValue DarkMiddle = ColorValue.FromHex("#6a4327");

    private static ColorValue[] Colors(params string[] hex) => hex.Select(ColorValue.FromHex).ToArray();

    private static double Fullness(PlantRecipe recipe) => double.IsFinite(recipe.Fullness) ? Math.Clamp(recipe.Fullness, 0, 1) : 0.5;

    /// <summary>How big it's drawn, in units - the same whatever the seed.</summary>
    public static (double Width, double Height) Size(PlantRecipe recipe)
    {
        var full = Fullness(recipe);
        return recipe.Kind switch
        {
            PlantKind.Pine => (46 + 22 * full, 104),
            PlantKind.BareTree => (74 + 18 * full, 96),
            PlantKind.Palm => (76 + 10 * full, 98),
            PlantKind.Bush => (54 + 26 * full, 38 + 6 * full),
            PlantKind.Flowers => (22 + 34 * full, 40),
            PlantKind.Grass => (26 + 26 * full, 28),
            PlantKind.Cactus => (26 + 26 * full, 62),
            _ => (64 + 26 * full, 100)
        };
    }

    public static Sketch Draw(PlantRecipe recipe)
    {
        var sketch = new Sketch();
        var dice = new SeededDice(recipe.Seed);
        var full = Fullness(recipe);
        var colors = Palette(recipe);
        switch (recipe.Kind)
        {
            case PlantKind.Pine: Pine(sketch, dice, full, recipe, colors); break;
            case PlantKind.BareTree: BareTree(sketch, dice, full, recipe, colors); break;
            case PlantKind.Palm: Palm(sketch, dice, full, recipe, colors); break;
            case PlantKind.Bush: Bush(sketch, dice, full, recipe, colors); break;
            case PlantKind.Flowers: Flowers(sketch, dice, full, recipe, colors); break;
            case PlantKind.Grass: Grass(sketch, dice, full, recipe, colors); break;
            case PlantKind.Cactus: Cactus(sketch, dice, full, recipe, colors); break;
            default: Tree(sketch, dice, full, recipe, colors); break;
        }
        return sketch;
    }

    /// <summary>The colours it's drawn in: the recipe's own, else ones the seed picks from those that suit it.</summary>
    public static (ColorValue Main, ColorValue Accent) Palette(PlantRecipe recipe)
    {
        var dice = new SeededDice(recipe.Seed);
        var (main, accent) = recipe.Kind switch
        {
            PlantKind.Pine => (PineGreens, Barks),
            PlantKind.BareTree => (BareBarks, BareBarks),
            PlantKind.Palm => (LeafGreens, PalmBarks),
            PlantKind.Bush => (LeafGreens, Petals),
            // Sunflowers come in sunny colours only.
            PlantKind.Flowers => (BlossomShape(dice) == 1 ? SunnyPetals : Petals, StemGreens),
            PlantKind.Grass => (GrassGreens, SeedHeads),
            PlantKind.Cactus => (CactusGreens, Petals),
            _ => (LeafGreens, Barks)
        };
        return (recipe.Color ?? dice.Pick(main, 1), recipe.Accent ?? dice.Pick(accent, 2));
    }

    /// <summary>Which flower a seed's flowers are: 0 daisies, 1 sunflowers, 2 five-petalled ones, 3 tulips, 4 roses.</summary>
    private static int BlossomShape(SeededDice dice) => dice.Whole(0, 4, 3);

    private static Point2D P(double x, double y) => new(x, y);

    // ---------------------------------------------------------------- trees

    private static void Tree(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var leaves = colors.Main;
        var bark = colors.Accent;
        var (rx, ry) = (Size(recipe).Width / 2.08, 36.0);
        var middle = P(dice.Between(-3, 3, 3), -62);

        // The trunk forks just under the leaves.
        var w = 4 + 2 * full + dice.Between(-0.6, 1.2, 4);
        var bend = dice.Between(-2.5, 2.5, 5);
        double left = dice.Between(11, 17, 6), right = dice.Between(11, 17, 7), fork = dice.Between(-33, -27, 8);
        s.Closed(new Outline(-w - 5, 0)
            .Bow(-w - 0.5, -2, bend - w, -13)
            .Bow(bend - w + 0.8, -24, middle.X - left, -45)
            .Line(middle.X - left + w * 1.5, -47)
            .Bow(bend - 1, fork - 5, bend, fork)
            .Bow(bend + 1, fork - 5, middle.X + right - w * 1.5, -47)
            .Line(middle.X + right, -45)
            .Bow(bend + w - 0.8, -24, bend + w, -13)
            .Bow(w + 0.5, -2, w + 5, 0)
            .Bow(w * 0.5, 1.6, 0, 0.4)
            .Bow(-w * 0.5, 1.6, -w - 5, 0)
            .Closed(), bark);
        s.Closed(new Outline(bend + w * 0.15, -30).Bow(bend + w * 0.5, -12, w * 0.7, 0.6).Line(w + 5, 0).Bow(w + 0.5, -2, bend + w, -13).Bow(bend + w - 0.8, -22, bend + w + 2.6, -30).Closed(), Sketch.Shade, Ink.None);
        for (var i = 0; i < 2; i++)
        {
            var (x, y) = (bend - w * dice.Between(0.1, 0.6, 9, i), -7.5 - i * 7 - dice.Between(0, 3, 10, i));
            s.Open(new Outline(x, y).Bow(x + 0.7, y - 2, x + 0.1, y - dice.Between(3.5, 5.5, 11, i)).Open());
        }

        var count = 7 + (int)Math.Round(2 * full);
        var spin = dice.At(12) * Math.PI;
        var discs = new List<Foliage.Disc> { new(middle.X, middle.Y, Math.Min(rx, ry) * 0.76) };
        for (var i = 0; i < count; i++)
        {
            var angle = spin + (i + dice.Between(-0.22, 0.22, 13, i)) * 2 * Math.PI / count;
            var r = dice.Between(0.34, 0.5, 14, i);
            discs.Add(new(middle.X + Math.Cos(angle) * rx * (1.05 - r), middle.Y + Math.Sin(angle) * ry * (1.05 - r), r * (rx + ry) / 2));
        }
        Leaves(s, dice, new Foliage(discs, middle), leaves, middle, rx, ry, 5 + (int)Math.Round(3 * full));
    }

    /// <summary>A mass of leaves: colour, shade on its lower right, light on its upper left, and a few curls of ink to say it's leaves.</summary>
    private static void Leaves(Sketch s, SeededDice dice, Foliage foliage, ColorValue color, Point2D middle, double rx, double ry, int curls)
    {
        s.Closed(foliage.Ring(), color);
        if (foliage.ShadedSide(Math.Min(rx, ry) * 0.3) is { } shade)
            s.Closed(shade, Sketch.Shade, Ink.None);

        var (lx, ly) = (middle.X - rx * dice.Between(0.36, 0.5, 40), middle.Y - ry * dice.Between(0.4, 0.52, 41));
        var size = Math.Min(rx, ry) * dice.Between(0.13, 0.17, 42);
        s.Closed(new Foliage([new(lx, ly, size * 1.1), new(lx + size * 1.3, ly - size * 0.75, size), new(lx - size, ly + size * 1.05, size * 0.8)], P(lx, ly)).Ring(), Sketch.Light, Ink.None);

        // Spread evenly over the leaves (a sunflower's spiral), then nudged.
        var spin = dice.At(43) * 2 * Math.PI;
        for (var i = 0; i < curls; i++)
        {
            var angle = spin + i * 2.399963;
            var reach = Math.Sqrt((i + 0.6) / curls) * 0.62;
            var (x, y) = (middle.X + Math.Cos(angle) * rx * reach + dice.Between(-2, 2, 44, i), middle.Y + Math.Sin(angle) * ry * reach + dice.Between(-1.5, 1.5, 45, i));
            if (Math.Abs(x - lx) < size * 2.4 && Math.Abs(y - ly) < size * 2)
                continue;
            var curl = Math.Min(rx, ry) * dice.Between(0.1, 0.16, 46, i);
            var tilt = dice.Between(-0.35, 0.35, 47, i);
            Point2D On(double dx, double dy) => P(x + (dx * Math.Cos(tilt) - dy * Math.Sin(tilt)) * curl, y + (dx * Math.Sin(tilt) + dy * Math.Cos(tilt)) * curl);
            var outline = new Outline(On(-1.1, -0.1)).Arc(On(0.1, 0.1), -2.3);
            if (dice.Chance(0.65, 48, i))
                outline.Arc(On(1.15, -0.25), -2.3);
            s.Open(outline.Open());
        }
    }

    private static void Pine(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var needles = colors.Main;
        var bark = colors.Accent;
        var half = Size(recipe).Width / 2;
        var w = 3.2 + 1.4 * full;
        s.Closed(new Outline(-w - 1.8, 0).Bow(-w, -2, -w, -20).Line(w, -20).Bow(w, -2, w + 1.8, 0).Bow(0, 1.6, -w - 1.8, 0).Closed(), bark);
        s.Polygon(Sketch.Shade, Ink.None, P(-w, -20), P(w, -20), P(w + 1.2, -1), P(w * 0.3, 0.6), P(w * 0.3, -13), P(-w, -14));

        // Every pine its own habit: slimmer or fuller towards the top, straight or a little windblown.
        var tiers = 4 + (int)Math.Round(2 * full);
        var taper = dice.Between(0.75, 1.5, 9);
        var blown = dice.Between(-3.5, 3.5, 10);
        const double top = -104, bottom = -13;
        for (var i = 0; i < tiers; i++)
        {
            // From the ground up, each tier over the one below.
            var t = (double)i / tiers;
            var low = bottom + (top - bottom) * t * 0.93;
            var tall = (bottom - top) / tiers * (i == tiers - 1 ? 1.45 : 1.85);
            var peak = i == tiers - 1 ? top : Math.Max(low - tall, top + 5);
            var wide = half * (1 - Math.Pow(t, taper) * 0.8) * (i == 0 ? 1 : dice.Between(0.84, 1.06, 3, i));
            var lean = dice.Between(-1.6, 1.6, 4, i);
            var off = blown * t * t;
            var fringe = Math.Max(3, (int)Math.Round(wide / 4.4));
            var tip = P(off + lean * 0.3, peak);

            // The hem: boughs hanging in points, lowest in the middle.
            var hem = new List<Point2D>();
            for (var k = 0; k <= fringe; k++)
            {
                var x = wide * (1 - 2.0 * k / fringe);
                hem.Add(P(off + x + (k == 0 || k == fringe ? 0 : dice.Between(-0.8, 0.8, 5, i * 20 + k)), low + (1 - x * x / (wide * wide)) * 4.6 + (k == 0 || k == fringe ? 0 : dice.Between(-0.8, 1.2, 6, i * 20 + k))));
            }
            var outline = new Outline(tip).Bow(off + wide * 0.3 + lean, low - tall * 0.32, hem[0]);
            for (var k = 1; k < hem.Count; k++)
                Notch(outline, hem[k]);
            s.Closed(outline.Bow(off - wide * 0.3 + lean, low - tall * 0.32, tip).Closed(), needles);

            var under = new Outline(tip).Bow(off + wide * 0.3 + lean, low - tall * 0.32, hem[0]);
            var stop = Math.Max(1, (int)Math.Ceiling(fringe * 0.42));
            for (var k = 1; k <= stop; k++)
                Notch(under, hem[k]);
            s.Closed(under.Bow(hem[stop].X + wide * 0.18, low - tall * 0.4, tip).Closed(), Sketch.Shade, Ink.None);

            if (dice.Chance(0.8, 7, i))
            {
                var (x, y) = (off - wide * dice.Between(0.18, 0.42, 8, i), low - tall * 0.12);
                s.Open(new Outline(x, y - 2.6).Bow(x - 0.4, y, x - 2.6, y + 1.4).Open());
            }
        }

        static void Notch(Outline outline, Point2D to)
        {
            var from = outline.At;
            var up = Math.Abs(to.X - from.X) * 0.55;
            var mid = P(from.X + (to.X - from.X) * 0.45, Math.Min(from.Y, to.Y) - up * 0.75);
            outline.Bow(P(from.X + (to.X - from.X) * 0.35, from.Y - up * 0.1), mid).Bow(P(from.X + (to.X - from.X) * 0.7, to.Y - up * 0.15), to);
        }
    }

    private static void BareTree(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var bark = colors.Main;
        var depth = full < 0.34 ? 3 : 4;
        var w = 6 + 1.5 * full;
        var twists = dice.Chance(0.5, 2) ? 1 : -1;

        // Up the left of every branch and down its right, from the ground round to the ground. Boughs
        // grown across one another make a tangle of lines, so of a few trees the clearest is taken.
        List<(Point2D Point, bool Sharp)> line = [], best = [];
        var salt = 0;
        var fewest = int.MaxValue;
        for (var attempt = 0; attempt < 12 && fewest > 0; attempt++)
        {
            salt = 100 + attempt * 10;
            line = [(P(-w - 6.5, 0), true), (P(-w - 0.6, -4), false)];
            Branch(P(0, -4), -Math.PI / 2 - twists * 0.12, dice.Between(25, 31, 3), w, depth, 1);
            line.Add((P(w + 0.6, -4), false));
            line.Add((P(w + 7, 0), true));
            line.Add((P(w * 0.4, 1.3), false));
            line.Add((P(0, 0.2), true));
            line.Add((P(-w * 0.6, 1.4), false));
            var crossings = Crossings(line);
            if (crossings < fewest)
                (fewest, best) = (crossings, line);
        }
        var ring = Outline.Through(best, closed: true);
        s.Closed(ring, bark);

        // The trunk's own two sides, foot to fork: the first few points, and the last few before the roots.
        var (leftFoot, leftMiddle, leftFork) = (best[1].Point, best[2].Point, best[3].Point);
        var (rightFork, rightMiddle, rightFoot) = (best[^7].Point, best[^6].Point, best[^5].Point);
        Point2D On(double up, double across)
        {
            Point2D Up(Point2D foot, Point2D middle, Point2D fork) => up < 0.5 ? Outline.Lerp(foot, middle, up * 2) : Outline.Lerp(middle, fork, up * 2 - 1);
            return Outline.Lerp(Up(leftFoot, leftMiddle, leftFork), Up(rightFoot, rightMiddle, rightFork), across);
        }
        // Shade down the right side: the trunk's own outline there, and back up inside it.
        s.Closed(new Outline(ring[^7].Point)
            .Curve(ring[^7].OutHandle, ring[^6].InHandle, ring[^6].Point)
            .Curve(ring[^6].OutHandle, ring[^5].InHandle, ring[^5].Point)
            .Curve(ring[^5].OutHandle, ring[^4].InHandle, ring[^4].Point)
            .Line(w * 0.6, 1.1).Bow(On(0.06, 0.66), On(0.5, 0.64)).Bow(On(0.8, 0.7), ring[^7].Point)
            .Closed(), Sketch.Shade, Ink.None);
        for (var i = 0; i < 4; i++)
        {
            var (across, up) = (0.16 + 0.2 * i, dice.Between(0, 0.3, 5, i));
            s.Open(Outline.Through([(On(up, across), false), (On(up + 0.22, across + twists * 0.05), false), (On(up + dice.Between(0.3, 0.5, 6, i), across), false)], closed: false));
        }
        if (dice.Chance(0.6, 7))
            s.Ellipse(On(0.62, 0.42).X, On(0.62, 0.42).Y, w * 0.24, w * 0.36, Sketch.Darker(bark, 0.45), Ink.Fine);

        void Branch(Point2D from, double angle, double length, double half, int left, int id)
        {
            var bow = dice.Between(0.1, 0.42, salt + 0, id) * (dice.Chance(0.5, salt + 1, id) ? 1 : -1);
            var (a1, a2) = (angle + bow, angle - bow * 0.8);
            var middle = P(from.X + Math.Cos(a1) * length * 0.5, from.Y + Math.Sin(a1) * length * 0.5);
            var end = P(middle.X + Math.Cos(a2) * length * 0.5, middle.Y + Math.Sin(a2) * length * 0.5);
            line.Add((Side(middle, angle, half * 0.84, -1), false));
            if (left <= 1)
            {
                line.Add((end, true));
            }
            else
            {
                var three = left >= 3 && dice.Chance(0.25 + 0.5 * full, salt + 2, id);
                var spread = dice.Between(0.42, 0.62, salt + 3, id);
                var tilt = dice.Between(-0.16, 0.16, salt + 4, id);
                double[] turns = three ? [-spread * 1.35, 0, spread * 1.35] : [-spread, spread];
                line.Add((Side(end, a2, half * 0.74, -1), false));
                for (var i = 0; i < turns.Length; i++)
                {
                    var heading = Upwards(a2 + turns[i] + tilt);
                    var root = Side(end, a2, half * 0.45, turns[i] / spread);
                    var grown = length * dice.Between(0.64, 0.82, salt + 5, id * 3 + i) * (three && i == 1 ? 1.05 : 1);
                    Branch(root, heading, grown, half * (three ? 0.5 : 0.6), left - 1, id * 3 + i);
                    if (i + 1 < turns.Length)
                    {
                        var crotch = Side(end, a2, half * 0.3, (turns[i] + turns[i + 1]) / spread);
                        line.Add((P(crotch.X + Math.Cos(a2) * half * 0.9, crotch.Y + Math.Sin(a2) * half * 0.9), true));
                    }
                }
                line.Add((Side(end, a2, half * 0.74, 1), false));
            }
            line.Add((Side(middle, angle, half * 0.84, 1), false));
        }

        static int Crossings(List<(Point2D Point, bool Sharp)> line)
        {
            var count = 0;
            for (var i = 0; i + 1 < line.Count; i++)
                for (var k = i + 2; k + 1 < line.Count; k++)
                {
                    var (a, b, c, d) = (line[i].Point, line[i + 1].Point, line[k].Point, line[k + 1].Point);
                    if (Left(a, b, c) != Left(a, b, d) && Left(c, d, a) != Left(c, d, b))
                        count++;
                }
            return count;

            static bool Left(Point2D a, Point2D b, Point2D c) => (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X) > 0;
        }

        // Branches droop, but never turn back into the ground.
        static double Upwards(double angle) => Math.Clamp(angle, -Math.PI * 1.04, Math.PI * 0.04);

        static Point2D Side(Point2D at, double angle, double by, double way) => P(at.X - Math.Sin(angle) * by * way, at.Y + Math.Cos(angle) * by * way);
    }

    private static void Palm(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var leaves = colors.Main;
        var bark = colors.Accent;
        var sway = dice.Between(4, 13, 3) * (dice.Chance(0.5, 4) ? 1 : -1);
        var crown = P(sway * 0.4, -72);
        Point2D Along(double t) => P(sway * (-0.6 + 2.2 * t - 1.2 * t * t), -72 * t);
        double Thick(double t) => 4.4 - 1.7 * t + 2.2 * Math.Pow(1 - t, 8);

        var fronds = 6 + 2 * (int)Math.Round(2 * full);
        // The fronds furthest back first: those pointing up, then the ones hanging down the sides.
        var order = Enumerable.Range(0, fronds).Select(i =>
        {
            var spread = 2.0 * i / (fronds - 1) - 1;
            return (Index: i, Angle: (spread * 1.72 + Math.Sign(spread) * 0.32) + dice.Between(-0.1, 0.1, 5, i));
        }).OrderBy(f => Math.Abs(f.Angle)).ToList();
        foreach (var (i, angle) in order.Where(f => Math.Abs(f.Angle) < 0.75))
            Frond(i, angle);

        var trunk = new List<(Point2D, bool)>();
        for (var i = 0; i <= 5; i++)
            trunk.Add((P(Along(i / 5.0).X - Thick(i / 5.0), Along(i / 5.0).Y), i is 0 or 5));
        for (var i = 5; i >= 0; i--)
            trunk.Add((P(Along(i / 5.0).X + Thick(i / 5.0), Along(i / 5.0).Y), i is 0 or 5));
        s.Closed(Outline.Through(trunk, closed: true), bark);
        var shade = new List<(Point2D, bool)>();
        for (var i = 0; i <= 5; i++)
            shade.Add((P(Along(i / 5.0).X + Thick(i / 5.0) * 0.25, Along(i / 5.0).Y), i is 0 or 5));
        for (var i = 5; i >= 0; i--)
            shade.Add((P(Along(i / 5.0).X + Thick(i / 5.0), Along(i / 5.0).Y), i is 0 or 5));
        s.Closed(Outline.Through(shade, closed: true), Sketch.Shade, Ink.None);
        for (var i = 1; i <= 7; i++)
        {
            var t = i / 8.2;
            var (at, half) = (Along(t), Thick(t));
            s.Open(new Outline(at.X - half, at.Y - 0.6).Bow(at.X, at.Y + 2.4, at.X + half * 0.95, at.Y - 0.8).Open());
        }

        foreach (var (i, angle) in order.Where(f => Math.Abs(f.Angle) >= 0.75))
            Frond(i, angle);
        var nuts = dice.Whole(0, 3, 6);
        for (var i = 0; i < nuts; i++)
            s.Ellipse(crown.X - 3.6 + i * 3.6, crown.Y + 3 + (i % 2) * 1.2, 2.5, 2.7, Sketch.Darker(bark, 0.35));

        void Frond(int i, double angle)
        {
            // A rib thrown up and out, then dropping under its own weight.
            var way = angle < 0 ? -1 : 1;
            var steep = Math.Abs(angle);
            var reach = (33 + 5 * full) * Math.Sin(Math.Min(steep, Math.PI / 2)) + 5;
            var up = 27 * Math.Cos(Math.Min(steep, 1.5)) + 6;
            var fall = 9 + 15 * Math.Min(steep, 2) * dice.Between(0.85, 1.15, 7, i);
            var pull = P(crown.X + way * reach * 0.52, crown.Y - up * 1.25);
            var tip = P(crown.X + way * reach * dice.Between(0.95, 1.05, 8, i), crown.Y - up + fall);
            Point2D Rib(double t) => P((1 - t) * (1 - t) * crown.X + 2 * t * (1 - t) * pull.X + t * t * tip.X, (1 - t) * (1 - t) * crown.Y + 2 * t * (1 - t) * pull.Y + t * t * tip.Y);
            var outline = new Outline(crown).Bow(P(pull.X, pull.Y - 3), tip);
            const int teeth = 4;
            for (var k = teeth - 1; k >= 0; k--)
            {
                var t = 0.08 + 0.92 * k / teeth;
                var on = Rib(t);
                var hang = 11 * Math.Sin(Math.PI * Math.Min(1, t + 0.16)) + 1.5;
                var end = Rib(Math.Min(1, t + 0.2));
                var point = P(end.X + way * 0.6, end.Y + hang);
                outline.Bow(P((outline.At.X + point.X) / 2 + way * 0.7, (outline.At.Y + point.Y) / 2), point);
                outline.Bow(P((on.X + point.X) / 2 + way * 0.8, (on.Y + point.Y) / 2), P(on.X, on.Y + 2.4));
            }
            s.Closed(outline.Closed(), way > 0 ? Sketch.Darker(leaves, 0.1) : leaves);
        }
    }

    // ---------------------------------------------------------------- low plants

    private static void Bush(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var leaves = colors.Main;
        var (width, height) = Size(recipe);
        var rx = width / 2;
        var middle = P(0, -height * 0.42);
        var count = 6 + (int)Math.Round(3 * full);
        var discs = new List<Foliage.Disc> { new(-rx * 0.3, -height * 0.4, height * 0.42), new(rx * 0.3, -height * 0.4, height * 0.42), new(0, -height * 0.3, height * 0.36), new(-rx * 0.55, -height * 0.24, height * 0.3), new(rx * 0.55, -height * 0.24, height * 0.3) };
        for (var i = 0; i < count; i++)
        {
            // Over the top, from one corner on the ground to the other.
            var angle = Math.PI * (1 + (i + dice.Between(-0.2, 0.2, 3, i)) / (count - 1));
            var r = height * dice.Between(0.21, 0.33, 4, i) * (i == 0 || i == count - 1 ? 0.85 : 1);
            discs.Add(new(Math.Cos(angle) * (rx - r), -height * 0.2 + Math.Sin(angle) * (height * 0.8 - r), r));
        }
        Leaves(s, dice, new Foliage(discs, middle, ground: 0), leaves, P(0, -height * 0.5), rx * 0.95, height * 0.46, 5 + (int)Math.Round(3 * full));

        // Some bushes are in berry, or in bloom - always when given a second colour.
        var bloom = dice.At(5);
        if (bloom > 0.55 && recipe.Accent is null)
            return;
        var color = colors.Accent;
        for (var i = 0; i < 6 + (int)Math.Round(6 * full); i++)
        {
            var angle = i * 2.399963 + bloom * 6;
            var reach = Math.Sqrt((i + 0.5) / (6 + 6 * full)) * 0.78;
            var (x, y) = (Math.Cos(angle) * rx * reach, -height * 0.47 + Math.Sin(angle) * height * 0.4 * reach);
            if (bloom < 0.25)
                s.Ellipse(x, y, 1.5, 1.5, color, Ink.Fine);
            else
                Rosette(s, P(x, y), 2.7, 5, 0.5, color, dice.At(7, i), Ink.Fine);
        }
    }

    private static void Flowers(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var shape = BlossomShape(dice);
        var petals = colors.Main;
        var green = colors.Accent;
        var count = 1 + (int)Math.Round(5 * full);
        var spread = Math.Max(Size(recipe).Width / 2 - 8, 0);
        var late = dice.Whole(0, 1, 10);
        // Tall ones at the back in the middle, short ones in front.
        var stems = Enumerable.Range(0, count).Select(i =>
        {
            var across = count == 1 ? 0 : 2.0 * i / (count - 1) - 1;
            var head = P(across * spread + dice.Between(-1, 1, 4, i), -(count == 1 ? 32 : 31 - 8 * across * across - ((i + late) % 2) * 5.5 - dice.Between(0, 2.5, 5, i)));
            return (Index: i, Head: head, Foot: P(across * 3.4, 0));
        }).OrderBy(f => f.Head.Y).ToList();

        // Leaves from the foot of the plant, then a stem and a blossom each.
        var blades = 2 + (int)Math.Round(3 * full);
        for (var i = 0; i < blades; i++)
        {
            var across = 2.0 * i / (blades - 1) - 1;
            var tip = P(across * (9 + spread * 0.55) + dice.Between(-1, 1, 6, i), -9 - dice.Between(0, 5, 7, i) - 4 * (1 - Math.Abs(across)));
            Blade(s, P(across * 2.5, 0), tip, 2.3, across * 4, green, shaded: across > 0);
        }
        foreach (var (i, head, foot) in stems)
        {
            var bow = P(foot.X + (head.X - foot.X) * 0.25, head.Y * 0.55);
            const double w = 0.75;
            s.Closed(new Outline(foot.X - w, 0).Bow(bow.X - w, bow.Y, head.X - w, head.Y).Line(head.X + w, head.Y).Bow(bow.X + w, bow.Y, foot.X + w, 0).Closed(), green);
            var side = dice.Chance(0.5, 8, i) ? 1 : -1;
            var node = P((foot.X + head.X) / 2 * 0.72 + bow.X * 0.28, head.Y * 0.5);
            if (count < 5 || i % 2 == 0)
                Blade(s, node, P(node.X + side * 6.5, node.Y - 5), 1.7, side * 2, green, shaded: side > 0);
            Blossom(s, dice, head, shape, dice.Between(0.9, 1.08, 9, i) * (count == 1 ? 1.15 : 1.02 - 0.025 * count), petals, green, i);
        }
    }

    private static void Blossom(Sketch s, SeededDice dice, Point2D at, int shape, double size, ColorValue petals, ColorValue green, int index)
    {
        var turn = dice.At(20, index);
        switch (shape)
        {
            case 0: // a daisy
                Rosette(s, at, 7.2 * size, 11, 0.42, petals, turn, Ink.Line);
                Middle(2.5 * size, Pollen);
                break;
            case 1: // a sunflower
                Rosette(s, at, 7.8 * size, 13, 0.55, petals, turn, Ink.Line, pointed: true);
                Middle(3.6 * size, DarkMiddle);
                break;
            case 2: // five round petals
                Rosette(s, at, 6.6 * size, 5, 0.38, petals, turn, Ink.Line);
                Middle(1.7 * size, Pollen);
                break;
            case 3: // a tulip, from the side
            {
                var (w, h) = (4.6 * size, 5.6 * size);
                var (x, y) = (at.X, at.Y + 2);
                s.Closed(new Outline(x, y).Curve(P(x + w * 1.1, y), P(x + w * 1.1, y - h * 0.8), P(x + w, y - h * 1.5)).Bow(P(x + w * 0.7, y - h * 1.1), P(x + w * 0.45, y - h)).Line(x, y - h * 1.6).Line(x - w * 0.45, y - h).Bow(P(x - w * 0.7, y - h * 1.1), P(x - w, y - h * 1.5)).Curve(P(x - w * 1.1, y - h * 0.8), P(x - w * 1.1, y), P(x, y)).Closed(), petals);
                s.Closed(new Outline(x, y).Curve(P(x + w * 1.1, y), P(x + w * 1.1, y - h * 0.8), P(x + w, y - h * 1.5)).Bow(P(x + w * 0.7, y - h * 1.1), P(x + w * 0.45, y - h)).Bow(P(x + w * 0.5, y - h * 0.4), P(x, y)).Closed(), Sketch.Shade, Ink.None);
                s.Open(new Outline(x - w * 0.45, y - h).Bow(P(x - w * 0.35, y - h * 0.6), P(x - w * 0.1, y - h * 0.35)).Open());
                s.Open(new Outline(x + w * 0.45, y - h).Bow(P(x + w * 0.35, y - h * 0.6), P(x + w * 0.1, y - h * 0.35)).Open());
                break;
            }
            default: // a rose: a round head with a curl in it
                s.Closed(new Outline(at.X - 3 * size, at.Y + 3.5 * size).Line(at.X - 1.2, at.Y + 1).Line(at.X, at.Y + 6.5 * size).Line(at.X + 1.2, at.Y + 1).Line(at.X + 3 * size, at.Y + 3.5 * size).Line(at.X, at.Y).Closed(), green);
                s.Closed(new Foliage([new(at.X, at.Y, 4.6 * size), .. Enumerable.Range(0, 5).Select(k => (turn + k) * Math.PI * 0.4).Select(a => new Foliage.Disc(at.X + Math.Cos(a) * 2.6 * size, at.Y + Math.Sin(a) * 2.6 * size, 3 * size))], at).Ring(), petals);
                s.Open(new Outline(at.X - 3.2 * size, at.Y + 0.6 * size).Arc(P(at.X + 2.8 * size, at.Y + 0.4 * size), -2.4).Arc(P(at.X - 1.6 * size, at.Y - 0.6 * size), -2.7).Arc(P(at.X + 1.2 * size, at.Y - 0.5 * size), 2.6).Open());
                break;
        }

        void Middle(double r, ColorValue color)
        {
            s.Ellipse(at.X, at.Y, r, r * 0.95, color);
            s.Closed(new Outline(at.X + r * 0.6, at.Y - r * 0.7).Arc(P(at.X - r * 0.6, at.Y + r * 0.72), Math.PI).Arc(P(at.X + r * 0.6, at.Y - r * 0.7), -1.6).Closed(), Sketch.Shade, Ink.None);
        }
    }

    /// <summary>A flower's petals as one ring, notched in to <paramref name="notch"/> of its radius between them.</summary>
    private static void Rosette(Sketch s, Point2D at, double radius, int count, double notch, ColorValue color, double turn, Ink ink, bool pointed = false)
    {
        Point2D On(double angle, double r) => P(at.X + Math.Cos(angle) * r, at.Y + Math.Sin(angle) * r);
        var step = 2 * Math.PI / count;
        var start = turn * step;
        var outline = new Outline(On(start, radius * notch));
        for (var i = 0; i < count; i++)
        {
            var (a, b) = (start + i * step, start + (i + 1) * step);
            if (pointed)
                outline.Bow(On(a + step * 0.12, radius * 0.85), On(a + step / 2, radius)).Bow(On(b - step * 0.12, radius * 0.85), On(b, radius * notch));
            else
                outline.Curve(On(a - step * 0.06, radius * 1.12), On(b + step * 0.06, radius * 1.12), On(b, radius * notch));
        }
        s.Closed(outline.Closed(), color, ink);
    }

    /// <summary>A leaf or a blade of grass from <paramref name="foot"/> to its point, bowed upwards, with a rib when it's wide enough for one.</summary>
    private static void Blade(Sketch s, Point2D foot, Point2D tip, double half, double lean, ColorValue color, bool shaded)
    {
        var middle = P((foot.X + tip.X) / 2 - lean * 0.5, (foot.Y + tip.Y) / 2 - Math.Abs(lean) * 0.55);
        var along = Outline.Distance(foot, tip);
        var (nx, ny) = (-(tip.Y - foot.Y) / along * half, (tip.X - foot.X) / along * half);
        s.Closed(new Outline(foot.X, foot.Y).Bow(P(middle.X + nx * 1.6, middle.Y + ny * 1.6), tip).Bow(P(middle.X - nx * 1.6, middle.Y - ny * 1.6), foot).Closed(), shaded ? Sketch.Darker(color, 0.14) : color);
        if (half > 1.5)
            s.Open(new Outline(foot.X, foot.Y).Bow(middle, Outline.Lerp(middle, tip, 0.62)).Open());
    }

    private static void Grass(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var green = colors.Main;
        var count = 9 + (int)Math.Round(12 * full);
        var spread = Size(recipe).Width / 2;
        var seedHeads = recipe.Accent is not null || dice.Chance(0.35, 2);
        var ears = colors.Accent;
        for (var i = 0; seedHeads && i < 2 + (int)Math.Round(2 * full); i++)
        {
            var across = (i + 0.5) / (2 + Math.Round(2 * full)) * 1.3 - 0.65 + dice.Between(-0.1, 0.1, 9, i);
            var tip = P(across * spread, -24 - dice.Between(0, 3, 10, i));
            s.Open(new Outline(across * spread * 0.4, -1).Bow(across * spread * 0.6, -14, tip).Open(), Ink.Line);
            s.Ellipse(tip.X, tip.Y - 1.4, 1.1, 2.8, ears);
        }
        for (var row = 0; row < 2; row++)
        {
            // The back row tall and darker, the front row short, between its blades.
            var here = row == 0 ? (count + 1) / 2 : count / 2;
            for (var i = 0; i < here; i++)
            {
                var k = row * 40 + i;
                var across = (2.0 * i + (row == 0 ? 0 : 0.5)) / Math.Max(here - 0.5, 1) - 1 + dice.Between(-0.08, 0.08, 3, k);
                across = Math.Clamp(across, -1, 1);
                var tall = (row == 0 ? 26 - 11 * across * across : 16 - 6 * across * across) * dice.Between(0.8, 1, 4, k);
                var foot = P(across * spread * 0.5, dice.Between(-0.8, 0, 5, k));
                var tip = P(across * spread, -tall);
                var lean = across * 5 + dice.Between(-1.5, 1.5, 6, k);
                Blade(s, foot, tip, 1.15 + 0.25 * dice.At(7, k), lean, row == 0 ? Sketch.Darker(green, 0.16) : green, shaded: dice.Chance(0.3, 8, k));
            }
        }
    }

    private static void Cactus(Sketch s, SeededDice dice, double full, PlantRecipe recipe, (ColorValue Main, ColorValue Accent) colors)
    {
        var green = colors.Main;
        var r = 7.5 + dice.Between(-0.6, 0.8, 2);
        var arms = 1 + (int)Math.Round(2 * full);
        var first = dice.Chance(0.5, 3) ? 1 : -1;
        var reach = Size(recipe).Width / 2;
        for (var i = 0; i < arms; i++)
        {
            var way = i % 2 == 0 ? first : -first;
            var w = (i < 2 ? 4.6 : 3.3) * dice.Between(0.94, 1.05, 4, i);
            var from = i < 2 ? -18 - 9 * i - dice.Between(0, 5, 5, i) : -40.0;
            var outer = (i < 2 ? Math.Max(reach, r + 2 * w + 2.5) : r + 2 * w + 1.8) * way;
            var top = i < 2 ? from - dice.Between(17, 24, 6, i) : from - 11;
            if (i == 2)
                (from, top) = (Math.Min(from, -46), -57);
            // An elbow: out from the body, then up, ending round.
            var inner = outer - way * 2 * w;
            var bend = Math.Min(w * 1.5, Math.Abs(inner) - r + w);
            s.Closed(new Outline(0, from + w).Line(outer - way * (w + bend) * 0.9, from + w)
                .Curve(P(outer - way * w * 0.5, from + w), P(outer, from + w * 0.2), P(outer, from - w))
                .Line(outer, top + w).Arc(P(inner, top + w), -way * Math.PI).Line(inner, from - w * 1.6).Bow(P(inner, from - w), P(inner - way * w * 0.7, from - w)).Line(0, from - w).Closed(), green);
            s.Open(new Outline(outer - way * (w + bend), from).Curve(P(outer - way * w * 1.3, from), P(outer - way * w, from - w * 0.4), P(outer - way * w, from - w * 1.4)).Line(outer - way * w, top + w * 0.9).Open());
            if (way > 0)
                s.Closed(new Outline(outer, from - w).Line(outer, top + w).Arc(P(outer - w, top), -Math.PI / 2).Bow(P(outer - w * 0.35, top + w * 0.6), P(outer - w * 0.55, top + w * 2)).Line(outer - w * 0.55, from - w).Bow(P(outer - w * 0.6, from + w * 0.4), P(outer - w * 2, from + w)).Curve(P(outer - w * 0.5, from + w), P(outer, from + w * 0.2), P(outer, from - w)).Closed(), Sketch.Shade, Ink.None);
        }

        const double head = -62;
        s.Closed(new Outline(-r * 0.86, 0).Bow(-r * 1.02, -10, -r, -24).Line(-r, head + r).Arc(P(r, head + r), Math.PI).Line(r, -24).Bow(r * 1.02, -10, r * 0.86, 0).Bow(0, 1.4, -r * 0.86, 0).Closed(), green);
        s.Closed(new Outline(r * 0.45, 0.4).Line(r * 0.5, head + r * 1.1).Bow(r * 0.45, head + r * 0.3, r * 0.05, head).Arc(P(r, head + r), Math.PI / 2 - 0.05).Line(r, -24).Bow(r * 1.02, -10, r * 0.86, 0).Closed(), Sketch.Shade, Ink.None);
        foreach (var x in new[] { -0.45, 0.05, 0.52 })
            s.Open(new Outline(x * r * 0.95, -2.5).Line(x * r, -26).Line(x * r, head + r * (1.05 + Math.Abs(x) * 0.5)).Open());
        for (var i = 0; i < 7; i++)
        {
            var (x, y) = ((i % 2 == 0 ? -0.72 : i % 4 == 1 ? -0.2 : 0.28) * r, -7 - i * 6.6 - dice.Between(0, 2, 7, i));
            s.Polyline(Ink.Fine, P(x - 0.8, y - 1.3), P(x, y), P(x + 0.8, y - 1.3));
        }
        if (recipe.Accent is null && dice.At(8) > 0.55)
            return;
        var bloom = colors.Accent;
        Rosette(s, P(dice.Between(-2, 2, 10), head - 1), 4.2, 6, 0.5, bloom, dice.At(11), Ink.Line, pointed: true);
        s.Ellipse(dice.Between(-2, 2, 10), head - 1, 1.2, 1.2, Pollen, Ink.Fine);
    }
}

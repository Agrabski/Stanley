using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.StickerLibrary;
using Xunit;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Rendering.Tests;

/// <summary>The library's animal ears and tails (#40) drawn: moving with the face, in the hair's colour, on any body.</summary>
public class AnimalPartsTests
{
    private const double Unit = 500;
    private static readonly CharacterPlacement Placement = new(new Point2D(300, 640), Unit, false);

    public static TheoryData<string> Keys => new(Library.All.Where(s => StickerSlots.AnimalParts.Contains(s.Slot)).Select(s => s.Key));

    private enum Face { Neutral, Happy, Sad, Angry }

    private static PoseData Pose(Face face, ViewAngle view = ViewAngle.Front) =>
        new(view, [], face == Face.Neutral ? [] : new SortedDictionary<string, string> { [StickerSlots.Eyes] = face.ToString().ToLowerInvariant() });

    private static (CharacterDefinition Character, StickerAsset Worn) Wearing(string key, CharacterDefinition? on = null)
    {
        var asset = Library.Find(key)!.Instantiate();
        var character = on ?? CharacterDefinition.Create("A");
        var stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(character.Stickers.ToDictionary()) { [asset.Sticker.Slot] = [asset.Id] };
        return (character with { Wardrobe = character.Wardrobe.With(asset), Stickers = stickers }, asset);
    }

    private static SKRect Box(CharacterDefinition character, StickerAsset worn, Face preset = Face.Neutral, ViewAngle view = ViewAngle.Front)
    {
        using var outline = CharacterRenderers.Default.BuildStickerOutline(character, Placement, worn.Id, view, Pose(preset, view));
        return outline.TightBounds;
    }

    private static SKBitmap Draw(CharacterDefinition character, ViewAngle view = ViewAngle.Front)
    {
        var bitmap = new SKBitmap(600, 700);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        CharacterRenderers.Default.Draw(canvas, character, Placement, 1f, view, Pose(Face.Neutral, view));
        return bitmap;
    }

    private static int Count(SKBitmap bitmap, SKColor color)
    {
        var n = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                n += bitmap.GetPixel(x, y) == color ? 1 : 0;
        return n;
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void Every_pair_of_ears_and_tail_moves_with_the_face_in_both_views(string key)
    {
        var (character, worn) = Wearing(key);
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.Profile })
        {
            // Calm, happy, sad and angry are four different shapes.
            var boxes = new[] { Face.Neutral, Face.Happy, Face.Sad, Face.Angry }.Select(e => Box(character, worn, e, view)).ToList();
            Assert.Equal(4, boxes.Distinct().Count());
            // They droop when it's sad and rise when it's happy.
            Assert.True(boxes[2].Top > boxes[0].Top && boxes[1].Top < boxes[0].Top, $"{key} {view}: {string.Join(" ", boxes)}");
        }
    }

    [Theory]
    [MemberData(nameof(Keys))]
    public void They_are_the_hairs_colour_until_given_their_own(string key)
    {
        var (character, worn) = Wearing(key);
        var (green, blue) = (new SKColor(0x22, 0xaa, 0x44), new SKColor(0x22, 0x44, 0xee));
        character = character with { ColorSlots = new SortedDictionary<string, ColorValue> { ["hair"] = ColorValue.FromHex("#22aa44") } };
        using (var following = Draw(character))
            Assert.True(Count(following, green) > 40);

        character = character with { ColorSlots = new SortedDictionary<string, ColorValue>(character.ColorSlots) { [worn.Sticker.Slot] = ColorValue.FromHex("#2244ee") } };
        using var own = Draw(character);
        Assert.Equal(0, Count(own, green));
        Assert.True(Count(own, blue) > 40);
    }

    [Fact]
    public void A_tail_is_behind_the_body_and_starts_at_its_edge_however_wide_it_is()
    {
        foreach (var preset in BodyPresets.All)
        {
            var body = CharacterDefinition.Create("A") with { Body = BodyPresets.Shape(preset) };
            var (character, tail) = Wearing("tail/cat", body);
            foreach (var view in new[] { ViewAngle.Front, ViewAngle.Profile })
            {
                using var skin = CharacterRenderers.Default.BuildSilhouette(body, Placement, view, Pose(Face.Neutral, view));
                using var outline = CharacterRenderers.Default.BuildStickerOutline(character, Placement, tail.Id, view, Pose(Face.Neutral, view));
                using var hidden = skin.Op(outline, SKPathOp.Intersect);
                using var shown = outline.Op(skin, SKPathOp.Difference);
                Assert.False(hidden.IsEmpty, $"{preset} {view}: grows out of the body");
                Assert.True(shown.TightBounds.Height > 0.4 * outline.TightBounds.Height, $"{preset} {view}: most of it shows");
                // A click where it goes behind the body is a click on the body.
                var root = hidden.TightBounds;
                var points = Enumerable.Range(1, 99).Select(i => new SKPoint(root.Left + root.Width * (i % 10) / 10, root.Top + root.Height * (i / 10) / 10)).Where(p => hidden.Contains(p.X, p.Y)).ToList();
                Assert.NotEmpty(points);
                Assert.All(points, p => Assert.Null(CharacterRenderers.Default.StickerAt(character, Placement, new Point2D(p.X, p.Y), view, Pose(Face.Neutral, view))));
            }
        }
    }

    [Fact]
    public void Resizing_and_turning_a_tail_keeps_it_on_the_body()
    {
        var (character, tail) = Wearing("tail/fox");
        var part = tail.Sticker.Parts.Single();
        var changed = character with { Wardrobe = character.Wardrobe.With(tail with { Sticker = tail.Sticker with { Parts = [part with { Art = part.Art! with { Scale = 1.8, Rotation = -40 } }] } }) };
        using var skin = CharacterRenderers.Default.BuildSilhouette(CharacterDefinition.Create("A"), Placement);
        // Its hidden end stays right where it grows from: the hip, not somewhere its middle swung it to.
        SKRect Root(CharacterDefinition c)
        {
            using var outline = CharacterRenderers.Default.BuildStickerOutline(c, Placement, tail.Id);
            using var hidden = skin.Op(outline, SKPathOp.Intersect);
            return hidden.TightBounds;
        }
        var (before, after) = (Root(character), Root(changed));
        Assert.True(SKRect.Intersect(before, after) is { Width: > 0, Height: > 0 }, $"{before} {after}");
        Assert.True(Box(changed, tail).Width > 1.2 * Box(character, tail).Width);
    }

    [Fact]
    public void A_creature_thats_a_head_on_legs_has_ears_and_a_tail_too()
    {
        var creature = CharacterDefinition.Create("A") with { Modules = CreaturePresets.Get("Head-on-legs")!.Body };
        Assert.Null(creature.Modules!.Torso);
        var (eared, ears) = Wearing("ears/cat", creature);
        var (both, tail) = Wearing("tail/cat", eared);
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.Profile })
        {
            var body = CharacterRig.Extent(creature, view);
            var top = 640 + body.Top * Unit;
            var ear = Box(both, ears, view: view);
            Assert.True(ear.Top < top && ear.Bottom > top, $"{view}: ears on top of the head, {ear} {top}");
            var box = Box(both, tail, view: view);
            Assert.True(box.MidY > ear.Bottom && box.Bottom < 640, $"{view}: the tail is low on it, {box}");
            Assert.True(view == ViewAngle.Front ? box.Right > 300 + body.Right * Unit : box.Left < 300 + body.Left * Unit, $"{view}: and shows, {box}");
        }
        // With neither there's nothing to grow a tail from.
        var legs = creature with { Modules = creature.Modules with { Head = null } };
        Assert.True(Box(Wearing("tail/cat", legs).Character, tail).IsEmpty);
    }

    [Fact]
    public void Fur_behind_the_head_leaves_the_neck_without_a_line()
    {
        // The far ear's fine tufts are behind the head; the line hidden where head meets neck must
        // stay hidden whatever ears are worn.
        foreach (var key in Library.ForSlot(StickerSlots.Ears).Select(s => s.Key))
        {
            foreach (var expression in new[] { Face.Neutral, Face.Happy, Face.Sad, Face.Angry })
            {
                using var bitmap = new SKBitmap(600, 700);
                using var canvas = new SKCanvas(bitmap);
                canvas.Clear(SKColors.White);
                CharacterRenderers.Default.Draw(canvas, Wearing(key).Character, Placement, 1f, ViewAngle.Profile, Pose(expression, ViewAngle.Profile));
                var chin = CharacterRig.Build(CharacterDefinition.Create("A"), ViewAngle.Profile, null).Regions.Head;
                var (x, y) = ((int)(300 + chin.Center.X * Unit), (int)(640 + (chin.Center.Y + chin.RadiusY) * Unit));
                for (var dy = -3; dy <= 3; dy++)
                    Assert.True(bitmap.GetPixel(x, y + dy).Red > 0xc0, $"{key} {expression}: a line under the chin at {dy}");
            }
        }
    }

    [Fact]
    public void A_layer_can_say_where_its_attached()
    {
        const string svg = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><g id="a" data-stanley-pivot="2.5,-3"><rect width="9" height="9"/></g><g id="b" data-stanley-pivot="nope"><rect width="9" height="9"/></g></svg>""";
        var art = StickerSvg.Parse(svg);
        Assert.Equal(new SKPoint(2.5f, -3), art.Pivot("a"));
        Assert.Null(art.Pivot("b"));
        Assert.Null(art.Pivot("c"));
    }
}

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

/// <summary>
/// Dragging a print across a hoodie makes a new character on every pointer move (#190). Its drawing is made
/// from the last one - only the print drawn again - not built from nothing, and comes out the very same
/// (docs/sticker-system.md §19).
/// </summary>
public class PrintRedrawTests
{
    private const int Size = 500;

    private static CharacterDefinition Wearing(bool shapes, params string[] keys)
    {
        var character = CharacterDefinition.Create("A");
        if (shapes)
            character = character with { Modules = CreaturePresets.Default };
        var stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>();
        var wardrobe = Wardrobe.Empty;
        foreach (var key in keys)
        {
            var asset = Library.Find(key)!.Preview;
            stickers[asset.Sticker.Slot] = [asset.Id];
            wardrobe = wardrobe.With(asset);
        }
        return character with { Stickers = stickers, Wardrobe = wardrobe };
    }

    private static StickerAsset Print(CharacterDefinition character) => character.Wardrobe.Find(character.Stickers[StickerSlots.Print].Single())!;

    /// <summary>The character with its print moved by <paramref name="dx"/>, <paramref name="dy"/> (template units), as a drag of it does.</summary>
    private static CharacterDefinition Moved(CharacterDefinition character, double dx, double dy, double? scale = null)
    {
        var print = Print(character);
        var parts = print.Sticker.Parts.Select(p => p with { Art = p.Art! with { Offset = new Point2D(dx, dy), Scale = scale } }).ToList();
        return character with { Wardrobe = character.Wardrobe.With(print with { Sticker = print.Sticker with { Parts = parts } }) };
    }

    private static byte[] Pixels(FigureRenderer renderer, CharacterDefinition character, ViewAngle view, PoseData? pose = null)
    {
        using var bitmap = new SKBitmap(Size, Size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        renderer.Draw(canvas, character, new CharacterPlacement(new Point2D(Size / 2, Size - 20), (Size - 40) / CharacterRig.Height(character), false), 2f, view, pose);
        return bitmap.Bytes;
    }

    public static TheoryData<bool, ViewAngle> Figures() => new()
    {
        { true, ViewAngle.ThreeQuarter }, { true, ViewAngle.Front }, { true, ViewAngle.Profile },
        { false, ViewAngle.ThreeQuarter }, { false, ViewAngle.Front }, { false, ViewAngle.Profile },
    };

    [Theory]
    [MemberData(nameof(Figures))]
    public void A_moved_print_is_drawn_again_alone_and_the_drawing_is_the_one_built_from_nothing(bool shapes, ViewAngle view)
    {
        var character = Wearing(shapes, "top/hoodie", "bottom/shorts", "print/star");
        var dragging = new FigureRenderer();
        var before = Pixels(dragging, character, view);
        Assert.Equal((1, 0), (dragging.Builds, dragging.Redraws));

        var moves = new (double X, double Y, double? Scale)[] { (4, 0, null), (9, -6, null), (-12, 10, null), (-12, 22, 1.6), (15, 30, 0.7) };
        for (var i = 0; i < moves.Length; i++)
        {
            var moved = Moved(character, moves[i].X, moves[i].Y, moves[i].Scale);
            var drawn = Pixels(dragging, moved, view);
            Assert.Equal((1, i + 1), (dragging.Builds, dragging.Redraws));

            var fresh = new FigureRenderer();
            Assert.Equal(Pixels(fresh, moved, view), drawn);
            Assert.Equal((1, 0), (fresh.Builds, fresh.Redraws));
            if (view != ViewAngle.Profile) // side on, a print on the chest isn't seen
                Assert.NotEqual(before, drawn);

            // Not just the picture: where it's clicked, its outline and the figure's extent are the same too.
            var placement = new CharacterPlacement(new Point2D(0, 0), 1, false);
            Assert.Equal(fresh.Extent(moved, view), dragging.Extent(moved, view));
            using var a = fresh.BuildStickerOutline(moved, placement, Print(moved).Id, view);
            using var b = dragging.BuildStickerOutline(moved, placement, Print(moved).Id, view);
            Assert.Equal(a.TightBounds, b.TightBounds);
            var middle = new Point2D(a.TightBounds.MidX, a.TightBounds.MidY);
            Assert.Equal(fresh.StickerAt(moved, placement, middle, view), dragging.StickerAt(moved, placement, middle, view));
        }
    }

    [Fact]
    public void A_typed_print_and_a_posed_character_are_redrawn_the_same_way()
    {
        var text = new StickerAsset(new Sticker(StickerId.New(), "HELLO", StickerSlots.Print,
                [new StickerPart("print", BodyRegion.Torso, Art: new PartArt(ArtMapping.Pin, KeepReadable: true), Clip: PartClip.Clothes, Text: new PartText("HELLO"))],
                new SortedDictionary<string, ColorValue> { ["print"] = ColorValue.FromHex("#ff0000") }, ["default"]),
            new Dictionary<string, ArtFile>());
        var character = Wearing(true, "top/hoodie");
        character = character with
        {
            Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(character.Stickers) { [StickerSlots.Print] = [text.Id] },
            Wardrobe = character.Wardrobe.With(text)
        };
        var pose = new PoseData(ViewAngle.ThreeQuarter, [new(HumanoidBone.RightUpperArm, 50), new(HumanoidBone.RightLowerArm, -80)], []);
        var dragging = new FigureRenderer();
        Pixels(dragging, character, ViewAngle.ThreeQuarter, pose);
        var builds = dragging.Builds;

        foreach (var (dx, dy) in new[] { (5.0, 3.0), (-8, 12), (10, 20) })
        {
            var moved = Moved(character, dx, dy);
            Assert.Equal(Pixels(new FigureRenderer(), moved, ViewAngle.ThreeQuarter, pose), Pixels(dragging, moved, ViewAngle.ThreeQuarter, pose));
        }
        Assert.Equal(builds, dragging.Builds);
        Assert.Equal(3, dragging.Redraws);
    }

    [Fact]
    public void A_print_dragged_off_the_clothes_is_built_from_nothing_while_it_is_off_them()
    {
        // Off the hoodie it's drawn whole, so it can be found again: then the figure's outline goes round it.
        var character = Wearing(true, "top/hoodie", "print/star");
        var dragging = new FigureRenderer();
        Pixels(dragging, character, ViewAngle.Front);
        foreach (var (dx, dy) in new[] { (5.0, 0.0), (0, -400), (0, -410), (6, 0), (8, 2) })
        {
            var moved = Moved(character, dx, dy);
            Assert.Equal(Pixels(new FigureRenderer(), moved, ViewAngle.Front), Pixels(dragging, moved, ViewAngle.Front));
        }
        // On, off (built), still off (built), back on (from the last drawing in which it was on), on.
        Assert.Equal((3, 3), (dragging.Builds, dragging.Redraws));
    }

    [Fact]
    public void Anything_else_changing_builds_the_drawing_from_nothing()
    {
        var character = Wearing(false, "top/hoodie", "print/star");
        var renderer = new FigureRenderer();
        Pixels(renderer, character, ViewAngle.Front);

        // Another colour for the hoodie, a different body, the print's own turn with the hoodie's length changed too.
        var recoloured = character with { ColorSlots = new SortedDictionary<string, ColorValue>(character.ColorSlots) { ["top"] = ColorValue.FromHex("#aa0000") } };
        var taller = character with { Body = character.Body with { Height = 1.1 } };
        var hoodie = character.Wardrobe.Find(character.Stickers[StickerSlots.Top].Single())!;
        var shorter = Moved(character, 3, 3);
        shorter = shorter with
        {
            Wardrobe = shorter.Wardrobe.With(hoodie with
            {
                Sticker = hoodie.Sticker with { Parts = hoodie.Sticker.Parts.Select(p => p.Region == BodyRegion.Arm ? p with { Cover = p.Cover! with { To = 0.4 } } : p).ToList() }
            })
        };
        foreach (var changed in new[] { recoloured, taller, shorter })
            Assert.Equal(Pixels(new FigureRenderer(), changed, ViewAngle.Front), Pixels(renderer, changed, ViewAngle.Front));
        Assert.Equal((4, 0), (renderer.Builds, renderer.Redraws));

        // A sticker that isn't a print (the hoodie's strings are drawn art, but it has covers): built.
        var moved = Moved(Wearing(false, "top/hoodie", "print/star", "outer/zip-jacket"), 4, 4);
        var open = new FigureRenderer();
        Pixels(open, Wearing(false, "top/hoodie", "print/star", "outer/zip-jacket"), ViewAngle.Front);
        // Under a jacket with its front cut open, a print may show where nothing else is painted: built too.
        Assert.Equal(Pixels(new FigureRenderer(), moved, ViewAngle.Front), Pixels(open, moved, ViewAngle.Front));
        Assert.Equal(0, open.Redraws);
    }
}

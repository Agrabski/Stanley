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

/// <summary>The built-in tongue (#144): any character sticks it out when the expression says so, whatever mouth it wears.</summary>
public class TongueTests
{
    private static readonly CharacterPlacement Placement = new(new Point2D(300, 1320), 1200, false);

    private static PoseData Pose(string variant, ViewAngle view = ViewAngle.Front) =>
        new(view, [], new SortedDictionary<string, string> { [StickerSlots.Tongue] = variant });

    /// <summary>The box round everything tongue-pink; empty if nothing is.</summary>
    private static SKRectI Pink(CharacterDefinition character, string variant, ViewAngle view = ViewAngle.Front)
    {
        using var bitmap = new SKBitmap(600, 1400);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        CharacterRenderers.Default.Draw(canvas, character, Placement, 3f, view, Pose(variant, view));
        var box = SKRectI.Empty;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y) == new SKColor(0xea, 0x74, 0x82))
                {
                    var pixel = new SKRectI(x, y, x + 1, y + 1);
                    box = box.IsEmpty ? pixel : SKRectI.Union(box, pixel);
                }
        return box;
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.Profile)]
    public void Every_variant_but_in_shows_a_tongue_in_both_views(ViewAngle view)
    {
        var character = CharacterDefinition.Create("A");
        foreach (var variant in Tongue.Sticker.Sticker.Variants)
            Assert.Equal(variant == "neutral", Pink(character, variant, view).IsEmpty);
        Assert.True(Pink(character, "gone", view).IsEmpty); // a hand-edited file's unknown one is no tongue
        Assert.True(Pink(character, "long", view).Height > Pink(character, "out", view).Height);
    }

    [Fact]
    public void It_points_where_its_told()
    {
        var character = CharacterDefinition.Create("A");
        var (left, right, up, down) = (Pink(character, "left"), Pink(character, "right"), Pink(character, "up"), Pink(character, "out"));
        Assert.True(left.MidX < 300 && right.MidX > 300, $"{left} {right}");
        Assert.True(up.MidY < down.MidY, $"{up} {down}");
    }

    [Fact]
    public void It_stays_in_a_mouth_that_was_moved_resized_or_turned()
    {
        CharacterDefinition Wearing(Func<PartArt, PartArt> placed)
        {
            var asset = Library.Find("mouth/simple")!.Instantiate();
            var part = asset.Sticker.Parts[0];
            asset = asset with { Sticker = asset.Sticker with { Parts = [part with { Art = placed(part.Art!) }] } };
            var character = CharacterDefinition.Create("A");
            return character with
            {
                Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>> { [StickerSlots.Mouth] = [asset.Id] },
                Wardrobe = character.Wardrobe.With(asset),
            };
        }

        var usual = Pink(Wearing(a => a), "long");
        var moved = Pink(Wearing(a => a with { Offset = new Point2D(0, -20) }), "long");
        Assert.InRange(usual.Top - moved.Top, 15, 30);

        // Rooted at the mouth: a bigger one hangs further down, an upside-down one stands up from it.
        var bigger = Pink(Wearing(a => a with { Scale = 1.5 }), "long");
        Assert.InRange(bigger.Top, usual.Top - 1, usual.Top + 4);
        Assert.True(bigger.Bottom > usual.Bottom + 10, $"{usual} {bigger}");
        var upsideDown = Pink(Wearing(a => a with { Rotation = 180 }), "long");
        Assert.InRange(upsideDown.Bottom, usual.Top - 6, usual.Top + 2);
    }

    [Fact]
    public void A_character_built_from_shapes_has_one_too() =>
        Assert.False(Pink(CharacterDefinition.Create("A") with { Modules = CreaturePresets.Default }, "out").IsEmpty);

    [Fact]
    public void The_tongue_is_not_something_worn()
    {
        var drawing = ((FigureRenderer)CharacterRenderers.Default).Drawing(CharacterDefinition.Create("A"), ViewAngle.Front, Pose("out"));
        using var outline = drawing.OutlineOf(Tongue.Id);
        Assert.False(outline.IsEmpty);
        Assert.Null(drawing.StickerAt(new Point2D(outline.TightBounds.MidX, outline.TightBounds.MidY)));
    }

    [Fact]
    public void A_tongue_of_the_characters_own_replaces_it()
    {
        var own = Tongue.Sticker with { Sticker = Tongue.Sticker.Sticker with { Id = StickerId.New() } };
        var look = new CharacterLook([new WornSticker(own, StickerSlots.Tongue, 0)], new Dictionary<string, ColorValue>(), new Dictionary<string, Fabric>());
        Assert.Same(look, Tongue.On(look, Pose("out").Expression));
    }
}

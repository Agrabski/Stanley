using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.StickerLibrary;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>The built-in blush (#154): any character's cheeks go pink when the expression says so, with nothing worn.</summary>
public class BlushTests
{
    private static readonly CharacterPlacement Placement = new(new Point2D(300, 1320), 1200, false);

    private static PoseData Cheeks(string? variant, ViewAngle view = ViewAngle.Front) =>
        new(view, [], variant is null ? [] : new SortedDictionary<string, string> { [StickerSlots.Cheeks] = variant });

    /// <summary>How many pixels differ from the same character with a plain face.</summary>
    private static int Changed(CharacterDefinition character, string variant, ViewAngle view = ViewAngle.Front)
    {
        using var plain = Drawn(character, Cheeks(null, view));
        using var blushing = Drawn(character, Cheeks(variant, view));
        var changed = 0;
        for (var y = 0; y < plain.Height; y++)
        {
            for (var x = 0; x < plain.Width; x++)
            {
                var (was, now) = (plain.GetPixel(x, y), blushing.GetPixel(x, y));
                if (was == now)
                    continue;
                changed++;
                Assert.True(now.Green < was.Green || now.Blue < was.Blue, $"{x},{y} went {was} -> {now}, not redder");
            }
        }
        return changed;
    }

    private static SKBitmap Drawn(CharacterDefinition character, PoseData pose)
    {
        var bitmap = new SKBitmap(600, 1400);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        CharacterRenderers.Default.Draw(canvas, character, Placement, 3f, pose.ViewAngle, pose);
        return bitmap;
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.ThreeQuarter)]
    [InlineData(ViewAngle.Profile)]
    public void The_cheeks_go_red_and_redder_in_every_view(ViewAngle view)
    {
        var character = CharacterDefinition.Create("A");

        var blush = Changed(character, "blush", view);
        Assert.True(blush > 100, $"only {blush} pixels changed");
        Assert.True(Changed(character, "deepBlush", view) > blush);
        Assert.Equal(0, Changed(character, "neutral", view));
        Assert.Equal(0, Changed(character, "gone", view)); // a hand-edited file's unknown one is no blush
    }

    [Fact]
    public void A_character_built_from_shapes_blushes_wherever_its_face_is()
    {
        var creature = CharacterDefinition.Create("A") with { Modules = CreaturePresets.Default };
        Assert.True(Blush.Suits(creature));
        Assert.True(Changed(creature, "blush") > 100);

        // Without arms, which hang over the middle of a torso this narrow.
        var headless = creature with { Modules = CreaturePresets.Default with { Head = null, Arms = null } };
        Assert.True(Changed(headless, "blush") > 0); // its face is on its torso

        var faceless = creature with { Modules = CreaturePresets.Default with { Head = null, Torso = null } };
        Assert.False(Blush.Suits(faceless));
        Assert.Equal(0, Changed(faceless, "blush"));
    }

    [Fact]
    public void The_blush_is_not_something_worn()
    {
        var character = CharacterDefinition.Create("A");
        var drawing = ((FigureRenderer)CharacterRenderers.Default).Drawing(character, ViewAngle.Front, Cheeks("blush"));
        using var outline = drawing.OutlineOf(Blush.Id);
        Assert.False(outline.IsEmpty);

        // A click on it finds the skin, not a sticker no gallery has.
        Assert.Null(drawing.StickerAt(new Point2D(outline.TightBounds.Left + 0.01, outline.TightBounds.MidY)));
    }

    [Fact]
    public void Cheeks_of_the_characters_own_replace_it()
    {
        var own = Blush.Sticker with { Sticker = Blush.Sticker.Sticker with { Id = StickerId.New() } };
        var look = new CharacterLook([new WornSticker(own, StickerSlots.Cheeks, 0)], new Dictionary<string, ColorValue>(), new Dictionary<string, Fabric>());

        Assert.Same(look, Blush.On(look, Cheeks("blush").Expression));
    }
}

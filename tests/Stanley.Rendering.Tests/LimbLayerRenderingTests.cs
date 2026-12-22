using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>A character whose limbs are layers of their own (docs/limb-layers.md): things show between them and the body, and the joints don't.</summary>
public class LimbLayerRenderingTests
{
    private const int Size = 600;
    private static readonly SKColor Red = new(255, 0, 0);
    private static readonly CharacterPlacement Placement = new(new Point2D(50, 95), 80, false);

    private static PoseData Pose(ViewAngle view) => new(view, [], []);

    private static CharacterDefinition Shapes(CharacterDefinition character)
    {
        var block = new ModuleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 1, 1)).Anchors);
        return character with
        {
            Modules = new ModularBody(new ShapeModule(block, 0.25, 0.25), new ShapeModule(block, 0.3, 0.35), new LimbModule(LimbStyle.Tube, 0.3, 0.07), new LimbModule(LimbStyle.Tube, 0.3, 0.08))
        };
    }

    private static CharacterDefinition Character(bool fromShapes) => fromShapes ? Shapes(CharacterDefinition.Create("A")) : CharacterDefinition.Create("A");

    private static ShapeElement Box(Rect2D bounds) =>
        new(ElementId.New(), ElementLayer.Foreground, PanelShapes.Rectangle(bounds).Anchors, Closed: true, new ShapeStyle(null, ColorValue.FromHex("#ff0000"), 0));

    /// <summary>A panel stacked as <paramref name="order"/> says: "body", a <see cref="BodyPart"/>'s name, or "box". Null stacks it the usual way.</summary>
    private static SKBitmap Render(CharacterDefinition character, ViewAngle view, string[]? order, ShapeElement? box = null)
    {
        var instance = new CharacterInstance(character.Id, Placement, null, Pose(view), null, Id: CharacterInstanceId.FromValue("anna"));
        var panel = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 100, 100)), null, [instance], [], box is null ? [] : [box])
        {
            Stack = order?.Select(name => name switch
            {
                "body" => PanelStack.Token(instance)!,
                "box" => PanelStack.Token(box!),
                _ => PanelStack.Token(instance, Enum.Parse<BodyPart>(name))!
            }).ToList()
        };
        var bitmap = new SKBitmap(Size, Size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Scale(Size / 100f);
        PageRenderer.DrawPanels(canvas, [panel], new Dictionary<CharacterId, CharacterDefinition> { [character.Id] = character });
        return bitmap;
    }

    private static SKColor At(SKBitmap bitmap, Point2D figure)
    {
        var page = Placement.ToPage(figure);
        return bitmap.GetPixel((int)(page.X * Size / 100), (int)(page.Y * Size / 100));
    }

    private static bool IsInk(SKColor c) => c is { Red: < 90, Green: < 90, Blue: < 90 };

    [Theory]
    [InlineData(false, ViewAngle.Front, "RightArm")]
    [InlineData(false, ViewAngle.Profile, "RightArm")]
    [InlineData(true, ViewAngle.Front, "RightArm")]
    [InlineData(true, ViewAngle.Profile, "RightArm")]
    [InlineData(false, ViewAngle.Profile, "LeftArm", true)]
    [InlineData(true, ViewAngle.Profile, "LeftArm", true)]
    [InlineData(false, ViewAngle.ThreeQuarter, "RightArm")]
    [InlineData(true, ViewAngle.ThreeQuarter, "RightArm")]
    [InlineData(false, ViewAngle.ThreeQuarter, "LeftArm", true)]
    [InlineData(true, ViewAngle.ThreeQuarter, "LeftArm", true)]
    public void An_arm_lifted_with_nothing_in_between_looks_just_as_it_did(bool fromShapes, ViewAngle view, string arm, bool behind = false)
    {
        var character = Character(fromShapes);
        using var whole = Render(character, view, null);
        using var lifted = Render(character, view, behind ? [arm, "body"] : ["body", arm]);

        Assert.Equal(whole.Pixels, lifted.Pixels);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_box_lies_between_the_body_and_the_near_arm(bool fromShapes)
    {
        var character = Character(fromShapes);
        var figure = CharacterRig.Build(character, ViewAngle.Profile);
        var arm = figure.Regions.RightArm;
        var elbow = Placement.ToPage(arm.Lower.From);
        var box = Box(new Rect2D(elbow.X - 20, elbow.Y - 4, 40, 8));

        using var under = Render(character, ViewAngle.Profile, null, box);
        Assert.Equal(Red, At(under, arm.Lower.From)); // a drawing in front covers all of the character

        using var held = Render(character, ViewAngle.Profile, ["body", "box", "RightArm"], box);
        Assert.NotEqual(Red, At(held, arm.Lower.From)); // the arm is over it
        Assert.Equal(Red, held.GetPixel((int)((elbow.X - 12) * Size / 100), (int)(elbow.Y * Size / 100))); // the rest of her is under it
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.Profile)]
    public void The_shoulder_has_no_line_across_it_until_something_lies_there(ViewAngle view)
    {
        var character = Character(false);
        var shoulder = CharacterRig.Build(character, view).Regions.RightArm.Upper;
        // Round the top of the arm on the body's side, where its outline would be.
        var inner = new Point2D(shoulder.From.X + shoulder.FromRadius * (view == ViewAngle.Front ? 1 : 0), shoulder.From.Y - (view == ViewAngle.Front ? 0 : shoulder.FromRadius));
        bool InkNear(SKBitmap bitmap)
        {
            var page = Placement.ToPage(inner);
            var (cx, cy) = ((int)(page.X * Size / 100), (int)(page.Y * Size / 100));
            return Enumerable.Range(-2, 5).Any(dx => Enumerable.Range(-2, 5).Any(dy => IsInk(bitmap.GetPixel(cx + dx, cy + dy))));
        }

        using var joined = Render(character, view, ["body", "RightArm"]);
        Assert.False(InkNear(joined));

        // A box over the shoulder and under the arm: there the arm keeps its edge.
        var at = Placement.ToPage(shoulder.From);
        using var over = Render(character, view, ["body", "box", "RightArm"], Box(new Rect2D(at.X - 15, at.Y - 15, 30, 30)));
        Assert.True(InkNear(over));

        // A box between them that's nowhere near the shoulder changes nothing there.
        using var clear = Render(character, view, ["body", "box", "RightArm"], Box(new Rect2D(at.X - 15, at.Y + 25, 30, 5)));
        Assert.False(InkNear(clear));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Side_on_a_leg_comes_out_of_the_body_it_is_drawn_with(bool fromShapes)
    {
        var character = Character(fromShapes);
        var leg = CharacterRig.Build(character, ViewAngle.Profile).Regions.RightLeg;
        var shin = Placement.ToPage(leg.Lower.From);
        var box = Box(new Rect2D(shin.X - 20, shin.Y - 3, 40, 6));

        using var over = Render(character, ViewAngle.Profile, ["body", "box", "RightLeg"], box);
        Assert.NotEqual(Red, At(over, leg.Lower.From));
        using var under = Render(character, ViewAngle.Profile, ["RightLeg", "box", "body"], box);
        Assert.Equal(Red, under.GetPixel((int)((shin.X - 15) * Size / 100), (int)(shin.Y * Size / 100))); // the box covers the near leg, and only the far one is over it
        Assert.NotEqual(over.Pixels, under.Pixels);
    }

    [Fact]
    public void Clothes_and_what_a_hand_holds_go_with_the_limb()
    {
        static Sticker Worn(string slot, BodyRegion region, string color, PartDepth? depth) => new(StickerId.New(), slot, slot,
            [new StickerPart(slot, region, new PartCover(slot, 0, 1), Side: LimbSide.Right, Depth: depth)],
            new SortedDictionary<string, ColorValue> { [slot] = ColorValue.FromHex(color) }, []);
        var worn = new[] { Worn(StickerSlots.Top, BodyRegion.Arm, "#0000ff", null), Worn("accessory", BodyRegion.Hand, "#00ff00", PartDepth.Front) };
        var character = CharacterDefinition.Create("A") with
        {
            Wardrobe = new Wardrobe(worn.ToDictionary(s => s.Id, s => new StickerAsset(s, new Dictionary<string, ArtFile>())), new Dictionary<string, ArtFile>()),
            Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(worn.ToDictionary(s => s.Slot, s => (IReadOnlyList<StickerId>)[s.Id]))
        };
        var figure = CharacterRig.Build(character, ViewAngle.Profile);
        var hand = figure.Regions.RightHand.Center;
        var elbow = figure.Regions.RightArm.Lower.From;
        var page = Placement.ToPage(hand);
        var box = Box(new Rect2D(page.X - 20, page.Y - 40, 40, 60));

        using var over = Render(character, ViewAngle.Profile, ["body", "box", "RightArm"], box);
        Assert.Equal((new SKColor(0, 0, 255), new SKColor(0, 255, 0)), (At(over, elbow), At(over, hand)));

        using var under = Render(character, ViewAngle.Profile, ["RightArm", "box", "body"], box);
        Assert.NotEqual(new SKColor(0, 255, 0), At(under, hand)); // not left behind in front of everything
    }

    [Fact]
    public void Each_piece_is_hit_where_it_is_drawn_and_together_they_are_the_whole()
    {
        var character = Character(false);
        var division = new BodyPart?[] { null, BodyPart.RightArm };
        var hand = Placement.ToPage(CharacterRig.Build(character).Regions.RightHand.Center);
        using var arm = CharacterRenderers.Default.BuildSilhouette(character, Placement, piece: new FigurePiece(division, BodyPart.RightArm));
        using var rest = CharacterRenderers.Default.BuildSilhouette(character, Placement, piece: new FigurePiece(division, null));

        Assert.True(arm.Contains((float)hand.X, (float)hand.Y));
        Assert.False(rest.Contains((float)hand.X, (float)hand.Y));
        Assert.Equal(BodyPart.RightArm, CharacterRenderers.Default.PartAt(character, Placement, hand));
        Assert.Equal(BodyPart.Head, CharacterRenderers.Default.PartAt(character, Placement, Placement.ToPage(CharacterRig.Build(character).Regions.Head.Center)));
    }

    [Fact]
    public void A_held_box_exports_to_pdf()
    {
        var character = Character(false);
        var instance = new CharacterInstance(character.Id, Placement, null, Pose(ViewAngle.Profile), null, Id: CharacterInstanceId.New());
        var at = Placement.ToPage(CharacterRig.Build(character, ViewAngle.Profile).Regions.RightArm.Upper.From);
        var box = Box(new Rect2D(at.X - 15, at.Y - 15, 30, 30));
        var panel = new Panel(PanelId.New(), PanelShapes.Rectangle(new Rect2D(0, 0, 100, 100)), null, [instance], [], [box])
        {
            Stack = [PanelStack.Token(instance)!, PanelStack.Token(box), PanelStack.Token(instance, BodyPart.RightArm)!]
        };
        using var stream = new MemoryStream();

        PageRenderer.ExportPdf(stream, new Rect2D(0, 0, 100, 100), [panel], characters: new Dictionary<CharacterId, CharacterDefinition> { [character.Id] = character });

        Assert.True(stream.Length > 1000);
        if (Environment.GetEnvironmentVariable("STANLEY_UI_SNAPSHOTS") is { Length: > 0 } dir)
            File.WriteAllBytes(Path.Combine(dir, "limb-layers.pdf"), stream.ToArray());
    }
}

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

/// <summary>What a character wears, partly turned (<see cref="ViewAngle.ThreeQuarter"/>): the front's art, turned with the body.</summary>
public class TurnedCharacterTests
{
    private static readonly CharacterPlacement Placement = new(default, 1000, false);

    private static CharacterDefinition Wearing(params StickerAsset[] stickers) => CharacterDefinition.Create("A") with
    {
        Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(stickers.GroupBy(s => s.Sticker.Slot).ToDictionary(g => g.Key, IReadOnlyList<StickerId> (g) => g.Select(s => s.Id).ToList())),
        Wardrobe = stickers.Aggregate(Wardrobe.Empty, (w, s) => w.With(s))
    };

    private static StickerAsset Item(string key) => Library.Find(key)!.Preview;

    private static SKRect Outline(CharacterDefinition character, StickerAsset sticker, ViewAngle view, bool mirrored = false)
    {
        using var path = CharacterRenderers.Default.BuildStickerOutline(character, Placement with { Mirrored = mirrored }, sticker.Id, view);
        return path.TightBounds;
    }

    private static StickerAsset Drawn(string slot, string shape, string view = "front") => StickerImport.FromFile(slot, "mine",
        ArtFile.Svg($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-100 -1000 200 200" data-stanley-view="{view}" data-stanley-slot="{slot}"><g id="{slot}" fill="#ff0000">{shape}</g></svg>"""), ViewAngle.Front).Asset!;

    [Fact]
    public void Clothes_hair_faces_and_creatures_are_drawn_from_the_front_and_the_side_as_it_was_before_there_was_a_turned_view()
    {
        // A bit of everything, and all their outlines' edges added up (figure 1000 units tall): one that moves shows.
        string[] items =
        [
            "eyes/round", "brows/medium", "mouth/simple", "nose/button", "hairTop/smooth", "hairFringe/side-swept", "hairSides/long", "hairBack/bob",
            "hairExtras/ponytail", "headwear/cap", "ears/cat", "tail/fox", "top/hoodie", "outer/coat", "bottom/skirt", "bottom/jeans", "shoes/boots", "accessory/scarf"
        ];
        static double Edges(SKRect b) => b.Left + 2.0 * b.Top + 3.0 * b.Right + 5.0 * b.Bottom;
        double Sum(ViewAngle view)
        {
            using var creature = CharacterRenderers.Default.BuildSilhouette(CharacterDefinition.Create("A") with { Modules = CreaturePresets.Default }, Placement, view);
            return Edges(creature.TightBounds) + items.Select(Item).Sum(item => Edges(Outline(Wearing(item), item, view)));
        }

        Assert.Equal(-86844.875, Sum(ViewAngle.Front), 0.5);
        Assert.Equal(-88973.704, Sum(ViewAngle.Profile), 0.5);
    }

    [Fact]
    public void Both_eyes_show_on_the_head_moved_the_way_it_turns_the_far_one_narrower()
    {
        var near = Drawn(StickerSlots.Eyes, """<circle cx="-21" cy="-930" r="9"/>""");
        var far = Drawn(StickerSlots.Eyes, """<circle cx="21" cy="-930" r="9"/>""");
        var head = CharacterRig.Build(CharacterDefinition.Create("A"), ViewAngle.ThreeQuarter).Regions.Head;

        var (n, f) = (Outline(Wearing(near), near, ViewAngle.ThreeQuarter), Outline(Wearing(far), far, ViewAngle.ThreeQuarter));
        var (n0, f0) = (Outline(Wearing(near), near, ViewAngle.Front), Outline(Wearing(far), far, ViewAngle.Front));

        Assert.True(n.Right < f.Left, "two eyes");
        Assert.True(f.Right < (head.Center.X + head.RadiusX) * 1000, "on the face");
        Assert.True(n.MidX > n0.MidX + 5 && f.MidX > f0.MidX, "both towards the way it faces");
        Assert.True(f.Width < n.Width * 0.9 && n.Width < n0.Width * 1.2);
        Assert.Equal(n0.MidY, n.MidY, 1f);
        // Flipped it's the same, facing the other way.
        Assert.Equal(-n.MidX, Outline(Wearing(near), near, ViewAngle.ThreeQuarter, mirrored: true).MidX, 0.5f);
    }

    [Fact]
    public void Every_piece_of_clothing_and_hair_fits_with_no_art_of_its_own_for_the_turned_view()
    {
        foreach (var item in Library.All)
        {
            var asset = item.Preview;
            var character = Wearing(asset);
            var (front, turned) = (Outline(character, asset, ViewAngle.Front), Outline(character, asset, ViewAngle.ThreeQuarter));
            Assert.False(turned.IsEmpty != front.IsEmpty, $"{item.Key} isn't drawn");
            Assert.True(turned.Width < front.Width * 1.3 + 15 && turned.Width > front.Width * 0.5, $"{item.Key}: {front} -> {turned}");
            Assert.True(Math.Abs(turned.Top - front.Top) < 40 && Math.Abs(turned.Bottom - front.Bottom) < 60, $"{item.Key}: {front} -> {turned}");
        }
    }

    [Fact]
    public void Art_drawn_for_the_turned_view_is_used_there_as_drawn()
    {
        const string spot = """<circle cx="30" cy="-900" r="8"/>""";
        var front = Drawn(StickerSlots.Eyes, """<circle cx="0" cy="-900" r="8"/>""");
        var both = StickerImport.WithArt(front, ViewAngle.ThreeQuarter,
            $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-100 -1000 200 200" data-stanley-view="three-quarter"><g id="eyes" fill="#ff0000">{spot}</g></svg>""", null).Asset!;
        Assert.Equal(ViewAngle.Front, front.ViewToDraw("neutral", ViewAngle.ThreeQuarter));
        Assert.Equal(ViewAngle.ThreeQuarter, both.ViewToDraw(both.Sticker.Variants.FirstOrDefault() ?? "neutral", ViewAngle.ThreeQuarter));

        var drawn = Outline(Wearing(both), both, ViewAngle.ThreeQuarter);

        Assert.Equal(16, drawn.Width, 1f); // not squeezed: it was drawn turned already
        Assert.Equal(30, drawn.MidX - Outline(Wearing(front), front, ViewAngle.Front).MidX, 12f);
        Assert.Equal(Outline(Wearing(front), front, ViewAngle.Front), Outline(Wearing(both), both, ViewAngle.Front));
    }

    [Theory]
    [InlineData("tail/fox")]
    [InlineData("hairExtras/ponytail")]
    [InlineData("hair/ponytail")]
    public void What_hangs_behind_and_to_one_side_trails(string key)
    {
        // What hangs is what's lowest: an old ponytail is one sticker with the hair on the head.
        var whole = Item(key);
        var item = whole with { Sticker = whole.Sticker with { Parts = whole.Sticker.Parts.Where(p => p.Depth == PartDepth.Back || whole.Sticker.Slot != StickerSlots.Hair).ToList() } };
        var outline = Outline(Wearing(item), item, ViewAngle.ThreeQuarter);

        Assert.True(outline.MidX < 0, $"{key} is behind it: {outline}");
        Assert.True(Outline(Wearing(item), item, ViewAngle.ThreeQuarter, mirrored: true).MidX > 0);
    }

    private static SKRect Cap(StickerAsset cap, string style, HeadView? head = null)
    {
        var character = Wearing(cap) with { StickerVariants = new SortedDictionary<StickerId, string> { [cap.Id] = style } };
        using var path = CharacterRenderers.Default.BuildStickerOutline(character, Placement, cap.Id, ViewAngle.ThreeQuarter, new PoseData(ViewAngle.ThreeQuarter, [], [], HeadView: head));
        return path.TightBounds;
    }

    [Theory]
    [InlineData("forward", 1)]
    [InlineData("left", 1)]
    [InlineData("backward", -1)]
    [InlineData("right", -1)]
    public void A_caps_brim_sticks_out_on_the_side_it_points_to(string style, int side)
    {
        var cap = Item("headwear/cap");
        var head = CharacterRig.Build(CharacterDefinition.Create("A"), ViewAngle.ThreeQuarter).Regions.Head;
        double Ahead(SKRect b) => b.Right - (head.Center.X + head.RadiusX) * 1000;
        double Behind(SKRect b) => (head.Center.X - head.RadiusX) * 1000 - b.Left;

        var turned = Cap(cap, style);
        Assert.True((side > 0 ? Ahead(turned) : Behind(turned)) > 35, $"{style}: {turned}");
        Assert.True((side > 0 ? Behind(turned) : Ahead(turned)) < 15, $"{style}: {turned}");

        // Looking back, a brim ahead or behind goes round with the head, while the character's right is still its right.
        var back = Cap(cap, style, new HeadView(ViewAngle.ThreeQuarter, true));
        var turnsRound = style is "forward" or "backward";
        Assert.True((side > 0 != turnsRound ? Ahead(back) : Behind(back)) > 35, $"{style} looking back: {back}");
    }

    [Fact]
    public void A_cap_put_on_before_it_had_turned_art_gets_it_unless_it_has_been_redrawn()
    {
        var cap = Item("headwear/cap");
        var old = cap with { Files = cap.Files.Where(f => !f.Key.Contains("three-quarter")).ToDictionary(f => f.Key, f => f.Value) };
        Assert.True(old.Files.Count < cap.Files.Count);
        Assert.Equal(Cap(cap, "forward"), Cap(old, "forward"));

        var own = old with { Sticker = old.Sticker with { Source = null } };
        var redrawn = old with { Files = old.Files.ToDictionary(f => f.Key, f => f.Key.EndsWith("front.svg") ? ArtFile.Svg(f.Value.Text!.Replace("M-76,-967", "M-75,-967")) : f.Value) };
        Assert.True(Cap(own, "forward").Right < Cap(cap, "forward").Right - 10, "its own front, slid across");
        Assert.True(Cap(redrawn, "forward").Right < Cap(cap, "forward").Right - 10, "its own front, slid across");
    }

    [Fact]
    public void Clicking_finds_the_near_arm_over_the_body_and_the_far_one_only_beside_it()
    {
        var character = CharacterDefinition.Create("A");
        var regions = CharacterRig.Build(character, ViewAngle.ThreeQuarter).Regions;
        BodyPart? At(Point2D figure) => CharacterRenderers.Default.PartAt(character, Placement, new Point2D(figure.X * 1000, figure.Y * 1000), ViewAngle.ThreeQuarter);

        Assert.Equal(BodyPart.RightArm, At(regions.RightHand.Center));
        Assert.Equal(BodyPart.RightArm, At(regions.RightArm.Upper.From)); // over the shoulder
        Assert.Equal(BodyPart.LeftArm, At(new Point2D(regions.LeftHand.Center.X + regions.LeftHand.RadiusX * 0.6, regions.LeftHand.Center.Y)));
        Assert.Null(At(regions.LeftArm.Upper.From)); // behind the shoulder: the body
    }

    private static readonly PoseData HandOnHip = new(ViewAngle.ThreeQuarter, [new(HumanoidBone.LeftUpperArm, -40), new(HumanoidBone.LeftLowerArm, 95)], []);

    [Theory]
    [InlineData(null)]
    [InlineData("top/t-shirt")]
    [InlineData("outer/zip-jacket")]
    public void With_its_hand_on_the_hip_the_far_arm_comes_out_from_behind_the_shoulder(string? worn)
    {
        var character = worn is null ? CharacterDefinition.Create("A") : Wearing(Item(worn));
        var figure = CharacterRig.Build(character, ViewAngle.ThreeQuarter, HandOnHip);
        Assert.False(figure.IsFarArmBehind);
        Assert.True(figure.IsFarShoulderBehind);
        BodyPart? At(Point2D p) => CharacterRenderers.Default.PartAt(character, Placement, new Point2D(p.X * 1000, p.Y * 1000), ViewAngle.ThreeQuarter, HandOnHip);

        var (upper, hand) = (figure.Regions.LeftArm.Upper, figure.Regions.LeftHand.Center);
        Assert.Null(At(new Point2D(upper.From.X - upper.FromRadius * 0.5, upper.From.Y))); // the chest, not the shoulder on it
        Assert.Equal(BodyPart.LeftArm, At(upper.To)); // the elbow, out to the side
        Assert.Equal(BodyPart.LeftArm, At(hand)); // and the hand, over the body
        // Put in front by hand, the whole arm is.
        var shoulder = new Point2D((upper.From.X - upper.FromRadius * 0.5) * 1000, upper.From.Y * 1000);
        Assert.Equal(BodyPart.LeftArm, CharacterRenderers.Default.PartAt(character, Placement, shoulder, ViewAngle.ThreeQuarter, HandOnHip, division: [null, BodyPart.LeftArm]));
    }

    [Fact]
    public void An_arm_brought_right_round_in_front_keeps_its_shoulder_there()
    {
        // The elbow over the body too.
        var torso = CharacterRig.Build(CharacterDefinition.Create("A"), ViewAngle.ThreeQuarter).Torso;
        Assert.False(FigureTurn.FarShoulderBehind(torso, new Point2D(torso.Average(p => p.X), torso.Average(p => p.Y))));
        Assert.True(FigureTurn.FarShoulderBehind(torso, new Point2D(torso.Max(p => p.X) + 0.05, torso.Average(p => p.Y))));
        // Nor is anything left out from the front, whatever the arm does.
        Assert.False(CharacterRig.Build(CharacterDefinition.Create("A"), ViewAngle.Front, HandOnHip with { ViewAngle = ViewAngle.Front }).IsFarShoulderBehind);
    }
}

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

/// <summary>A head seen from another side than its body: what's worn on it goes by the head's view, everything else by the body's (docs/turned-view.md §7).</summary>
public class HeadViewRenderingTests
{
    private static readonly CharacterPlacement Placement = new(default, 1000, false);

    private static readonly ViewAngle[] Views = [ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile];

    private static CharacterDefinition Wearing(params StickerAsset[] stickers) => CharacterDefinition.Create("A") with
    {
        Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(stickers.GroupBy(s => s.Sticker.Slot).ToDictionary(g => g.Key, IReadOnlyList<StickerId> (g) => g.Select(s => s.Id).ToList())),
        Wardrobe = stickers.Aggregate(Wardrobe.Empty, (w, s) => w.With(s))
    };

    private static StickerAsset Item(string key) => Library.Find(key)!.Preview;

    private static CharacterDefinition Dressed() => Wearing(new[]
    {
        "eyes/round", "brows/medium", "mouth/simple", "nose/button", "hairTop/smooth", "hairFringe/side-swept", "hairSides/long", "hairBack/bob",
        "hairExtras/ponytail", "headwear/cap", "ears/cat", "tail/fox", "top/hoodie", "bottom/jeans", "shoes/boots", "accessory/scarf"
    }.Select(Item).ToArray());

    private static PoseData Pose(ViewAngle body, HeadView? head) => new(body, [], [], HeadView: head);

    private static SKRect Outline(CharacterDefinition character, StickerAsset sticker, ViewAngle body, HeadView? head, bool mirrored = false)
    {
        using var path = CharacterRenderers.Default.BuildStickerOutline(character, Placement with { Mirrored = mirrored }, sticker.Id, body, Pose(body, head));
        return path.TightBounds;
    }

    private static byte[] Pixels(CharacterDefinition character, PoseData pose)
    {
        using var bitmap = new SKBitmap(260, 320);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        CharacterRenderers.Default.Draw(canvas, character, new CharacterPlacement(new Point2D(130, 300), 280, false), 1, pose.ViewAngle, pose);
        return bitmap.Bytes;
    }

    private static StickerAsset Eye(double x) => StickerImport.FromFile(StickerSlots.Eyes, "mine",
        ArtFile.Svg($"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="-100 -1000 200 200" data-stanley-view="front" data-stanley-slot="eyes"><g id="eyes" fill="#ff0000"><circle cx="{x}" cy="-930" r="9"/></g></svg>"""), ViewAngle.Front).Asset!;

    [Fact]
    public void A_head_looking_where_the_body_does_draws_exactly_what_no_head_view_draws()
    {
        foreach (var character in new[] { Dressed(), Dressed() with { Modules = CreaturePresets.Default } })
        foreach (var view in Views)
            Assert.True(Pixels(character, Pose(view, null)).SequenceEqual(Pixels(character, Pose(view, new HeadView(view)))), $"{view}");
    }

    [Fact]
    public void Everything_on_the_head_is_drawn_from_the_heads_side_and_everything_else_from_the_bodys()
    {
        foreach (var asset in new[] { "eyes/round", "mouth/simple", "hairSides/long", "headwear/cap", "ears/cat", "tail/fox", "top/hoodie", "bottom/jeans", "shoes/boots", "accessory/scarf" }.Select(Item))
        {
            var character = Wearing(asset);
            var onHead = StickerSlots.Get(asset.Sticker.Slot).Region == BodyRegion.Head;
            foreach (var body in Views)
            foreach (var head in Views)
            {
                var drawn = Outline(character, asset, body, new HeadView(head));
                var alone = Outline(character, asset, onHead ? head : body, null);
                // The head stands a little differently on a neck seen from another side, so compare its size, not its place.
                Assert.True(Math.Abs(alone.Width - drawn.Width) < 2 && Math.Abs(alone.Height - drawn.Height) < 2, $"{asset.Sticker.Slot}: {head} on {body} is {drawn}, seen so all over {alone}");
                if (!onHead)
                    Assert.Equal(alone, drawn);
            }
        }
    }

    [Theory]
    [InlineData(ViewAngle.ThreeQuarter)]
    [InlineData(ViewAngle.Profile)]
    public void Looking_back_the_face_is_on_the_other_side_of_the_head_and_flipping_the_character_takes_it_along(ViewAngle head)
    {
        var mouth = Item("mouth/simple");
        var character = Wearing(mouth);
        foreach (var body in Views)
        {
            var centre = CharacterRig.Build(character, body, Pose(body, new HeadView(head))).Regions.Head.Center.X * 1000;
            var (ahead, back) = (Outline(character, mouth, body, new HeadView(head)), Outline(character, mouth, body, new HeadView(head, true)));
            Assert.True(ahead.MidX > centre + 2 && back.MidX < centre - 2, $"{body}: {ahead.MidX} {back.MidX} round {centre}");
            Assert.Equal(-back.MidX, Outline(character, mouth, body, new HeadView(head, true), mirrored: true).MidX, 0.5f);
        }
    }

    [Fact]
    public void A_partly_turned_head_keeps_each_eye_on_its_own_side_whichever_way_it_looks()
    {
        var (left, right) = (Eye(-21), Eye(21));
        foreach (var flipped in new bool?[] { null, true })
        {
            var head = new HeadView(ViewAngle.ThreeQuarter, flipped);
            var (l, r) = (Outline(Wearing(left), left, ViewAngle.Profile, head), Outline(Wearing(right), right, ViewAngle.Profile, head));
            Assert.True(l.Right < r.Left);
            Assert.True(flipped == true ? l.Width < r.Width * 0.95 : r.Width < l.Width * 0.95, "the far one is the narrower");
        }
    }

    [Theory]
    [InlineData(ViewAngle.Front, null)]
    [InlineData(ViewAngle.ThreeQuarter, null)]
    [InlineData(ViewAngle.ThreeQuarter, true)]
    public void A_hood_up_lies_on_the_shoulders_of_a_body_side_on_whichever_way_the_head_looks(ViewAngle head, bool? flipped)
    {
        var hood = Item("headwear/hood");
        foreach (var preset in new[] { BodyPreset.Adult, BodyPreset.Child, BodyPreset.Strong })
        {
            var character = Wearing(hood) with { Body = BodyPresets.Shape(preset) };
            var view = new HeadView(head, flipped);
            var torso = CharacterRig.Build(character, ViewAngle.Profile, Pose(ViewAngle.Profile, view)).Regions.Torso;
            using var path = CharacterRenderers.Default.BuildStickerOutline(character, Placement, hood.Id, ViewAngle.Profile, Pose(ViewAngle.Profile, view));
            var hem = path.TightBounds.Bottom - 3; // where its corners are
            var across = Enumerable.Range(-300, 600).Where(x => path.Contains(x, hem)).ToList();
            var (back, chest) = torso.RowAt(hem / 1000);
            Assert.True(across.Count > 0 && across[0] > back * 1000 - 12 && across[^1] < chest * 1000 + 12, $"{preset}: {across[0]}..{across[^1]} on {back * 1000:F0}..{chest * 1000:F0}");
            // Round the face it's what it is on any body.
            Assert.Equal(Outline(character, hood, head, flipped is null ? null : view).Top, path.TightBounds.Top, 1f);
        }
    }

    [Fact]
    public void Clicking_the_silhouette_the_extent_and_a_lifted_head_all_go_by_the_head_as_drawn()
    {
        var cap = Item("headwear/cap");
        var character = Wearing(cap);
        var back = Pose(ViewAngle.Profile, new HeadView(ViewAngle.Profile, true));
        var brim = Outline(character, cap, ViewAngle.Profile, back.HeadView);
        var tip = new Point2D(brim.Left + 4, 0);
        using var path = CharacterRenderers.Default.BuildStickerOutline(character, Placement, cap.Id, ViewAngle.Profile, back);
        var y = Enumerable.Range((int)brim.Top, (int)brim.Height).First(v => path.Contains((float)tip.X, v) && path.Contains((float)tip.X, v + 2)) + 1;
        var at = new Point2D(tip.X, y);

        Assert.Equal(cap.Id, CharacterRenderers.Default.StickerAt(character, Placement, at, ViewAngle.Profile, back));
        Assert.Null(CharacterRenderers.Default.StickerAt(character, Placement, at, ViewAngle.Profile, Pose(ViewAngle.Profile, null)));
        Assert.True(CharacterRenderers.Default.Extent(character, ViewAngle.Profile, back).Left * 1000 <= brim.Left + 1);
        var division = new BodyPart?[] { null, BodyPart.Head };
        Assert.Equal(BodyPart.Head, CharacterRenderers.Default.PartAt(character, Placement, at, ViewAngle.Profile, back, division: division));
        using var silhouette = CharacterRenderers.Default.BuildSilhouette(character, Placement, ViewAngle.Profile, back);
        using var ahead = CharacterRenderers.Default.BuildSilhouette(character, Placement, ViewAngle.Profile, Pose(ViewAngle.Profile, null));
        Assert.NotEqual(ahead.TightBounds, silhouette.TightBounds);
    }
}

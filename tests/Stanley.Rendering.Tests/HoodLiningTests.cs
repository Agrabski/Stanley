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

/// <summary>The inside of a hood that's up: what shows beside and under the chin is the hood, never what's behind the character (docs/turned-view.md §3).</summary>
public class HoodLiningTests
{
    private static readonly SKColor Page = new(255, 0, 255);

    private static CharacterDefinition Wearing(string style, params string[] keys)
    {
        var assets = keys.Select(k => Library.Find(k)!.Preview).ToList();
        return CharacterDefinition.Create("A") with
        {
            Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(assets.GroupBy(a => a.Sticker.Slot).ToDictionary(g => g.Key, IReadOnlyList<StickerId> (g) => g.Select(a => a.Id).ToList())),
            Wardrobe = assets.Aggregate(Wardrobe.Empty, (w, a) => w.With(a)),
            StickerVariants = new SortedDictionary<StickerId, string> { [assets[0].Id] = style }
        };
    }

    private static PoseData Pose(ViewAngle body, HeadView? head, double tilt = 0) => new(body, tilt == 0 ? [] : [new BoneRotation(HumanoidBone.Head, tilt)], [], HeadView: head);

    /// <summary>The pixels of the page, round the head, that the page outside the character doesn't reach.</summary>
    private static int Enclosed(CharacterDefinition character, PoseData pose, bool mirrored)
    {
        const int size = 160;
        var head = CharacterRig.Build(character, pose.ViewAngle, pose).Regions.Head;
        var scale = 36 / head.RadiusY; // the head's half height, in pixels
        var placement = new CharacterPlacement(new Point2D(size / 2, 70 - head.Center.Y * scale), scale, mirrored);
        using var bitmap = new SKBitmap(size, size);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(Page);
            CharacterRenderers.Default.Draw(canvas, character, placement, 1.5f, pose.ViewAngle, pose);
        }
        var open = new bool[size, size];
        var next = new Stack<(int X, int Y)>();
        void Reach(int x, int y)
        {
            if (x < 0 || y < 0 || x >= size || y >= size || open[x, y] || bitmap.GetPixel(x, y) != Page)
                return;
            open[x, y] = true;
            next.Push((x, y));
        }
        for (var i = 0; i < size; i++)
        {
            Reach(i, 0);
            Reach(i, size - 1);
            Reach(0, i);
            Reach(size - 1, i);
        }
        while (next.TryPop(out var at))
        {
            Reach(at.X + 1, at.Y);
            Reach(at.X - 1, at.Y);
            Reach(at.X, at.Y + 1);
            Reach(at.X, at.Y - 1);
        }
        var (middle, reach) = (placement.ToPage(head.Center), 1.2 * Math.Max(head.RadiusX, head.RadiusY) * scale); // the opening, and no further
        var enclosed = 0;
        for (var x = 0; x < size; x++)
        for (var y = 0; y < size; y++)
        {
            if (!open[x, y] && bitmap.GetPixel(x, y) == Page && Math.Pow(x - middle.X, 2) + Math.Pow(y - middle.Y, 2) < reach * reach)
                enclosed++;
        }
        return enclosed;
    }

    [Fact]
    public void Nothing_behind_the_character_shows_through_a_raised_hood()
    {
        var bodies = BodyPresets.All.Select(p => (Name: p.ToString(), Dress: (Func<CharacterDefinition, CharacterDefinition>)(c => c with { Body = BodyPresets.Shape(p) })))
            .Concat(CreaturePresets.All.Take(3).Select(p => (p.Name, (Func<CharacterDefinition, CharacterDefinition>)(c => c with { Modules = p.Body }))));
        HeadView?[] heads = [null, new(ViewAngle.Front), new(ViewAngle.ThreeQuarter), new(ViewAngle.ThreeQuarter, true)];
        var n = 0;
        foreach (var (name, dress) in bodies)
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile })
        foreach (var head in heads)
        {
            // Hair, tilt and facing take turns, so the sweep stays quick.
            var character = dress(n % 2 == 0 ? Wearing("up", "headwear/hood", "top/hoodie") : Wearing("up", "headwear/hood", "top/hoodie", "hairTop/smooth", "hairSides/short"));
            var (tilt, mirrored) = ((n % 3 - 1) * 18.0, n % 5 < 2);
            n++;
            Assert.True(Enclosed(character, Pose(view, head, tilt), mirrored) == 0, $"{name} {view} {head} {tilt} {mirrored}");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_inside_is_the_hoods_cloth_in_shadow(bool patterned)
    {
        var character = Wearing("up", "headwear/hood") with { Body = BodyPresets.Shape(BodyPreset.Chibi) };
        character = character with { ColorSlots = new SortedDictionary<string, ColorValue>(character.ColorSlots) { ["top"] = ColorValue.FromHex("#c84040") } };
        if (patterned) // stripes of the same colour, to know what to expect wherever they fall
            character = character with { Fabrics = new SortedDictionary<string, Fabric> { ["top"] = new(new PatternFill(PatternKind.Stripes, [ColorValue.FromHex("#c84040")])) } };
        var figure = CharacterRig.Build(character, ViewAngle.ThreeQuarter);
        using var bitmap = new SKBitmap(400, 400);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(Page);
        var head = figure.Regions.Head;
        var placement = new CharacterPlacement(new Point2D(200, 200 - head.Center.Y * 1000), 1000, false);
        CharacterRenderers.Default.Draw(canvas, character, placement, 2, ViewAngle.ThreeQuarter, Pose(ViewAngle.ThreeQuarter, null));

        // Beside the chin, on the side it looks to.
        var at = placement.ToPage(new Point2D(head.Center.X + head.RadiusX * 0.72, head.Center.Y + head.RadiusY * 0.85));
        var inside = bitmap.GetPixel((int)at.X, (int)at.Y);
        Assert.True(inside.Red is > 140 and < 160 && inside.Green is > 40 and < 56 && inside.Green == inside.Blue, $"{inside}");
    }

    [Fact]
    public void Only_an_opening_round_the_face_has_an_inside_and_it_is_no_part_of_the_hoods_outline()
    {
        IReadOnlyList<FigureItem> Items(CharacterDefinition c, ViewAngle view) => ((FigureRenderer)CharacterRenderers.Default).Drawing(c, view, Pose(view, null)).Items;
        var up = Wearing("up", "headwear/hood");
        Assert.True(Items(up, ViewAngle.Front)[0].IsLining); // behind everything

        Assert.DoesNotContain(Items(up, ViewAngle.Profile), i => i.IsLining);
        Assert.DoesNotContain(Items(Wearing("down", "headwear/hood"), ViewAngle.Front), i => i.IsLining);
        foreach (var style in new[] { "forward", "backward", "left", "right" })
            Assert.DoesNotContain(Items(Wearing(style, "headwear/cap"), ViewAngle.Front), i => i.IsLining);

        using var outline = CharacterRenderers.Default.BuildStickerOutline(up, new CharacterPlacement(default, 1, false), Library.Find("headwear/hood")!.Preview.Id);
        var face = CharacterRig.Build(up, ViewAngle.Front).Regions.Head.Center;
        Assert.False(outline.Contains((float)face.X, (float)face.Y));
    }
}

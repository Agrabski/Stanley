using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.StickerLibrary;
using SkiaSharp;
using Xunit;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Rendering.Tests;

/// <summary>Combining outlines (<see cref="FigureGeometry"/>): what Skia's path ops get wrong never reaches the page.</summary>
public class ShapeCombiningTests
{
    [Fact]
    public void A_stick_leg_cut_by_the_band_at_its_knee_stays_a_piece_of_the_leg()
    {
        // The near shin of a walking stick figure in jeans: Skia's own intersection hands back the whole band.
        using var shin = SKPath.ParseSvgPathData("M-0.04281136 -0.20272022Q-0.039271548 -0.21053457 -0.030692834 -0.21053457Q-0.017388929 -0.21053457 -0.017388929 -0.19723067Q-0.017388929 -0.1943579 -0.018574309 -0.19174111L-0.10109861 -0.0095637953L-0.10109982 -0.0095611364Q-0.10463963 -0.0017467886 -0.11321834 -0.0017467886Q-0.12652224 -0.0017467886 -0.12652224 -0.015050694Q-0.12652224 -0.017923454 -0.12533687 -0.020540249L-0.04281136 -0.20272022Z");
        using var band = SKPath.ParseSvgPathData("M13.20458 -5.1799536L8.99578 4.1112247L-9.2222166 -4.1413264L-5.0134158 -13.432504L13.20458 -5.1799536Z");

        using var kept = FigureGeometry.Combine(shin, band, SKPathOp.Intersect);
        using var left = FigureGeometry.Combine(shin, band, SKPathOp.Difference);

        var whole = shin.TightBounds;
        whole.Inflate(0.001f, 0.001f);
        Assert.True(whole.Contains(kept.TightBounds) && whole.Contains(left.TightBounds), $"{kept.TightBounds}, {left.TightBounds}");
        for (var i = 1; i < 10; i++)
        {
            // Down the middle of the shin: each point is in one piece or the other, whichever side of the band it's on.
            var (x, y) = (-0.0307f - 0.0825f * i / 10, -0.1972f + 0.1822f * i / 10);
            Assert.Equal(band.Contains(x, y), kept.Contains(x, y));
            Assert.Equal(!band.Contains(x, y), left.Contains(x, y));
        }
    }

    [Fact]
    public void Shapes_worked_out_as_regions_with_nothing_in_common_give_an_empty_outline()
    {
        // Their boxes overlap, they don't.
        using var corner = SKPath.ParseSvgPathData("M0 0L1 0L0 1Z");
        using var opposite = SKPath.ParseSvgPathData("M1 1L1 0.2L0.2 1Z");

        using var both = FigureGeometry.RegionIntersect(corner, opposite);

        Assert.True(both.IsEmpty);
    }

    [Theory]
    [InlineData("Stick figure")]
    [InlineData("Hero")]
    public void Clothes_on_a_shape_built_body_never_spill_off_it_in_any_pose_or_view(string body)
    {
        var character = CharacterDefinition.Create("A") with { Modules = CreaturePresets.Get(body)!.Body };
        foreach (var key in new[] { "top/hoodie", "bottom/jeans", "shoes/boots", "accessory/socks" })
        {
            var item = Library.Find(key)!.Preview;
            var dressed = character with
            {
                Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>> { [item.Sticker.Slot] = [item.Id] },
                Wardrobe = Wardrobe.Empty.With(item)
            };
            foreach (var view in new[] { ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile })
            {
                foreach (var preset in PosePresets.All)
                {
                    var placed = new CharacterInstance(dressed.Id, new CharacterPlacement(default, 1, false), null, new PoseData(view, [], []), null);
                    var pose = PosePresets.Apply(dressed, placed, preset, view).Pose;
                    var figure = CharacterRig.Extent(dressed, view, pose);

                    foreach (var drawn in new FigureRenderer().Drawing(dressed, view, pose).Items)
                    {
                        var box = drawn.Area.TightBounds;
                        var what = $"{key} on {body}, {preset.Name}, {view}: {box}";
                        Assert.False(drawn.Area.FillType is SKPathFillType.InverseWinding or SKPathFillType.InverseEvenOdd, what);
                        Assert.True(box.IsEmpty || (box.Left > figure.Left - 0.15 && box.Right < figure.Right + 0.15 && box.Top > figure.Top - 0.15 && box.Bottom < figure.Bottom + 0.15), what);
                    }
                }
            }
        }
    }
}

using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Xunit;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Rendering.Tests;

/// <summary>Where a sleeve meets its shirt: either no line at all or a whole one, never the sliver of one the seam's edge leaves when it runs along the line (docs/sticker-system.md §18).</summary>
public class SleeveSeamTests
{
    private const float Size = 900;

    private static CharacterDefinition Wearing(string key, BodyPreset body)
    {
        var asset = Library.Find(key)!.Preview;
        return CharacterDefinition.Create("A") with
        {
            Body = BodyPresets.Shape(body),
            Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>> { [asset.Sticker.Slot] = [asset.Id] },
            Wardrobe = Wardrobe.Empty.With(asset)
        };
    }

    private static CharacterPlacement Standing(CharacterDefinition character) => new(new Point2D(Size / 2, Size - 50), 800 / character.Body.Height, false);

    private static SKBitmap Render(CharacterDefinition character, CharacterPlacement placement, float stroke)
    {
        var bitmap = new SKBitmap((int)Size, (int)Size);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        CharacterRenderers.Default.Draw(canvas, character, placement, stroke);
        return bitmap;
    }

    /// <summary>How many pixels of ink there are across the line at <paramref name="at"/> (page), going <paramref name="degrees"/>.</summary>
    private static double Ink(SKBitmap bitmap, Point2D at, double degrees, SKColor cloth, float stroke)
    {
        var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
        double ink = 0;
        for (var d = -2.0 * stroke; d <= 2 * stroke; d += 0.25)
            ink += 0.25 * Math.Clamp(1 - bitmap.GetPixel((int)(at.X + d * cos), (int)(at.Y + d * sin)).Red / (double)cloth.Red, 0, 1);
        return ink;
    }

    [Theory]
    [InlineData("top/t-shirt")]
    [InlineData("top/hoodie")]
    [InlineData("outer/jacket")]
    public void The_round_top_of_a_sleeve_has_a_whole_line_or_none(string key)
    {
        var cloth = FigureGeometry.ToSk(Library.Find(key)!.Asset.Sticker.Colors.First().Value);
        var ease = Library.Find(key)!.Asset.Sticker.Parts.First(p => p.Region == BodyRegion.Arm).Cover!.EaseOrDefault;
        foreach (var body in BodyPresets.All)
        foreach (var stroke in new[] { 3f, 6f })
        {
            var character = Wearing(key, body);
            var placement = Standing(character);
            using var bitmap = Render(character, placement, stroke);
            var arm = BodyRig.Build(character.Body).Regions.RightArm.Upper;
            var radius = arm.FromRadius + ease * character.Body.Height;
            // The right arm is at the left: from level with the shoulder to a little above it, the line lies on the shirt.
            foreach (var degrees in new[] { -35.0, -20, -5 })
            {
                var (sin, cos) = Math.SinCos(degrees * Math.PI / 180);
                var ink = Ink(bitmap, placement.ToPage(new Point2D(arm.From.X + radius * cos, arm.From.Y + radius * sin)), degrees, cloth, stroke);
                Assert.True(ink < 0.15 || ink > 0.8 * stroke, $"{key} on {body}, {stroke} wide at {degrees}: {ink} of ink");
            }
        }
    }

    [Fact]
    public void A_bent_sleeve_over_its_shirt_keeps_its_line_away_from_the_shoulder()
    {
        // Skia handed back everything under the arm as "the seam", and the cuff over the shirt lost its line.
        IReadOnlyList<BoneRotation> handsOnHips =
        [
            new(HumanoidBone.LeftUpperArm, -45.2), new(HumanoidBone.LeftLowerArm, 103.4), new(HumanoidBone.RightUpperArm, 45.2), new(HumanoidBone.RightLowerArm, -103.4)
        ];
        foreach (var body in BodyPresets.All)
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.ThreeQuarter })
        {
            var character = Wearing("top/long-sleeve", body);
            var pose = new PoseData(view, handsOnHips, []);
            var seams = CharacterRig.Build(character, view, pose).Layers.Where(l => l.Seams.Count > 0).Select(l => FigureGeometry.Discs(l.Seams).TightBounds).ToList();
            foreach (var mask in ((FigureRenderer)CharacterRenderers.Default).Drawing(character, view, pose).Items.OfType<ShapeItem>().Select(i => i.InkMask).OfType<SKPath>().Where(m => !m.IsEmpty))
            {
                var box = mask.TightBounds;
                Assert.True(seams.Any(seam => SKRect.Inflate(seam, 0.003f, 0.003f).Contains(box)), $"{body} {view}: {box} is no seam");
            }
        }
    }
}

using SkiaSharp;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Poses;
using Stanley.StickerLibrary;
using Xunit;

namespace Stanley.Rendering.Tests;

/// <summary>
/// A sleeve or trouser leg ends at its hem whatever its length (#189): just past the elbow or knee
/// the round end of the upper segment's piece stuck out beyond the square hem of the lower one, as a
/// half-round blob, until the garment was long enough to cover it (docs/sticker-system.md §4.1).
/// </summary>
public class CoverHemTests
{
    private const float Far = 10;

    public static TheoryData<string, ViewAngle> Figures()
    {
        var data = new TheoryData<string, ViewAngle>();
        foreach (var body in new[] { "sliders", "Default", "Hero", "Stick figure" })
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.ThreeQuarter, ViewAngle.Profile })
            data.Add(body, view);
        return data;
    }

    private static CharacterDefinition Character(string body) =>
        body == "sliders" ? CharacterDefinition.Create("A") : CharacterDefinition.Create("A") with { Modules = (body == "Default" ? CreaturePresets.Default : CreaturePresets.Get(body)!.Body) };

    private static SKPath Rect(float left, float top, float right, float bottom, SKMatrix frame)
    {
        using var builder = new SKPathBuilder();
        builder.AddRect(new SKRect(left, top, right, bottom));
        using var rect = builder.Detach();
        return FigureGeometry.Transformed(rect, frame);
    }

    private static double Angle(BodyCapsule c) => Math.Atan2(c.To.Y - c.From.Y, c.To.X - c.From.X) * 180 / Math.PI;

    /// <summary>The area of <paramref name="path"/> inside every one of <paramref name="regions"/>.</summary>
    private static double AreaWithin(SKPath path, params SKPath[] regions)
    {
        var cut = new SKPath(path);
        foreach (var region in regions)
        {
            var next = FigureGeometry.Combine(cut, region, SKPathOp.Intersect);
            cut.Dispose();
            cut = next;
            region.Dispose();
        }
        using (cut)
        {
            if (cut.IsEmpty)
                return 0;
            // Rasterised: a path's own area isn't to be had from Skia.
            var box = cut.TightBounds;
            const float scale = 2000;
            using var bitmap = new SKBitmap(Math.Max(1, (int)(box.Width * scale) + 2), Math.Max(1, (int)(box.Height * scale) + 2), SKColorType.Alpha8, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            canvas.Scale(scale);
            canvas.Translate(-box.Left, -box.Top);
            using var paint = new SKPaint { IsAntialias = false };
            canvas.DrawPath(cut, paint);
            var count = 0;
            foreach (var b in bitmap.GetPixelSpan())
                count += b != 0 ? 1 : 0;
            return count / (double)(scale * scale);
        }
    }

    [Theory]
    [MemberData(nameof(Figures))]
    public void Nothing_of_a_sleeve_or_trouser_leg_lies_past_its_hem(string body, ViewAngle view)
    {
        var character = Character(body);
        var figure = CharacterRig.Build(character, view);
        var height = CharacterRig.Height(character);
        foreach (var region in new[] { BodyRegion.Arm, BodyRegion.Leg })
        foreach (var side in new[] { LimbSide.Left, LimbSide.Right })
        foreach (var ease in new[] { 0.008, 0.02 })
        for (var length = 2; length <= 100; length += 2)
        {
            var limb = region == BodyRegion.Arm ? figure.Regions.Arm(side) : figure.Regions.Leg(side);
            if (limb.Length < 1e-3)
                continue; // a limb it hasn't got
            var cover = new PartCover("top", 0, length / 100.0, ease);
            var part = new StickerPart("p", region, Cover: cover, Side: side);
            var pieces = StickerCovers.Pieces(figure, part, cover, height).ToList();
            var (hem, segment, _) = limb.At(cover.To);
            // Straight ahead of the hem, on the limb's own line: its segment's width either side, as far again past it.
            var reach = (float)(Math.Max(limb.Upper.ToRadius, limb.Lower.FromRadius) + ease * height) * 2;
            foreach (var piece in pieces)
            {
                var past = AreaWithin(piece.Path, Rect(0.0005f, -reach, reach, reach, StickerCovers.Frame(hem, Angle(segment))));
                Assert.True(past < 1e-6, $"{body} {view} {side} {region} at {length}%, ease {ease}: {past} past the hem");
                piece.Path.Dispose();
            }
        }
    }

    /// <summary>The same from the other end: a long glove or sock that starts just above the joint has nothing above where it starts.</summary>
    [Theory]
    [MemberData(nameof(Figures))]
    public void Nothing_of_a_cover_lies_before_where_it_starts(string body, ViewAngle view)
    {
        var character = Character(body);
        var figure = CharacterRig.Build(character, view);
        var height = CharacterRig.Height(character);
        foreach (var region in new[] { BodyRegion.Arm, BodyRegion.Leg })
        foreach (var side in new[] { LimbSide.Left, LimbSide.Right })
        for (var start = 2; start < 100; start += 2)
        {
            var limb = region == BodyRegion.Arm ? figure.Regions.Arm(side) : figure.Regions.Leg(side);
            if (limb.Length < 1e-3)
                continue;
            var cover = new PartCover("top", start / 100.0, 1, 0.02);
            var part = new StickerPart("p", region, Cover: cover, Side: side);
            var (at, segment, _) = limb.At(cover.From);
            var reach = (float)(Math.Max(limb.Upper.ToRadius, limb.Lower.FromRadius) + 0.02 * height) * 2;
            foreach (var piece in StickerCovers.Pieces(figure, part, cover, height).ToList()) // all of them first: a later piece is cut by an earlier one
            {
                var before = AreaWithin(piece.Path, Rect(0.0005f, -reach, reach, reach, StickerCovers.Frame(at, Angle(segment) + 180)));
                Assert.True(before < 1e-6, $"{body} {view} {side} {region} from {start}%: {before} before its start");
                piece.Path.Dispose();
            }
        }
    }

    /// <summary>
    /// Bent, the limb itself may lie across the hem's line (a folded arm does), so only the round end is
    /// held to it: nothing beyond the joint is beyond the hem too - and the elbow of a sleeve long enough is as round as ever.
    /// </summary>
    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.ThreeQuarter)]
    [InlineData(ViewAngle.Profile)]
    public void A_bent_sleeve_ends_at_its_hem_and_keeps_its_round_elbow(ViewAngle view)
    {
        foreach (var body in new[] { "sliders", "Default" })
        foreach (var bend in new[] { 40.0, -70, 110 })
        {
            var character = Character(body);
            var pose = new PoseData(view, [new(HumanoidBone.RightLowerArm, bend), new(HumanoidBone.LeftLowerArm, -bend)], []);
            var figure = CharacterRig.Build(character, view, pose);
            var height = CharacterRig.Height(character);
            foreach (var side in new[] { LimbSide.Left, LimbSide.Right })
            {
                var limb = figure.Regions.Arm(side);
                var joint = limb.Upper.To;
                var radius = limb.Upper.ToRadius + 0.02 * height;
                SKPath BeyondJoint() => Rect(0, -Far, Far, Far, StickerCovers.Frame(joint, Angle(limb.Upper)));
                for (var length = 2; length <= 100; length += 2)
                {
                    var cover = new PartCover("top", 0, length / 100.0, 0.02);
                    var part = new StickerPart("p", BodyRegion.Arm, Cover: cover, Side: side);
                    var past = (float)(cover.To * limb.Length - limb.UpperLength);
                    double end = 0;
                    foreach (var piece in StickerCovers.Pieces(figure, part, cover, height).ToList()) // all of them first: a later piece is cut by an earlier one
                    {
                        if (past > 0)
                        {
                            var over = AreaWithin(piece.Path, BeyondJoint(), Rect(past + 0.0005f, -Far, Far, Far, StickerCovers.Frame(joint, Angle(limb.Lower))));
                            Assert.True(over < 1e-6, $"{body} {view} {side} bent {bend} at {length}%: {over} past the hem");
                        }
                        end += AreaWithin(piece.Path, BeyondJoint());
                        piece.Path.Dispose();
                    }
                    // Whole sleeve: all of the round end is there - at least the half disc of it, less what rasterising loses.
                    if (past > radius)
                        Assert.True(end > Math.PI * radius * radius / 2 * 0.97, $"{body} {view} {side} bent {bend} at {length}%: {end} of the elbow left");
                }
            }
        }
    }
}

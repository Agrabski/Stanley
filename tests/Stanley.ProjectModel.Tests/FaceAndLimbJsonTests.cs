using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Tests;

/// <summary>Faces and limbs of no character on disk (docs/faces-and-limbs.md).</summary>
public class FaceAndLimbJsonTests
{
    [Fact]
    public void A_face_round_trips_and_writes_only_what_was_changed()
    {
        var plain = new FaceElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(10, 20, 30, 40), new SortedDictionary<string, string> { ["mouth"] = "simple", ["eyes"] = "round" });
        var json = ProjectJson.Serialize<PanelElement>(plain);
        Assert.Contains("\"kind\": \"face\"", json, StringComparison.Ordinal);
        foreach (var absent in new[] { "expression", "colors", "eyeSpacing", "oneEye", "flipped", "rotation" })
            Assert.DoesNotContain($"\"{absent}\"", json, StringComparison.Ordinal);
        Assert.Equivalent(plain, ProjectJson.Deserialize<PanelElement>(json), strict: true);

        var dressed = plain with
        {
            Expression = new SortedDictionary<string, string> { ["eyes"] = "wink", ["tongue"] = "out" },
            Colors = new SortedDictionary<string, ColorValue> { ["eyes"] = ColorValue.FromHex("#00ff00") },
            EyeSpacing = 2,
            OneEye = LimbSide.Right,
            Flipped = true,
            Rotation = 12
        };
        Assert.Equivalent(dressed, ProjectJson.Deserialize<PanelElement>(ProjectJson.Serialize<PanelElement>(dressed)), strict: true);
    }

    [Fact]
    public void A_limb_round_trips_and_writes_only_what_was_changed()
    {
        var plain = new LimbElement(ElementId.New(), ElementLayer.Background, LimbPart.Leg, new Point2D(1, 2), new Point2D(3, 14), new Point2D(1, 25),
            new LimbForm(LimbStyle.Tube, 4), new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex("#f2c9a4"), 0.45));
        var json = ProjectJson.Serialize<PanelElement>(plain);
        Assert.Contains("\"kind\": \"limb\"", json, StringComparison.Ordinal);
        Assert.Contains("\"part\": \"leg\"", json, StringComparison.Ordinal);
        foreach (var absent in new[] { "taper", "end", "endSizeMm", "upper", "lower", "flipped", "rotation" })
            Assert.DoesNotContain($"\"{absent}\"", json, StringComparison.Ordinal);
        Assert.Equivalent(plain, ProjectJson.Deserialize<PanelElement>(json), strict: true);
    }

    [Fact]
    public void A_limbs_box_goes_round_its_thickness_and_its_foot()
    {
        var straight = new LimbElement(ElementId.New(), ElementLayer.Background, LimbPart.Leg, new Point2D(10, 10), new Point2D(10, 20), new Point2D(10, 30),
            new LimbForm(LimbStyle.Tube, 4), new ShapeStyle(null, null, 0));
        Assert.Equal(Rect2D.FromEdges(8, 8, 12, 32), PanelElements.Bounds(straight));

        var square = new ModuleShape(AnchorRing.Rectangle(new Rect2D(0, 0, 1, 1)));
        var footed = straight with { Form = straight.Form with { End = square, EndSizeMm = 10 } };
        var box = PanelElements.Bounds(footed);
        Assert.Equal(5, box.Left, 6);
        Assert.Equal(15, box.Right, 6);
        Assert.Equal(40, box.Bottom, 6);
    }
}

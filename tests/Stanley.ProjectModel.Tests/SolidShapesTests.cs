using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Tests;

/// <summary>The pictures 3D shapes are drawn as (docs/solid-shapes.md), and how one is stored.</summary>
public class SolidShapesTests
{
    public static TheoryData<SolidKind, SolidView> Everything()
    {
        var data = new TheoryData<SolidKind, SolidView>();
        foreach (var kind in Enum.GetValues<SolidKind>())
        foreach (var view in Enum.GetValues<SolidView>())
            data.Add(kind, view);
        return data;
    }

    private static void AssertBox(Rect2D expected, Rect2D actual)
    {
        Assert.Equal(expected.Left, actual.Left, 1e-6);
        Assert.Equal(expected.Top, actual.Top, 1e-6);
        Assert.Equal(expected.Right, actual.Right, 1e-6);
        Assert.Equal(expected.Bottom, actual.Bottom, 1e-6);
    }

    [Theory]
    [MemberData(nameof(Everything))]
    public void Every_solid_from_every_angle_fills_its_box_exactly_whatever_its_proportions(SolidKind kind, SolidView view)
    {
        foreach (var (width, height) in new[] { (30.0, 30.0), (4.0, 90.0), (90.0, 4.0), (1.0, 1.0), (200.0, 1.0), (1.0, 200.0), (17.0, 23.0) })
        {
            var box = new Rect2D(12, 34, width, height);
            var drawing = SolidShapes.Draw(kind, view, box);

            AssertBox(box, AnchorRing.CurveBounds(drawing.Outline));
            foreach (var part in drawing.Faces.Select(f => AnchorRing.CurveBounds(f.Anchors)).Concat(drawing.Edges.Select(e => AnchorRing.CurveBounds(e, closed: false))))
            {
                Assert.InRange(part.Left, box.Left - 1e-6, box.Right);
                Assert.InRange(part.Top, box.Top - 1e-6, box.Bottom);
                Assert.InRange(part.Right, box.Left, box.Right + 1e-6);
                Assert.InRange(part.Bottom, box.Top, box.Bottom + 1e-6);
            }
        }
    }

    [Theory]
    [InlineData(SolidView.AboveRight, 6, 3)] // the cube everyone draws: a six-sided outline, three lines meeting inside
    [InlineData(SolidView.BelowLeft, 6, 3)]
    [InlineData(SolidView.Right, 6, 1)]
    [InlineData(SolidView.Above, 6, 1)]
    [InlineData(SolidView.Front, 4, 0)]
    public void A_box_shows_the_sides_its_angle_shows(SolidView view, int corners, int edges)
    {
        var drawing = SolidShapes.Draw(SolidKind.Box, view, new Rect2D(0, 0, 40, 40));

        Assert.Equal(corners, drawing.Outline.Count);
        Assert.Equal(edges, drawing.Edges.Count);
    }

    [Fact]
    public void A_top_is_lighter_and_an_underside_darker_than_the_front()
    {
        var box = new Rect2D(0, 0, 40, 40);

        Assert.Contains(SolidShapes.Draw(SolidKind.Cylinder, SolidView.Above, box).Faces, f => f.Shade > 0);
        Assert.DoesNotContain(SolidShapes.Draw(SolidKind.Cylinder, SolidView.Below, box).Faces, f => f.Shade > 0);
        Assert.Equal("#ff8080", SolidElements.Shaded(ColorValue.FromHex("#ff0000"), 0.5).Hex);
        Assert.Equal("#80000080", SolidElements.Shaded(ColorValue.FromHex("#ff000080"), -0.5).Hex);
    }

    [Fact]
    public void The_depth_follows_the_shorter_side_so_a_tower_keeps_a_small_roof()
    {
        var tower = SolidShapes.Draw(SolidKind.Box, SolidView.AboveRight, new Rect2D(0, 0, 10, 100));
        var roof = AnchorRing.CurveBounds(tower.Faces.Single(f => f.Shade > 0).Anchors);

        Assert.True(roof.Height < 4, $"{roof.Height}");
    }

    [Fact]
    public void Round_solids_look_the_same_from_either_side()
    {
        Assert.Equal(9, SolidShapes.Views(SolidKind.Box).Count);
        Assert.Equal([SolidView.Above, SolidView.Front, SolidView.Below], SolidShapes.Views(SolidKind.Cone));
        Assert.Equal(SolidView.Above, SolidShapes.Shown(SolidKind.Cylinder, SolidView.AboveRight));
        Assert.Equal(SolidView.Front, SolidShapes.Shown(SolidKind.Sphere, SolidView.Left));
        Assert.Equal(SolidView.Below, SolidShapes.Shown(SolidKind.Cone, SolidView.BelowLeft));
        Assert.Equal(SolidView.Left, SolidShapes.Shown(SolidKind.Prism, SolidView.Left));
    }

    [Fact]
    public void A_solid_is_stored_as_what_it_is_not_as_its_faces()
    {
        PanelElement solid = new SolidElement(ElementId.New(), ElementLayer.Background, new Rect2D(10, 20, 30, 40), SolidKind.Cylinder, SolidView.AboveLeft,
            new ShapeStyle(ColorValue.FromHex("#1c1c1c"), Fill: null, 0.7));

        var json = ProjectJson.Serialize(solid);

        Assert.Contains("\"kind\": \"solid\"", json, StringComparison.Ordinal);
        Assert.Contains("\"shape\": \"cylinder\"", json, StringComparison.Ordinal);
        Assert.Contains("\"view\": \"aboveLeft\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("anchors", json, StringComparison.Ordinal);
        Assert.Equal(solid, ProjectJson.Deserialize<PanelElement>(json));
        AssertBox(new Rect2D(10, 20, 30, 40), PanelElements.Bounds(solid));
    }
}

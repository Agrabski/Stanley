using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Issues;

namespace Stanley.ProjectModel.Tests;

/// <summary>A figure with limbs taken out of it (<see cref="BodyFigure.Divided"/>, docs/limb-layers.md).</summary>
public class DividedFigureTests
{
    private static BodyFigure Mannequin(ViewAngle angle) => CharacterRig.Build(CharacterDefinition.Create("A"), angle);

    /// <summary>A creature of plain blocks: a body, arms and legs, with or without a head, its pieces joined or separate.</summary>
    private static BodyFigure Creature(ViewAngle angle, bool head, bool separate)
    {
        var block = new ModuleShape(PanelShapes.Rectangle(new Rect2D(0, 0, 1, 1)).Anchors);
        var body = new ModularBody(head ? new ShapeModule(block, 0.25, 0.25) : null, new ShapeModule(block, 0.3, 0.35),
            new LimbModule(LimbStyle.Tube, 0.3, 0.07), new LimbModule(LimbStyle.Tube, 0.3, 0.08), separate ? true : null);
        return CharacterRig.Build(CharacterDefinition.Create("A") with { Modules = body }, angle);
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.Profile)]
    public void A_figure_with_nothing_taken_out_is_itself(ViewAngle angle)
    {
        var figure = Mannequin(angle);

        Assert.Same(figure, figure.Divided(null));
        Assert.Same(figure, figure.Divided([null]));
        var headless = Creature(angle, head: false, separate: false);
        Assert.Same(headless, headless.Divided([null, BodyPart.Head]));
    }

    [Theory]
    [InlineData(ViewAngle.Front)]
    [InlineData(ViewAngle.Profile)]
    public void Every_part_can_be_taken_out_and_comes_in_the_order_asked_for(ViewAngle angle)
    {
        var divided = Mannequin(angle).Divided([BodyPart.LeftArm, BodyPart.RightLeg, null, BodyPart.LeftLeg, BodyPart.Head, BodyPart.RightArm]);

        var pieces = divided.Layers.Select(l => divided.PartOf(l.Kind)).ToList();
        var runs = pieces.Where((piece, i) => i == 0 || piece != pieces[i - 1]).ToList();
        Assert.Equal([BodyPart.LeftArm, BodyPart.RightLeg, null, BodyPart.LeftLeg, BodyPart.Head, BodyPart.RightArm], runs);
    }

    [Fact]
    public void The_joint_is_a_seam_of_whichever_of_limb_and_body_is_drawn_later()
    {
        var figure = Mannequin(ViewAngle.Front);
        foreach (var (part, kind) in new[] { (BodyPart.RightLeg, FigureLayerKind.RightLeg), (BodyPart.LeftArm, FigureLayerKind.LeftArm), (BodyPart.Head, FigureLayerKind.Head) })
            Assert.Contains(figure.Parts!.Joints[part], figure.Divided([null, part]).Layers.Single(l => l.Kind == kind).Seams);

        var behind = figure.Divided([BodyPart.RightArm, null]);
        Assert.Equal([BodyPart.RightArm], behind.Layers.Single(l => l.Kind == FigureLayerKind.Torso).Joints!.Keys);
    }

    [Fact]
    public void A_body_of_separate_pieces_has_no_joints_to_hide()
    {
        var blocks = Creature(ViewAngle.Front, head: true, separate: true);

        var divided = blocks.Divided([BodyPart.LeftArm, null, BodyPart.RightArm]);

        Assert.Equal(blocks.Layers.Sum(l => l.Seams.Count), divided.Layers.Sum(l => l.Seams.Count));
        Assert.All(divided.Layers, l => Assert.True(l.Joints is null or { Count: 0 }));
    }
}

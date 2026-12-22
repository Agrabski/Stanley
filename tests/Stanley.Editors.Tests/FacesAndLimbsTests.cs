using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;

namespace Stanley.Editors.Tests;

/// <summary>Faces, single features and limbs of no character, through the page editor's view model (docs/faces-and-limbs.md).</summary>
public class FacesAndLimbsTests
{
    private static readonly Rect2D PanelBounds = new(10, 10, 120, 100);

    private static (PageEditorViewModel Editor, EditorHistory History, PanelId Panel) NewEditor(params PanelElement[] elements)
    {
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(PanelBounds), null, [], [], elements);
        var document = new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel });
        return (new PageEditorViewModel(history, new Rect2D(0, 0, 210, 297), document), history, panelId);
    }

    private static ShapeElement Sun() =>
        ShapeEditing.Ellipse(new Rect2D(20, 20, 40, 40), new ShapeStyle(null, ColorValue.FromHex("#ffd23f"), 0), ElementLayer.Background).Value;

    private static void Pick(IEnumerable<ElementChoice> choices, string name) => choices.Single(c => c.Name == name).Apply.Execute(null);

    [Fact]
    public void Everything_offered_goes_in_the_panel_selected_as_one_undo_step()
    {
        var (editor, history, panel) = NewEditor();
        foreach (var choice in editor.FaceChoices.Concat(editor.FeatureChoices).Concat(editor.LimbChoices))
        {
            choice.Apply.Execute(null);
            var element = Assert.Single(editor.Working.Panels[panel].Elements);
            Assert.Same(element, editor.SelectedElement);
            var box = PanelElements.VisualBounds(element);
            Assert.True(box.Left >= PanelBounds.Left && box.Right <= PanelBounds.Right && box.Top >= PanelBounds.Top && box.Bottom <= PanelBounds.Bottom, choice.Name);
            history.Undo();
            Assert.Empty(editor.Working.Panels[panel].Elements);
            Assert.False(history.CanUndo);
        }
    }

    [Fact]
    public void A_face_lands_on_the_selected_shape_and_so_does_what_is_inserted_next()
    {
        var sun = Sun();
        var (editor, _, panel) = NewEditor(sun);
        editor.SelectElement(panel, 0);

        Pick(editor.FeatureChoices, "Eyes");
        Pick(editor.FeatureChoices, "Mouth"); // the eyes are selected now, not the sun
        Pick(editor.LimbChoices, "Arm");

        var on = PanelElements.Bounds(sun);
        var elements = editor.Working.Panels[panel].Elements;
        Assert.Equal(4, elements.Count);
        Assert.All(elements, e => Assert.Equal(ElementLayer.Background, e.Layer));
        foreach (var part in elements.Skip(1).Take(2))
        {
            var box = PanelElements.Bounds(part);
            Assert.True(box.Left > on.Left && box.Right < on.Right && box.Top > on.Top && box.Bottom < on.Bottom);
        }
        Assert.True(PanelElements.Bounds(elements[1]).Bottom < PanelElements.Bounds(elements[2]).Top); // eyes over a mouth
        Assert.Equal(on.Right, Assert.IsType<LimbElement>(elements[3]).Root.X, 2.0);

        // The second arm is its mirror image, on the other side.
        Pick(editor.LimbChoices, "Arm");
        var second = Assert.IsType<LimbElement>(editor.SelectedElement);
        Assert.True(second.Flipped);
        Assert.Equal(on.Left, second.Root.X, 2.0);
        Assert.True(second.Tip.X < second.Root.X);
    }

    [Fact]
    public void Expressions_are_picked_whole_or_mixed_and_the_current_one_is_marked()
    {
        var (editor, history, _) = NewEditor();
        Pick(editor.FaceChoices, "Happy");
        Assert.Equal("Happy", editor.FaceExpressionName);
        Assert.True(editor.FaceExpressionChoices.Single(c => c.Name == "Happy").IsCurrent);
        Assert.Equal(ExpressionPresets.All.Count, editor.FaceExpressionChoices.Count);

        Pick(editor.FaceExpressionChoices, "Angry");
        Assert.Equal("angry", editor.SelectedFace!.Expression!["eyes"]);

        Pick(editor.FaceExpressionRows.Single(r => r.Label == "Mouth").Choices, "Grin");
        Assert.Equal("grin", editor.SelectedFace!.Expression!["mouth"]);
        Assert.Equal("My mix", editor.FaceExpressionName);

        history.Undo();
        Assert.Equal("Angry", editor.FaceExpressionName);
    }

    [Fact]
    public void A_single_feature_has_just_its_own_expressions_and_a_nose_none()
    {
        var (editor, _, _) = NewEditor();
        Pick(editor.FeatureChoices, "Eyes");
        Assert.False(editor.HasFaceExpressionChoices);
        Assert.Equal(8, Assert.Single(editor.FaceExpressionRows).Choices.Count);
        Assert.Equal("Eyes", LayerLabels.ElementName(editor.SelectedElement!));

        Pick(editor.FeatureChoices, "One eye");
        Assert.Equal(7, Assert.Single(editor.FaceExpressionRows).Choices.Count); // it takes two to wink
        Assert.Equal("Eye", LayerLabels.ElementName(editor.SelectedElement!));

        Pick(editor.FeatureChoices, "Nose");
        Assert.False(editor.HasFaceExpressions);
        Assert.Equal("", editor.FaceExpressionName);
    }

    [Fact]
    public void Features_and_colours_can_be_changed_and_the_last_feature_stays()
    {
        var (editor, history, _) = NewEditor();
        Pick(editor.FeatureChoices, "Eyes");
        Pick(editor.FaceFeatureRows.Single(r => r.Label == "Mouth").Choices, "Lips");
        Assert.Equal("lips", editor.SelectedFace!.Features["mouth"]);
        Assert.Equal(["Eyes", "Lips", "Skin"], editor.FaceColorChoices.Select(c => c.Label));

        editor.FaceColorChoices[0].Set.Execute(DrawingPalette.StandardColors[0]);
        Assert.Equal(DrawingPalette.StandardColors[0].Color, editor.FaceColorChoices[0].Current);

        Pick(editor.FaceFeatureRows.Single(r => r.Label == "Mouth").Choices, "None");
        var before = history.CanRedo;
        Pick(editor.FaceFeatureRows.Single(r => r.Label == "Eyes").Choices, "None");
        Assert.True(editor.SelectedFace!.Has("eyes"));
        Assert.Equal(before, history.CanRedo);
    }

    [Fact]
    public void Dragging_the_eyes_apart_is_one_undo_step()
    {
        var (editor, history, _) = NewEditor();
        Pick(editor.FeatureChoices, "Eyes");
        editor.BeginGesture();
        for (var spacing = 110; spacing <= 300; spacing += 10)
            editor.FaceEyeSpacing = spacing;
        editor.EndGesture(commit: true);
        Assert.Equal(3, editor.SelectedFace!.EyeSpacing);

        history.Undo();
        Assert.Null(editor.SelectedFace!.EyeSpacing);
    }

    [Fact]
    public void An_arm_is_bent_by_its_dots_as_one_undo_step()
    {
        var (editor, history, panel) = NewEditor();
        Pick(editor.LimbChoices, "Arm");
        var arm = editor.SelectedLimb!;
        Assert.Equal([arm.Tip, arm.Joint], editor.LimbElementHandles);

        var target = new Point2D(arm.Root.X + 5, arm.Root.Y + 15);
        editor.BeginPoseLimbElement(panel, 0);
        editor.UpdatePoseLimbElement(panel, 0, joint: false, new Point2D(arm.Root.X, arm.Root.Y - 10));
        editor.UpdatePoseLimbElement(panel, 0, joint: false, target);
        editor.EndGesture(commit: true);

        Assert.Equal(target.X, editor.SelectedLimb!.Tip.X, 6);
        Assert.Equal(target.Y, editor.SelectedLimb!.Tip.Y, 6);
        Assert.Equal(LimbEditing.Length(arm), LimbEditing.Length(editor.SelectedLimb!), 6);
        history.Undo();
        Assert.Equal(arm, editor.SelectedLimb);
    }

    [Fact]
    public void Fill_and_outline_colour_a_limb_and_the_next_one_matches()
    {
        var (editor, _, _) = NewEditor();
        Pick(editor.LimbChoices, "Leg");
        Assert.True(editor.CanUseShapeStyles);
        Assert.Equal("Foot", editor.LimbEndLabel);

        var green = editor.LimbSkins.Single(s => s.Name == "Green");
        editor.SetLimbSkinCommand.Execute(green);
        Assert.Equal(green.Color, editor.SelectedLimb!.Style.Fill);
        Pick(editor.LimbEndChoices, "None");
        Assert.Null(editor.SelectedLimb!.Form.End);
        Pick(editor.LimbStyleChoices, "Pieces");
        Assert.NotNull(editor.SelectedLimb!.Form.Upper);

        Pick(editor.LimbChoices, "Arm");
        Assert.Equal(green.Color, editor.SelectedLimb!.Style.Fill);
    }

    [Fact]
    public void A_face_groups_with_the_shape_it_is_on()
    {
        var (editor, _, panel) = NewEditor(Sun());
        editor.SelectElement(panel, 0);
        Pick(editor.FaceChoices, "Laughing");
        editor.ToggleSelect(panel, elementIndex: 0);
        editor.GroupSelectionCommand.Execute(null);

        var group = Assert.IsType<GroupElement>(Assert.Single(editor.Working.Panels[panel].Elements));
        Assert.IsType<FaceElement>(group.Children[1]);
    }
}

using SkiaSharp;
using Stanley.Editing;
using Stanley.ProjectModel;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.Rendering;
using Stanley.StickerLibrary;

namespace Stanley.Editors.Tests;

/// <summary>
/// A character built from shapes posed on the page (docs/shape-characters.md §7): the green
/// dots and rings are only on the parts it has, so there's nothing to grab where a part is
/// missing, and the pose gallery previews it.
/// </summary>
public sealed class ShapeCharacterPosingTests
{
    /// <summary>A comic with one panel holding a character built as the creature preset <paramref name="creature"/>, selected.</summary>
    private static (PageEditorViewModel Page, PanelId Panel, CharacterDefinition Character) Placed(string creature)
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        var page = session.Navigator.CurrentPage.Editor;
        var created = session.Characters.CreateCharacter();
        session.Characters.EditCharacter(created.Id, "Build from shapes", c => c with { Modules = CreaturePresets.Get(creature)!.Body }, null);
        var panel = page.Working.PanelOrder[0];
        page.InsertCharacter(created.Id, panel);
        return (page, panel, page.CharacterSnapshot[created.Id]);
    }

    private static CharacterInstance Instance(PageEditorViewModel page, PanelId panel) => page.Working.Panels[panel].CharacterInstances[0];

    [Theory]
    [InlineData("Head-on-legs", new[] { Limb.LeftArm, Limb.RightArm, Limb.LeftLeg, Limb.RightLeg }, new[] { TrunkPart.Hips, TrunkPart.Head })]
    [InlineData("Bean", new[] { Limb.LeftArm, Limb.RightArm, Limb.LeftLeg, Limb.RightLeg }, new[] { TrunkPart.Hips, TrunkPart.Chest })]
    [InlineData("Blob", new[] { Limb.LeftLeg, Limb.RightLeg }, new[] { TrunkPart.Hips, TrunkPart.Chest })]
    [InlineData("Hero", new[] { Limb.LeftArm, Limb.RightArm, Limb.LeftLeg, Limb.RightLeg }, new[] { TrunkPart.Hips, TrunkPart.Chest, TrunkPart.Head })]
    public void The_page_shows_handles_only_for_the_parts_the_character_has(string creature, Limb[] limbs, TrunkPart[] trunk)
    {
        var (page, panel, _) = Placed(creature);
        foreach (var view in new[] { ViewAngle.Front, ViewAngle.Profile })
        {
            page.SetCharacterView(panel, 0, view);
            var instance = Instance(page, panel);

            Assert.Equal(limbs, page.LimbHandles(instance).Select(h => h.Limb));
            Assert.Equal(limbs, page.BendHandles(instance).Select(h => h.Limb));
            Assert.Equal(trunk, page.TrunkHandles(instance).Select(h => h.Part));
            Assert.All(page.LimbHandles(instance).Concat(page.BendHandles(instance)), h => Assert.True(double.IsFinite(h.Point.X) && double.IsFinite(h.Point.Y)));
        }
    }

    [Fact]
    public void A_generated_character_keeps_every_handle()
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        var page = session.Navigator.CurrentPage.Editor;
        var created = session.Characters.CreateCharacter();
        var panel = page.Working.PanelOrder[0];
        page.InsertCharacter(created.Id, panel);
        var instance = Instance(page, panel);

        Assert.Equal(Enum.GetValues<Limb>(), page.LimbHandles(instance).Select(h => h.Limb));
        Assert.Equal(Enum.GetValues<Limb>(), page.BendHandles(instance).Select(h => h.Limb));
        Assert.Equal(Enum.GetValues<TrunkPart>(), page.TrunkHandles(instance).Select(h => h.Part));
        Assert.Contains("hands/feet to reach, hips to crouch (feet stay put), chest to lean, head to tilt", page.Hint);
    }

    [Fact]
    public void The_status_hint_names_only_the_dots_the_character_has()
    {
        var (blob, _, _) = Placed("Blob");
        Assert.Contains("feet to reach, hips to crouch (feet stay put), chest to lean ·", blob.Hint);

        var (headOnLegs, _, _) = Placed("Head-on-legs");
        Assert.Contains("hands/feet to reach, hips to crouch (feet stay put), head to tilt ·", headOnLegs.Hint);
        Assert.DoesNotContain("chest", headOnLegs.Hint);
    }

    [Fact]
    public void Dragging_a_hand_the_character_hasnt_got_or_tilting_a_missing_head_changes_nothing()
    {
        var (page, panel, _) = Placed("Blob");
        var before = Instance(page, panel);

        page.BeginPoseLimb(panel, 0, Limb.RightArm);
        page.UpdatePoseLimb(panel, 0, Limb.RightArm, new Point2D(10, 10));
        page.EndGesture(commit: true);
        page.BeginPoseBend(panel, 0, Limb.LeftArm);
        page.UpdatePoseBend(panel, 0, Limb.LeftArm, new Point2D(10, 10));
        page.EndGesture(commit: true);

        Assert.Equal(before, Instance(page, panel));

        var (bean, beanPanel, _) = Placed("Bean");
        var standing = Instance(bean, beanPanel);
        bean.BeginPoseTrunk(beanPanel, 0, TrunkPart.Head);
        bean.UpdatePoseTrunk(beanPanel, 0, TrunkPart.Head, new Point2D(0, 0), new Point2D(5, 5));
        bean.EndGesture(commit: true);
        Assert.Equal(standing, Instance(bean, beanPanel));
    }

    [Fact]
    public void Dragging_a_foot_poses_a_shape_character_in_one_undo_step()
    {
        var (page, panel, _) = Placed("Head-on-legs");
        var foot = page.LimbHandles(Instance(page, panel)).Single(h => h.Limb == Limb.LeftLeg).Point;
        var lifted = new Point2D(foot.X + 3, foot.Y - 6);

        page.BeginPoseLimb(panel, 0, Limb.LeftLeg);
        page.UpdatePoseLimb(panel, 0, Limb.LeftLeg, lifted);
        page.EndGesture(commit: true);

        var moved = page.LimbHandles(Instance(page, panel)).Single(h => h.Limb == Limb.LeftLeg).Point;
        Assert.True(Math.Abs(moved.X - lifted.X) < 0.1 && Math.Abs(moved.Y - lifted.Y) < 0.1, $"the foot went to {moved}, not {lifted}");
        Assert.True(page.SelectedCharacterIsPosed);
    }

    [Theory]
    [InlineData("Bean")]
    [InlineData("Blob")]
    [InlineData("Robot")]
    [InlineData("Head-on-legs")]
    public void The_pose_gallery_previews_every_preset_on_a_shape_character_and_applies_it(string creature)
    {
        var (page, panel, character) = Placed(creature);

        var choices = page.PoseChoices;

        Assert.Equal(PosePresets.All.Count, choices.Count);
        using var bitmap = new SKBitmap(60, 80);
        using var canvas = new SKCanvas(bitmap);
        foreach (var choice in choices)
        {
            Assert.Same(character, choice.Character);
            // As the gallery's preview draws it: standing in its button, the preset's pose on it.
            var extent = CharacterRenderers.Default.Extent(choice.Character, choice.Pose.ViewAngle, choice.Pose);
            Assert.True(extent.Height > 0 && double.IsFinite(extent.Height), $"{choice.Name}: {extent}");
            canvas.Clear(SKColors.White);
            CharacterRenderers.Default.Draw(canvas, choice.Character, new CharacterPlacement(new Point2D(30, 76), 70 / extent.Height, false), 1, choice.Pose.ViewAngle, choice.Pose);
            Assert.Contains(bitmap.Pixels, p => p != SKColors.White);
        }

        page.ApplyPosePresetCommand.Execute(choices.Single(c => c.Preset.Preset == PosePreset.Walk));
        Assert.Equal(ViewAngle.Profile, Instance(page, panel).Pose.ViewAngle);
        Assert.True(page.SelectedCharacterIsPosed);
    }

    private static double Distance(Point2D a, Point2D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static Point2D Hand(PageEditorViewModel page, PanelId panel, Limb limb) => page.LimbHandles(Instance(page, panel)).Single(h => h.Limb == limb).Point;

    private static Point2D Elbow(PageEditorViewModel page, PanelId panel, Limb limb) => page.BendHandles(Instance(page, panel)).Single(h => h.Limb == limb).Point;

    private static Point2D Shoulder(PageEditorViewModel page, PanelId panel, CharacterDefinition character, Limb limb)
    {
        var instance = Instance(page, panel);
        return instance.Placement.ToPage(CharacterPosing.Figure(character, instance).Layout.Bones.First(b => b.Bone == CharacterPosing.Chain(limb).Root).Position);
    }

    /// <summary>A shape character partly turned, as in #188.</summary>
    private static (PageEditorViewModel Page, PanelId Panel, CharacterDefinition Character) Turned()
    {
        var (page, panel, character) = Placed("Hero");
        page.SetCharacterView(panel, 0, ViewAngle.ThreeQuarter);
        return (page, panel, character);
    }

    /// <summary>
    /// #188: the hand's dot is at the wrist and is caught from a little way off (the hand is drawn
    /// beyond it), and it used to jump to the pointer: every grab from its far side pulled the arm
    /// a little straighter. Now it's held where it was pressed.
    /// </summary>
    [Theory]
    [InlineData(Limb.LeftArm)]
    [InlineData(Limb.RightArm)]
    public void A_hand_grabbed_a_little_off_its_dot_again_and_again_stays_bent_as_it_was(Limb arm)
    {
        var (page, panel, character) = Turned();
        var shoulder = Shoulder(page, panel, character, arm);
        var rest = Hand(page, panel, arm);
        var length = Distance(shoulder, rest);
        page.BeginPoseLimb(panel, 0, arm);
        page.UpdatePoseLimb(panel, 0, arm, new Point2D(rest.X + (shoulder.X - rest.X) * 0.4, rest.Y + (shoulder.Y - rest.Y) * 0.4));
        page.EndGesture(commit: true);
        var (bent, elbow) = (Hand(page, panel, arm), Elbow(page, panel, arm));

        for (var grab = 0; grab < 5; grab++)
        {
            var hand = Hand(page, panel, arm);
            // Pressed on the dot's far side from the shoulder, then moved a hair.
            var pressed = new Point2D(hand.X + (hand.X - shoulder.X) / Distance(hand, shoulder) * 0.08 * length, hand.Y + (hand.Y - shoulder.Y) / Distance(hand, shoulder) * 0.08 * length);
            page.BeginPoseLimb(panel, 0, arm, pressed);
            page.UpdatePoseLimb(panel, 0, arm, new Point2D(pressed.X + 0.01, pressed.Y));
            page.EndGesture(commit: true);
        }

        Assert.True(Distance(bent, Hand(page, panel, arm)) < 0.1, $"the hand crept from {bent} to {Hand(page, panel, arm)}");
        Assert.True(Distance(elbow, Elbow(page, panel, arm)) < 0.1, "and the elbow with it");
    }

    [Fact]
    public void Dragging_a_turned_shape_characters_hand_up_and_down_keeps_its_arm_bent_and_its_elbow_on_its_side()
    {
        var (page, panel, character) = Turned();
        var arm = Limb.RightArm; // the near one
        var shoulder = Shoulder(page, panel, character, arm);
        var rest = Hand(page, panel, arm);
        var length = Distance(shoulder, rest);
        page.BeginPoseLimb(panel, 0, arm, rest);
        page.UpdatePoseLimb(panel, 0, arm, new Point2D(rest.X, rest.Y - 0.4 * length));
        page.EndGesture(commit: true);
        // The near elbow goes back, away from the way the character faces - not in across its chest.
        Assert.True(Elbow(page, panel, arm).X < Math.Min(shoulder.X, Hand(page, panel, arm).X), "the elbow sticks out behind");

        foreach (var dy in new[] { -0.15, 0.25, -0.2 })
        {
            var hand = Hand(page, panel, arm);
            var target = new Point2D(hand.X, hand.Y + dy * length);
            page.BeginPoseLimb(panel, 0, arm, hand);
            page.UpdatePoseLimb(panel, 0, arm, target);
            page.EndGesture(commit: true);

            Assert.True(Distance(Hand(page, panel, arm), target) < 0.1, "the hand is on the pointer");
            Assert.Equal(Distance(shoulder, target) / length, Distance(shoulder, Hand(page, panel, arm)) / (Distance(shoulder, Elbow(page, panel, arm)) + Distance(Elbow(page, panel, arm), Hand(page, panel, arm))), 2);
            Assert.True(Elbow(page, panel, arm).X < Math.Min(shoulder.X, Hand(page, panel, arm).X), "the elbow is still behind");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Pulling_a_turned_shape_characters_elbow_down_bends_its_raised_arm_and_shift_swings_it_whole(bool swing)
    {
        var (page, panel, character) = Turned();
        var arm = Limb.RightArm;
        var shoulder = Shoulder(page, panel, character, arm);
        var length = Distance(shoulder, Hand(page, panel, arm));
        // Held straight out behind and up, as in the report.
        page.BeginPoseLimb(panel, 0, arm);
        page.UpdatePoseLimb(panel, 0, arm, new Point2D(shoulder.X - 2 * length, shoulder.Y - length));
        page.EndGesture(commit: true);
        var (hand, elbow) = (Hand(page, panel, arm), Elbow(page, panel, arm));

        page.BeginPoseBend(panel, 0, arm, elbow);
        page.UpdatePoseBend(panel, 0, arm, new Point2D(elbow.X, elbow.Y + 0.25 * length), swing);
        page.EndGesture(commit: true);

        var (movedHand, movedElbow) = (Hand(page, panel, arm), Elbow(page, panel, arm));
        Assert.True(movedElbow.Y > elbow.Y + 0.15 * length, "the elbow came down");
        if (swing)
        {
            Assert.True(Distance(shoulder, movedHand) > 0.999 * length, "swung, the arm is as straight as it was");
            Assert.True(Distance(hand, movedHand) > 1.5 * Distance(elbow, movedElbow), "and the hand went with it");
        }
        else
        {
            Assert.True(Distance(shoulder, movedHand) < 0.97 * length, "the arm is bent at the elbow");
            Assert.True(Distance(hand, movedHand) < 0.5 * Distance(elbow, movedElbow), "with the hand about where it was");
        }
    }
}

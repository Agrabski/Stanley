using SkiaSharp;
using Stanley.EditorFramework;
using Stanley.Editing;
using Stanley.ProjectModel.Bubbles;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Poses;
using Stanley.Rendering;
using Stanley.StickerLibrary;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Editors.Tests;

/// <summary>
/// One limb of a character in front of or behind things while the rest stays put
/// (docs/limb-layers.md): the inspector's rows, the right-click menu's choices, the Layers pane's
/// rows, and what copying makes of it.
/// </summary>
public class LimbLayersTests
{
    private static readonly Rect2D PageBounds = new(0, 0, 210, 297);
    private static readonly StackItem Anna = new(StackKind.Character, 0);
    private static readonly StackItem Ben = new(StackKind.Character, 1);
    private static readonly StackItem Box = new(StackKind.Element, 0);
    private static readonly StackItem AnnasNearArm = Anna with { Part = BodyPart.RightArm };
    private static readonly StackItem AnnasFarArm = Anna with { Part = BodyPart.LeftArm };

    private sealed record Scene(EditorHistory History, PageEditorViewModel Editor, LayersViewModel Layers, PanelId Panel)
    {
        public Panel Current => Editor.Working.Panels[Panel];

        public IReadOnlyList<StackItem> Order => PanelStack.Order(Current);

        public LimbRow Row(string label) => Editor.LimbRows.Single(r => r.Label == label);
    }

    private static CharacterDefinition Named(string name) => CharacterDefinition.Create(name);

    private static CharacterDefinition Dressed(string name, params string[] stickers) =>
        stickers.Aggregate(Named(name), (c, key) => LookEditing.Wear(c, Library.Find(key)!.Instantiate()));

    private static CharacterDefinition Creature(string preset) => Named(preset) with { Modules = CreaturePresets.Get(preset)!.Body };

    private static ShapeElement BoxAt(Rect2D bounds, string fill = "#c89058", ElementLayer layer = ElementLayer.Foreground) =>
        new(ElementId.New(), layer, PanelShapes.Rectangle(bounds).Anchors, Closed: true, new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex(fill), 0.5));

    /// <summary>A character 60 mm to the average adult, its hands reaching for <paramref name="hands"/> (page mm; the far or left one, then the near or right one).</summary>
    private static CharacterInstance Standing(CharacterDefinition character, double x, double ground, ViewAngle view, bool mirrored = false, Point2D? left = null, Point2D? right = null)
    {
        var instance = new CharacterInstance(character.Id, new CharacterPlacement(new Point2D(x, ground), 60, mirrored), null, new PoseData(view, [], []), null);
        foreach (var (limb, target) in new[] { (Limb.LeftArm, left), (Limb.RightArm, right) })
        {
            if (target is { } at)
                instance = CharacterPosing.Reach(character, instance, limb, at, view == ViewAngle.Front && limb == Limb.RightArm
                    ? -1 // the elbows out, both of them
                    : CharacterPosing.BendSign(character, instance, limb));
        }
        return instance;
    }

    private static Scene NewScene(IReadOnlyList<CharacterDefinition> characters, IReadOnlyList<CharacterInstance> instances, IReadOnlyList<PanelElement> elements, IReadOnlyList<Bubble>? bubbles = null)
    {
        var library = new CharacterLibraryViewModel(new EditorHistory(), characters);
        var history = new EditorHistory();
        var panelId = PanelId.New();
        var panel = new Panel(panelId, PanelShapes.Rectangle(new Rect2D(10, 10, 100, 80)), null, instances, bubbles ?? [], elements);
        var editor = new PageEditorViewModel(history, PageBounds, new PageDocument([panelId], new Dictionary<PanelId, Panel> { [panelId] = panel })) { Characters = library, Clipboard = new PageClipboard() };
        return new Scene(history, editor, new LayersViewModel { Editor = editor }, panelId);
    }

    /// <summary>Anna side on, both hands on a box in front of her, and a speech bubble well clear of it.</summary>
    private static Scene Holding(CharacterDefinition? anna = null)
    {
        anna ??= Named("Anna");
        var bubble = new Bubble(BubbleId.New(), new BubbleShape(PanelShapes.Rectangle(new Rect2D(70, 15, 30, 12)).Anchors), BubbleStylePreset.Speech, [], "Got it");
        return NewScene([anna], [Standing(anna, 40, 82, ViewAngle.Profile, left: new Point2D(56, 50), right: new Point2D(58, 52))], [BoxAt(new Rect2D(46, 42, 20, 18))], [bubble]);
    }

    [Fact]
    public void One_click_puts_the_near_arm_over_the_box_and_one_undo_takes_it_back()
    {
        var scene = Holding();
        scene.Editor.SelectCharacter(scene.Panel, 0);
        Assert.Equal(["Near arm", "Far arm"], scene.Editor.LimbRows.Select(r => r.Label));
        Assert.All(scene.Editor.LimbRows, r => Assert.True(r.IsWithBody));

        scene.Row("Near arm").PutInFront.Execute(null);

        // Over the box, under what's said: the far arm needs nothing, it's behind her body as it is.
        Assert.Equal([Anna, Box, AnnasNearArm, new StackItem(StackKind.Bubble, 0)], scene.Order);
        Assert.True(scene.Row("Near arm").IsInFront);
        Assert.Equal(0, scene.Editor.SelectedCharacterIndex);

        scene.History.Undo();
        Assert.Null(scene.Current.Stack);
        Assert.True(scene.Row("Near arm").IsWithBody);
        Assert.False(scene.History.CanUndo);
    }

    [Fact]
    public void Putting_it_back_leaves_no_trace_in_the_stack()
    {
        var scene = Holding();
        scene.Editor.SelectCharacter(scene.Panel, 0);
        scene.Row("Near arm").PutInFront.Execute(null);

        scene.Row("Near arm").PutBack.Execute(null);

        Assert.Null(scene.Current.Stack);
    }

    [Fact]
    public void An_arm_can_go_behind_a_box_the_rest_of_the_character_stands_in_front_of()
    {
        var anna = Named("Anna");
        var scene = NewScene([anna], [Standing(anna, 40, 82, ViewAngle.Profile, left: new Point2D(56, 50))], [BoxAt(new Rect2D(46, 42, 20, 18), layer: ElementLayer.Background)]);
        Assert.Equal([Box, Anna], scene.Order);

        // A shape is drawn behind the characters to begin with: "Behind" goes behind it all the same.
        scene.Editor.PutLimb(scene.Panel, 0, BodyPart.LeftArm, inFront: false);
        Assert.Equal([AnnasFarArm, Box, Anna], scene.Order);
        scene.Editor.PutLimbBack(scene.Panel, 0, BodyPart.LeftArm);
        Assert.Null(scene.Current.Stack);

        // And so it does by name.
        var box = Assert.Single(scene.Editor.LimbNeighbours(scene.Panel, 0, BodyPart.LeftArm));
        Assert.Equal(("the shape", true, false), (box.Name, box.IsInFront, box.IsBehind));
        scene.Editor.PutLimbNextTo(scene.Panel, 0, BodyPart.LeftArm, box, inFront: false);

        Assert.Equal([AnnasFarArm, Box, Anna], scene.Order);
        Assert.Equal(ElementLayer.Background, scene.Current.Elements[0].Layer);
    }

    [Fact]
    public void An_arm_put_behind_stays_in_front_of_the_scenery()
    {
        var anna = Named("Anna");
        var scene = NewScene([anna], [Standing(anna, 40, 82, ViewAngle.Profile, left: new Point2D(56, 50))], [BoxAt(new Rect2D(50, 12, 58, 76), layer: ElementLayer.Background)]);

        scene.Editor.PutLimb(scene.Panel, 0, BodyPart.LeftArm, inFront: false);

        Assert.Equal([Box, AnnasFarArm, Anna], scene.Order);
    }

    [Fact]
    public void Two_characters_arms_interleave_for_a_hug()
    {
        var scene = Hug(Named("Anna"), Named("Ben"));

        HugEachOther(scene);

        Assert.Equal([Ben with { Part = BodyPart.LeftArm }, Anna, Ben, AnnasNearArm, Ben with { Part = BodyPart.RightArm }], scene.Order);
        // Moving one of them moves all of them.
        var before = scene.Editor.CharacterBounds(scene.Current.CharacterInstances[0]);
        scene.Editor.BeginMoveCharacter(scene.Panel, 0);
        scene.Editor.UpdateMoveCharacter(scene.Panel, 0, 5, 0, 0);
        scene.Editor.EndGesture(commit: true);
        Assert.Equal(before.Left + 5, scene.Editor.CharacterBounds(scene.Current.CharacterInstances[0]).Left, 3);
        Assert.Equal(5, scene.Order.Count);
    }

    /// <summary>Anna faces right and Ben left, chest to chest, each reaching round the other.</summary>
    private static Scene Hug(CharacterDefinition anna, CharacterDefinition ben) => NewScene([anna, ben],
        [
            Standing(anna, 52, 84, ViewAngle.Profile, left: new Point2D(67, 40), right: new Point2D(68, 47)),
            Standing(ben, 64, 84, ViewAngle.Profile, mirrored: true, left: new Point2D(49, 42), right: new Point2D(48, 50))
        ], []);

    private static void HugEachOther(Scene scene)
    {
        scene.Editor.PutLimb(scene.Panel, 0, BodyPart.RightArm, inFront: true);
        scene.Editor.PutLimb(scene.Panel, 1, BodyPart.LeftArm, inFront: false);
        scene.Editor.PutLimb(scene.Panel, 1, BodyPart.RightArm, inFront: true);
    }

    [Fact]
    public void The_limb_under_the_pointer_is_found_and_what_it_touches_is_named()
    {
        var scene = Holding();
        var hand = scene.Editor.LimbHandles(scene.Current.CharacterInstances[0]).Single(h => h.Limb == Limb.RightArm).Point;

        Assert.Equal(BodyPart.RightArm, scene.Editor.LimbAt(scene.Panel, 0, hand));
        Assert.Null(scene.Editor.LimbAt(scene.Panel, 0, new Point2D(38, 45))); // her back
        Assert.Equal("the shape", Assert.Single(scene.Editor.LimbNeighbours(scene.Panel, 0, BodyPart.RightArm)).Name);
        Assert.Empty(scene.Editor.LimbNeighbours(scene.Panel, 0, BodyPart.RightLeg));
    }

    [Fact]
    public void Rows_are_named_by_where_the_limbs_are_on_the_page()
    {
        var scene = Holding();
        scene.Editor.SelectCharacter(scene.Panel, 0);

        scene.Editor.SetCharacterView(scene.Panel, 0, ViewAngle.Front);
        Assert.Equal([(BodyPart.RightArm, "Arm on the left"), (BodyPart.LeftArm, "Arm on the right")], scene.Editor.LimbRows.Select(r => (r.Part, r.Label)));
        scene.Editor.FlipCharacter(scene.Panel, 0);
        Assert.Equal([(BodyPart.LeftArm, "Arm on the left"), (BodyPart.RightArm, "Arm on the right")], scene.Editor.LimbRows.Select(r => (r.Part, r.Label)));

        scene.Editor.ShowAllLimbs = true;
        Assert.Equal(5, scene.Editor.LimbRows.Count);
    }

    [Fact]
    public void A_creature_offers_only_the_limbs_it_has()
    {
        var blob = Creature("Blob"); // legs, no arms, all one body
        var scene = NewScene([blob], [Standing(blob, 40, 82, ViewAngle.Front)], []);
        scene.Editor.SelectCharacter(scene.Panel, 0);

        Assert.Empty(scene.Editor.LimbRows);
        Assert.True(scene.Editor.HasLimbRows);
        scene.Editor.ShowAllLimbs = true;
        Assert.Equal([BodyPart.RightLeg, BodyPart.LeftLeg], scene.Editor.LimbRows.Select(r => r.Part));
    }

    [Fact]
    public void The_layers_pane_lists_a_lifted_arm_moves_it_and_puts_it_back()
    {
        var scene = Holding();
        scene.Editor.SelectCharacter(scene.Panel, 0);
        scene.Row("Near arm").PutInFront.Execute(null);
        var arm = scene.Layers.Rows.Single(r => r.IsLimb);
        Assert.Equal(("Near arm", "Anna"), (arm.Label, arm.Detail));

        // Picking the arm selects the character on the page; the pane is about the arm.
        scene.Layers.Pick(arm, additive: false);
        Assert.True(scene.Editor.HasSelectedCharacter);
        Assert.True(arm.IsSelected);
        Assert.False(scene.Layers.Rows.Single(r => r.Kind == LayerRowKind.Character && !r.IsLimb).IsSelected);
        scene.Layers.BringToFrontCommand.Execute(null);
        Assert.Equal(AnnasNearArm, scene.Order[^1]);

        // Dragged down to just above the box.
        arm = scene.Layers.Rows.Single(r => r.IsLimb);
        Assert.True(arm.IsSelected);
        Assert.True(scene.Layers.BeginDrag(arm));
        scene.Layers.DragOver(scene.Layers.Rows.IndexOf(scene.Layers.Rows.Single(r => r.Kind == LayerRowKind.Element)));
        scene.Layers.Drop();
        Assert.Equal([Anna, Box, AnnasNearArm, new StackItem(StackKind.Bubble, 0)], scene.Order);

        scene.Layers.Rows.Single(r => r.IsLimb).PutBackCommand!.Execute(null);
        Assert.DoesNotContain(scene.Layers.Rows, r => r.IsLimb);
        Assert.True(scene.Layers.Rows.Single(r => r.Kind == LayerRowKind.Character).IsSelected);
    }

    [Fact]
    public void Copies_of_a_character_holding_something_hold_it_too()
    {
        var scene = Holding();
        scene.Editor.PutLimb(scene.Panel, 0, BodyPart.RightArm, inFront: true);
        scene.Editor.SelectCharacter(scene.Panel, 0);
        scene.Editor.ToggleSelect(scene.Panel, elementIndex: 0);

        Assert.True(scene.Editor.Duplicate());

        var held = new[] { Anna, Box, AnnasNearArm };
        var copies = held.Select(item => item with { Index = 1 });
        Assert.Equal([.. held, .. copies, new StackItem(StackKind.Bubble, 0)], scene.Order);

        // And an Alt+drag of the character alone keeps its arms as they were.
        scene.Editor.SelectCharacter(scene.Panel, 0);
        Assert.Equal(2, scene.Editor.BeginDuplicateCharacter(scene.Panel, 0));
        Assert.Contains(AnnasNearArm with { Index = 2 }, scene.Order);
        scene.Editor.EndGesture(commit: false);
        Assert.Equal(7, scene.Order.Count);
    }

    [Fact]
    public void Deleting_the_character_takes_its_lifted_arm_too()
    {
        var scene = Holding();
        scene.Editor.PutLimb(scene.Panel, 0, BodyPart.RightArm, inFront: true);

        scene.Editor.DeleteCharacter(scene.Panel, 0);

        Assert.Equal([Box, new StackItem(StackKind.Bubble, 0)], scene.Order);
    }

    // ---------------------------------------------------------------- looking at it

    /// <summary>Writes a contact sheet of boxes held and people hugged, bare, dressed and built from shapes (only when STANLEY_UI_SNAPSHOTS is set), so the joints can be eyeballed.</summary>
    [Fact]
    public void Snapshot()
    {
        if (Environment.GetEnvironmentVariable("STANLEY_UI_SNAPSHOTS") is not { Length: > 0 } dir)
            return;
        CharacterDefinition[] cast =
        [
            Named("Bare"), Dressed("Hoodie", "top/hoodie", "bottom/jeans", "hairTop/spiky", "shoes/sneakers"), Dressed("Coat", "top/t-shirt", "bottom/skirt", "outer/jacket"),
            Creature("Hero"), Creature("Robot"), Creature("Head-on-legs")
        ];
        var pages = new List<(string, Func<CharacterDefinition, Scene>)>
        {
            ("side box", c => Lift(Holding(c), (0, BodyPart.RightArm, true))),
            ("side untouched", c => Holding(c)),
            ("hug", c => { var s = Hug(c, c with { Id = CharacterId.New() }); HugEachOther(s); return s; }),
            ("front box", c => Lift(FrontBox(c), (0, BodyPart.RightArm, true), (0, BodyPart.LeftArm, true))),
            ("arms behind", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Front, left: new Point2D(52, 55), right: new Point2D(48, 55))], []), (0, BodyPart.RightArm, false), (0, BodyPart.LeftArm, false))),
            ("box over shoulder", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Profile, right: new Point2D(66, 40))], [BoxAt(new Rect2D(42, 26, 9, 16))]), (0, BodyPart.RightArm, true))),
            ("far arm front", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Profile, left: new Point2D(66, 45))], []), (0, BodyPart.LeftArm, true))),
            ("legs front", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Front)], []), (0, BodyPart.RightLeg, true))),
            ("near leg side", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Profile)], []), (0, BodyPart.RightLeg, true))),
            ("head behind", c => Lift(NewScene([c], [Standing(c, 50, 82, ViewAngle.Front)], []), (0, BodyPart.Head, false))),
        };
        const float scale = 3.4f;
        using var bitmap = new SKBitmap((int)(100 * scale) * cast.Length, (int)(80 * scale) * pages.Count);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        for (var row = 0; row < pages.Count; row++)
        {
            for (var column = 0; column < cast.Length; column++)
            {
                var scene = pages[row].Item2(cast[column]);
                canvas.Save();
                canvas.Translate(column * (int)(100 * scale), row * (int)(80 * scale));
                canvas.Scale(scale);
                canvas.Translate(-10, -10);
                PageRenderer.DrawPanels(canvas, [scene.Current], scene.Editor.CharacterSnapshot);
                canvas.Restore();
            }
        }
        Directory.CreateDirectory(dir);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(dir, "limb-layers.png"), data.ToArray());
    }

    private static Scene FrontBox(CharacterDefinition character) =>
        NewScene([character], [Standing(character, 50, 82, ViewAngle.Front, left: new Point2D(57, 53), right: new Point2D(43, 53))], [BoxAt(new Rect2D(40, 46, 20, 14))]);

    private static Scene Lift(Scene scene, params (int Character, BodyPart Part, bool InFront)[] limbs)
    {
        foreach (var (character, part, inFront) in limbs)
            scene.Editor.PutLimb(scene.Panel, character, part, inFront);
        return scene;
    }

    [Fact]
    public void An_arm_goes_in_front_of_or_behind_a_3D_box_as_well()
    {
        var anna = Named("Anna");
        var box = new SolidElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(46, 42, 20, 18), SolidKind.Box, SolidView.AboveRight,
            new ShapeStyle(ColorValue.FromHex("#000000"), ColorValue.FromHex("#c89058"), 0.5));
        var scene = NewScene([anna], [Standing(anna, 40, 82, ViewAngle.Profile, left: new Point2D(56, 50), right: new Point2D(58, 52))], [box]);
        scene.Editor.SelectCharacter(scene.Panel, 0);

        scene.Row("Near arm").PutInFront.Execute(null);

        Assert.Equal([Anna, Box, AnnasNearArm], scene.Order);
        scene.Row("Far arm").PutBehind.Execute(null);
        Assert.True(scene.Row("Near arm").IsInFront);
    }
}

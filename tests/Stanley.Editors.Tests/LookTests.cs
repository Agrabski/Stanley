using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.StickerLibrary;

namespace Stanley.Editors.Tests;

public sealed class LookTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-look-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private static (EditorSession Session, CharacterEditorViewModel Editor) NewCharacter()
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        var created = session.Characters.CreateCharacter();
        return (session, session.Characters.Items.Single(i => i.Id == created.Id).Editor);
    }

    private static StickerChoice Choice(CharacterEditorViewModel editor, string slot, string name) =>
        editor.Gallery(slot).Choices.Single(c => c.Label == name);

    [Fact]
    public void The_Text_button_wears_a_text_print_and_selects_it_to_type_over()
    {
        var (_, editor) = NewCharacter();
        var raised = false;
        editor.TextPrintWorn += (_, _) => raised = true;

        editor.Gallery(StickerSlots.Print).WearText!.Execute(TextPrints.DefaultText);

        var print = editor.SelectedSticker!;
        Assert.True(print.HasText);
        Assert.Equal(StickerSlots.Print, print.Sticker.Slot);
        Assert.Contains(print.Id, editor.Working.Stickers[StickerSlots.Print]);
        Assert.True(editor.SelectedIsTextPrint);
        Assert.False(editor.HasDrawnArt);
        Assert.Equal("HELLO", editor.SelectedText);
        Assert.True(raised);
    }

    [Fact]
    public void Typing_over_a_text_print_renames_it_and_is_one_undo_step()
    {
        var (session, editor) = NewCharacter();
        editor.Gallery(StickerSlots.Print).WearText!.Execute(TextPrints.DefaultText);

        editor.SelectedText = "SKATE \U0001F6F9";

        Assert.Equal("SKATE \U0001F6F9", editor.SelectedText);
        Assert.Equal("SKATE \U0001F6F9", editor.SelectedStickerName);
        session.Workspace.History.Undo();
        Assert.Equal("HELLO", editor.SelectedText);
    }

    [Fact]
    public void An_emoji_button_adds_to_the_text_and_bold_toggles()
    {
        var (_, editor) = NewCharacter();
        editor.Gallery(StickerSlots.Print).WearText!.Execute(TextPrints.DefaultText);

        editor.InsertEmojiCommand.Execute("\U0001F480");
        editor.SelectedTextBold = false;

        Assert.Equal("HELLO\U0001F480", editor.SelectedText);
        Assert.False(TextPrints.Part(editor.SelectedSticker!.Sticker)!.Text!.Bold);
    }

    [Fact]
    public void A_symbol_and_a_text_print_stack_on_the_same_shirt()
    {
        var (_, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Print, "Skull"));
        editor.Gallery(StickerSlots.Print).WearText!.Execute(TextPrints.DefaultText);

        Assert.Equal(2, editor.Working.Stickers[StickerSlots.Print].Count);
        Assert.Contains(editor.ClothesGalleries, g => g.Info.Name == StickerSlots.Print);
        Assert.Null(editor.Gallery(StickerSlots.Top).WearText); // only prints offer typed text
    }

    [Fact]
    public void Each_click_on_a_print_puts_on_another_copy_a_step_clear_of_the_last()
    {
        var (_, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));

        for (var i = 0; i < 3; i++)
            editor.WearCommand.Execute(Choice(editor, StickerSlots.Print, "Skull"));

        var skulls = editor.Working.Stickers[StickerSlots.Print].Select(id => editor.Working.Wardrobe.Find(id)!.Sticker).ToList();
        Assert.Equal(3, skulls.Count);
        Assert.Equal(3, skulls.Select(s => s.Id).Distinct().Count());
        Assert.Equal(3, skulls.Select(s => s.Parts[0].Art!.Offset ?? default).Distinct().Count());
        Assert.Equal(skulls[^1].Id, editor.SelectedStickerId); // the new one, ready to drag
        var entry = Assert.Single(editor.Gallery(StickerSlots.Print).Choices, c => c.Label == "Skull"); // offered once, however many are worn
        Assert.True(entry.IsWorn);
    }

    [Fact]
    public void A_worn_text_print_clicked_in_the_gallery_or_duplicated_adds_another()
    {
        var (_, editor) = NewCharacter();
        editor.Gallery(StickerSlots.Print).WearText!.Execute("HELLO");
        var first = editor.SelectedStickerId;

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Print, "HELLO"));
        Assert.True(editor.CanDuplicateSelected);
        editor.DuplicateSelectedCommand.Execute(null);

        var worn = editor.Working.Stickers[StickerSlots.Print];
        Assert.Equal(3, worn.Count);
        Assert.Contains(first!.Value, worn);
        Assert.All(worn, id => Assert.Equal("HELLO", editor.Working.Wardrobe.Find(id)!.Sticker.Name));
        Assert.Equal(worn[^1], editor.SelectedStickerId);
    }

    [Fact]
    public void Gloves_still_come_off_with_a_second_click_and_a_T_shirt_has_no_Duplicate()
    {
        var (_, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Accessory, "Gloves"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Accessory, "Gloves"));
        Assert.True(!editor.Working.Stickers.TryGetValue(StickerSlots.Accessory, out var accessories) || accessories.Count == 0);

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        editor.SelectSticker(editor.Working.Stickers[StickerSlots.Top][0]);
        Assert.False(editor.CanDuplicateSelected);
        Assert.False(editor.DuplicateSelectedCommand.CanExecute(null));
    }

    [Fact]
    public void Animal_ears_and_a_tail_are_one_click_each_and_follow_the_hair_until_given_their_own_colour()
    {
        var (session, editor) = NewCharacter();
        Assert.Contains(editor.AccessoryGalleries, g => g.Label == "Ears");
        Assert.Contains(editor.AccessoryGalleries, g => g.Label == "Tail");
        Assert.True(Choice(editor, StickerSlots.Ears, "Rabbit ears").Closeup);
        Assert.False(Choice(editor, StickerSlots.Tail, "Fox tail").Closeup); // a tail needs the whole character
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Ears, "Cat ears"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Tail, "Cat tail"));
        var black = ColorValue.FromHex("#101010");
        editor.ColorEditors.Single(e => e.Slot == StickerSlots.Hair).SetColor.Execute(new ColorSwatchChoice(StickerSlots.Hair, "Custom", black));
        Assert.Equal(black, CharacterLooks.Resolve(editor.Working).Colors[StickerSlots.Tail]);

        // The Sticker tab colours just the tail, whichever tail it is, and gives it back to the hair.
        editor.SelectSticker(editor.Working.Stickers[StickerSlots.Tail][0]);
        Assert.Equal(("Colour", "Same as hair"), (editor.SelectedColorGroupLabel, editor.FollowLabel));
        Assert.False(editor.CanFollowHair);
        Assert.False(editor.HasSelectedStickerStyles); // its variants go with the face
        var white = ColorValue.FromHex("#f2f2f2");
        editor.SelectedColorEditor!.SetColor.Execute(new ColorSwatchChoice(editor.SelectedColorEditor.Slot, "Custom", white));
        var look = CharacterLooks.Resolve(editor.Working);
        Assert.Equal((white, black), (look.Colors[StickerSlots.Tail], look.Colors[StickerSlots.Ears]));
        Assert.Contains(editor.ColorEditors, e => e.Label == "Tail");
        editor.SameAsHairCommand.Execute(null);
        Assert.Equal(black, CharacterLooks.Resolve(editor.Working).Colors[StickerSlots.Tail]);
        Assert.DoesNotContain(StickerSlots.Tail, editor.Working.ColorSlots.Keys);
    }

    [Fact]
    public void The_starter_library_is_all_valid_stickers_in_known_slots()
    {
        Assert.NotEmpty(StickerLibrary.StickerLibrary.All);
        foreach (var item in StickerLibrary.StickerLibrary.All)
        {
            Assert.Contains(StickerSlots.All, s => s.Name == item.Slot);
            Assert.NotEmpty(item.Asset.Sticker.Parts);
            Assert.All(item.Asset.Sticker.Parts, p => Assert.True(p.Cover is not null ^ p.Art is not null, $"{item.Key}/{p.Name}: exactly one of cover or art"));
            Assert.All(item.Asset.Sticker.Parts.Where(p => p.Cover is not null), p => Assert.True(item.Asset.Sticker.Colors.ContainsKey(p.Cover!.Color), $"{item.Key}: a default for {p.Cover!.Color}"));
        }
        Assert.Contains(StickerLibrary.StickerLibrary.ForSlot(StickerSlots.Top), s => s.Key == "top/t-shirt");
    }

    [Fact]
    public void Every_drawn_library_sticker_has_clean_front_and_side_art_for_every_variant_and_part()
    {
        var drawn = StickerLibrary.StickerLibrary.All.Where(s => s.Asset.HasArt).ToList();
        Assert.Contains(drawn, s => s.Slot == StickerSlots.Hair);
        Assert.Contains(drawn, s => s.Slot == StickerSlots.Eyes);
        foreach (var item in drawn)
        {
            foreach (var variant in item.Asset.Sticker.Variants)
            {
                var parts = item.Asset.Sticker.Parts.Where(p => p.Art is not null && p.AppliesTo(variant)).ToList();
                var drawnSomewhere = new HashSet<string>();
                foreach (var view in new[] { ViewAngle.Front, ViewAngle.Profile })
                {
                    var file = item.Asset.ArtFor(variant, view);
                    Assert.True(file is not null, $"{item.Key}: {variant} {view}");
                    var art = Stanley.Rendering.StickerSvg.Parse(file!);
                    Assert.True(art is not null, $"{item.Key}: {variant} {view} parses");
                    Assert.Empty(art!.Report);
                    Assert.Equal(StickerSlots.Get(item.Slot).Name, art.Slot);
                    foreach (var part in parts)
                    {
                        if (art.Part(part.Name).Count > 0)
                            drawnSomewhere.Add(part.Name);
                        // A part in every variant is drawn in both views (the back of the hair may be hidden from the front);
                        // one in only some (a cap's brim behind the head) may be drawn in just the view that shows it.
                        else if (part.Variants is null)
                            Assert.True(part.Depth == PartDepth.Back && view == ViewAngle.Front, $"{item.Key}: {variant} {view} draws {part.Name}");
                    }
                }
                foreach (var part in parts)
                    Assert.True(drawnSomewhere.Contains(part.Name), $"{item.Key}: {variant} draws {part.Name} in some view");
            }
        }
    }

    [Fact]
    public void Every_library_face_draws_the_whole_expression_vocabulary()
    {
        // So every expression preset shows as itself on any library face - a Skeptical
        // "doubtful" mouth (#153) and a Sinister grin (#152) included, not the neutral one a
        // missing variant falls back to.
        // The blush and the tongue aren't in the library: every face has them built in.
        Assert.All([Stanley.Rendering.Blush.Sticker, Stanley.Rendering.Tongue.Sticker], builtIn => Assert.Empty(ExpressionPresets.MissingVariants(builtIn.Sticker)));
        foreach (var slot in ExpressionPresets.FaceSlots.Where(s => s is not (StickerSlots.Cheeks or StickerSlots.Tongue)))
        {
            var faces = StickerLibrary.StickerLibrary.ForSlot(slot).ToList();
            Assert.NotEmpty(faces);
            Assert.All(faces, face => Assert.Empty(ExpressionPresets.MissingVariants(face.Asset.Sticker)));
        }
    }

    [Fact]
    public void Every_library_mouth_draws_the_sinister_grin_front_and_side()
    {
        // Sinister (#152) has a mouth of its own: it's declared, and drawn for both views, on all of them.
        var mouths = StickerLibrary.StickerLibrary.ForSlot(StickerSlots.Mouth).ToList();
        Assert.NotEmpty(mouths);
        foreach (var mouth in mouths)
        {
            Assert.Contains("sinister", mouth.Asset.Sticker.Variants);
            Assert.Equal([ViewAngle.Front, ViewAngle.Profile], mouth.Asset.DrawnViews("sinister"));
        }
    }

    [Fact]
    public void A_library_sticker_is_worn_as_a_fresh_copy_marked_as_coming_from_the_library()
    {
        var item = StickerLibrary.StickerLibrary.Find("top/t-shirt")!;
        var (a, b) = (item.Instantiate(), item.Instantiate());

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal("library:top/t-shirt", a.Sticker.Source);
        Assert.Same(item, StickerLibrary.StickerLibrary.SourceOf(a.Sticker));
    }

    [Fact]
    public void Picking_from_a_gallery_wears_it_in_one_undo_step_and_the_gallery_then_offers_the_worn_copy()
    {
        var (session, editor) = NewCharacter();
        var tee = Choice(editor, StickerSlots.Top, "T-shirt");
        Assert.NotNull(tee.Library);
        Assert.Equal("None", editor.Gallery(StickerSlots.Top).Current);

        editor.WearCommand.Execute(tee);

        var gallery = editor.Gallery(StickerSlots.Top);
        Assert.Equal("T-shirt", gallery.Current);
        var worn = gallery.Choices.Single(c => c.Label == "T-shirt");
        Assert.True(worn.IsWorn);
        Assert.Null(worn.Library); // the wardrobe's copy, not the library's again
        Assert.Contains(editor.ColorEditors, e => e.Slot == "top");

        session.Workspace.History.Undo();
        Assert.Equal("None", editor.Gallery(StickerSlots.Top).Current);
        Assert.DoesNotContain(editor.Working.Wardrobe.Stickers.Values, a => a.Sticker.Slot == StickerSlots.Top);
    }

    [Fact]
    public void A_click_puts_it_on_over_what_the_slot_holds_selected_to_reorder_in_one_undo_step()
    {
        var (session, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        var tee = editor.Working.Stickers[StickerSlots.Top].Single();

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Shirt"));

        var top = editor.Working.Stickers[StickerSlots.Top];
        Assert.Equal(2, top.Count);
        Assert.Equal(tee, top[0]); // still on, underneath
        Assert.Equal("Shirt", editor.Working.Wardrobe.Find(top[1])!.Sticker.Name);
        Assert.Equal(top[1], editor.SelectedStickerId); // the new one, for the Sticker tab's Forward and Back
        Assert.True(editor.MoveSelectedDownCommand.CanExecute(null));
        Assert.Equal("T-shirt, Shirt", editor.Gallery(StickerSlots.Top).Current);
        Assert.All(editor.Gallery(StickerSlots.Top).Choices.Where(c => c.Label is "T-shirt" or "Shirt"), c => Assert.True(c.IsWorn));

        editor.MoveSelectedDownCommand.Execute(null);
        Assert.Equal([top[1], tee], editor.Working.Stickers[StickerSlots.Top]);

        session.Workspace.History.Undo();
        session.Workspace.History.Undo();
        Assert.Equal([tee], editor.Working.Stickers[StickerSlots.Top]);
    }

    [Fact]
    public void A_click_on_a_worn_item_takes_just_that_one_off_in_one_undo_step()
    {
        var (session, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Shirt"));
        var (tee, shirt) = (editor.Working.Stickers[StickerSlots.Top][0], editor.Working.Stickers[StickerSlots.Top][1]);
        Assert.Contains("take it off", Choice(editor, StickerSlots.Top, "Shirt").Tip);

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Shirt"));

        Assert.Equal([tee], editor.Working.Stickers[StickerSlots.Top]);
        Assert.NotNull(editor.Working.Wardrobe.Find(shirt)); // off, not thrown away
        Assert.Null(editor.SelectedStickerId);
        Assert.False(Choice(editor, StickerSlots.Top, "Shirt").IsWorn);

        session.Workspace.History.Undo();
        Assert.Equal([tee, shirt], editor.Working.Stickers[StickerSlots.Top]);
    }

    [Fact]
    public void A_tooltip_says_what_a_click_will_do_so_layering_is_no_surprise()
    {
        var (_, editor) = NewCharacter();

        // Nothing on in the slot: a click just puts it on, and None is the chosen one.
        Assert.Equal("T-shirt - from the starter library; click to put it on", Choice(editor, StickerSlots.Top, "T-shirt").Tip);
        Assert.Equal("Nothing on in this slot", Choice(editor, StickerSlots.Top, "None").Tip);

        // Something on: the worn one says it comes off, the rest say they go on over it.
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        Assert.Equal("T-shirt - wearing it; click to take it off", Choice(editor, StickerSlots.Top, "T-shirt").Tip);
        Assert.Equal("Hoodie - from the starter library; click to put it on over T-shirt", Choice(editor, StickerSlots.Top, "Hoodie").Tip);
        Assert.Equal("Take off everything in this slot", Choice(editor, StickerSlots.Top, "None").Tip);

        // Several layers: all of them are named, bottom to top.
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Hoodie"));
        Assert.Equal("Shirt - from the starter library; click to put it on over T-shirt, Hoodie", Choice(editor, StickerSlots.Top, "Shirt").Tip);

        // Taken off, one of the character's own is just on offer again.
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        Assert.Equal("T-shirt - click to put it on over Hoodie", Choice(editor, StickerSlots.Top, "T-shirt").Tip);
    }

    [Fact]
    public void A_print_says_another_copy_goes_on_rather_than_going_over_anything()
    {
        var (_, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Print, "Skull"));

        Assert.Contains("click for another", Choice(editor, StickerSlots.Print, "Skull").Tip);
        Assert.DoesNotContain(" over ", Choice(editor, StickerSlots.Print, "Heart").Tip);
    }

    [Fact]
    public void Face_slots_add_too_and_None_takes_everything_in_the_slot_off()
    {
        var (session, editor) = NewCharacter();
        var dots = editor.Working.Stickers[StickerSlots.Eyes].Single();

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Eyes, "Round"));

        var eyes = editor.Working.Stickers[StickerSlots.Eyes];
        Assert.Equal(2, eyes.Count);
        Assert.Equal(dots, eyes[0]);
        Assert.Equal(eyes[1], editor.SelectedStickerId);

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Eyes, "None"));
        Assert.Empty(editor.Working.Stickers[StickerSlots.Eyes]);
        Assert.Equal("None", editor.Gallery(StickerSlots.Eyes).Current);

        session.Workspace.History.Undo();
        Assert.Equal(2, editor.Working.Stickers[StickerSlots.Eyes].Count);
    }

    [Fact]
    public void In_a_named_look_a_click_adds_to_what_the_look_wears()
    {
        var (_, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        editor.NewLookCommand.Execute(null);

        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Hoodie"));

        Assert.Equal(["T-shirt", "Hoodie"], editor.LookWorking.Stickers[StickerSlots.Top].Select(id => editor.Working.Wardrobe.Find(id)!.Sticker.Name));
        Assert.Single(editor.Working.Stickers[StickerSlots.Top]); // the default look is as it was
    }

    [Fact]
    public void A_new_character_starts_with_the_default_face_on()
    {
        var (_, editor) = NewCharacter();

        var worn = CharacterLooks.Resolve(editor.Working).Stickers.Select(w => w.Asset.Sticker.Source).ToList();
        Assert.Equal(StickerLibrary.StickerLibrary.DefaultFace.Select(k => StickerLibrary.StickerLibrary.SourcePrefix + k).Order(), worn.Order());
        Assert.Equal("Dots", editor.Gallery(StickerSlots.Eyes).Current);
    }

    [Fact]
    public void Every_choice_is_previewed_on_the_character_wearing_it()
    {
        var (_, editor) = NewCharacter();
        editor.SetBody(BodyPresets.Shape(BodyPreset.Heavy));

        var jeans = Choice(editor, StickerSlots.Bottom, "Jeans");

        Assert.Equal(editor.Working.Body, jeans.Preview.Body);
        Assert.Contains(CharacterLooks.Resolve(jeans.Preview).Stickers, w => w.Asset.Sticker.Name == "Jeans");
        Assert.DoesNotContain(CharacterLooks.Resolve(Choice(editor, StickerSlots.Bottom, "None").Preview).Stickers, w => w.Slot == StickerSlots.Bottom);
    }

    [Fact]
    public void A_colour_swatch_recolours_the_slot_as_one_undo_step()
    {
        var (session, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        var red = top.Swatches.Single(s => s.Name == "Red");

        top.SetColor.Execute(red);

        Assert.Equal(red.Color, editor.ColorEditors.Single(e => e.Slot == "top").Color);
        session.Workspace.History.Undo();
        Assert.NotEqual(red.Color, editor.ColorEditors.Single(e => e.Slot == "top").Color);
    }

    [Fact]
    public void The_sticker_tab_lengthens_a_selected_garment_in_one_undo_step_per_drag()
    {
        var (session, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        var id = editor.Working.Stickers[StickerSlots.Top].Single();
        editor.SelectSticker(id);
        Assert.True(editor.HasSelectedSticker && editor.HasLength && editor.HasSleeves);
        var sleeves = editor.SelectedSleeves;

        editor.BeginSliderDrag();
        editor.SelectedSleeves = 60;
        editor.SelectedSleeves = 100;
        editor.EndSliderDrag();

        Assert.Equal(100, editor.SelectedSleeves);
        Assert.Null(editor.Working.Wardrobe.Find(id)!.Sticker.Source); // now the user's own
        session.Workspace.History.Undo();
        Assert.Equal(sleeves, editor.SelectedSleeves);
        Assert.True(editor.TakeOffSelectedCommand.CanExecute(null));
    }

    [Fact]
    public void Saving_keeps_what_is_worn_and_drops_library_things_only_tried_on()
    {
        var (session, editor) = NewCharacter();
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "T-shirt")); // off again: only tried on
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Top, "Hoodie"));
        editor.WearCommand.Execute(Choice(editor, StickerSlots.Bottom, "Jeans"));

        var folder = ComicProject.CreateNew().SaveAs(_root, session.Navigator.Snapshot(), null, session.Characters.Snapshot());
        var saved = ComicProject.Open(folder).Characters.Single();

        Assert.Equal(["Dots", "Hoodie", "Jeans", "Simple", "Thin"], saved.Wardrobe.Stickers.Values.Select(a => a.Sticker.Name).Order());
        Assert.Equal(editor.Working.Stickers[StickerSlots.Top], saved.Stickers[StickerSlots.Top]);
        Assert.Equal(5, Directory.GetDirectories(Path.Combine(Directory.GetDirectories(Path.Combine(folder, "characters")).Single(), "stickers")).Length);
    }
}

public sealed class FabricEditingTests
{
    private static (EditorSession Session, CharacterEditorViewModel Editor) Dressed(params string[] items)
    {
        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew());
        var created = session.Characters.CreateCharacter();
        var editor = session.Characters.Items.Single(i => i.Id == created.Id).Editor;
        foreach (var name in items)
        {
            var slot = StickerLibrary.StickerLibrary.All.Single(s => s.Name == name).Slot;
            editor.WearCommand.Execute(editor.Gallery(slot).Choices.Single(c => c.Label == name));
        }
        return (session, editor);
    }

    [Fact]
    public void Jeans_come_in_denim_and_picking_a_pattern_is_one_undo_step()
    {
        var (session, editor) = Dressed("Jeans", "T-shirt");
        var bottom = editor.ColorEditors.Single(e => e.Slot == "bottom");
        Assert.Equal(TextureKind.Denim, bottom.Fabric?.Texture?.Kind);

        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        top.SetPattern.Execute(top.PatternChoices.Single(c => c.Label == "Stripes"));

        Assert.Same(top, editor.ColorEditors.Single(e => e.Slot == "top")); // the same editor, so its dropdown stays open
        Assert.Equal(PatternKind.Stripes, top.Fabric?.Pattern?.Kind);
        Assert.True(top.PatternChoices.Single(c => c.Label == "Stripes").IsCurrent);
        session.Workspace.History.Undo();
        Assert.Null(top.Fabric);
    }

    [Fact]
    public void A_pattern_colour_and_a_size_drag_each_make_one_undo_step_and_the_pattern_survives_a_change_of_top()
    {
        var (session, editor) = Dressed("T-shirt");
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        top.SetPattern.Execute(top.PatternChoices.Single(c => c.Label == "Dots"));
        top.SetPatternColor.Execute(top.PatternSwatches.Single(s => s.Name == "Yellow"));

        top.BeginDrag();
        top.PatternSize = 8;
        top.PatternSize = 12;
        top.EndDrag();

        Assert.Equal(12, top.PatternSize);
        Assert.Equal(ColorValue.FromHex("#f1c40f"), top.Fabric!.Pattern!.Colors[0]);
        session.Workspace.History.Undo();
        Assert.Equal(PatternFill.DefaultSize * 100, top.PatternSize);

        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.Single(c => c.Label == "Hoodie"));
        Assert.Equal(PatternKind.Dots, editor.ColorEditors.Single(e => e.Slot == "top").Fabric?.Pattern?.Kind);
    }

    [Fact]
    public void Plain_denim_can_be_asked_for_and_skin_has_no_fabric()
    {
        var (_, editor) = Dressed("Jeans");
        var bottom = editor.ColorEditors.Single(e => e.Slot == "bottom");

        bottom.SetTexture.Execute(bottom.TextureChoices.Single(c => c.Label == "None"));

        Assert.Null(bottom.Fabric);
        Assert.False(editor.ColorEditors.Single(e => e.Slot == "skin").CanHaveFabric);
    }

    [Fact]
    public void A_library_tile_is_copied_in_when_picked_as_one_undo_step()
    {
        var (session, editor) = Dressed("T-shirt");
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        var floral = top.PatternChoices.Single(c => c.Label == "Floral");

        top.SetPattern.Execute(floral);

        Assert.Equal(PatternKind.Tile, top.Fabric?.Pattern?.Kind);
        Assert.Equal("floral.svg", top.Fabric?.Pattern?.Tile);
        Assert.True(editor.Working.Wardrobe.Tiles.ContainsKey("floral.svg"));
        Assert.True(top.PatternChoices.Single(c => c.Label == "Floral").IsCurrent);
        session.Workspace.History.Undo();
        Assert.Null(top.Fabric);
        Assert.Empty(editor.Working.Wardrobe.Tiles);
    }

    [Fact]
    public void Custom_asks_the_view_for_a_file_and_an_imported_tile_is_offered_from_then_on()
    {
        var (_, editor) = Dressed("T-shirt");
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        TileImportRequest? asked = null;
        editor.TileImportRequested += (_, request) => asked = request;

        top.SetTexture.Execute(top.TextureChoices.Single(c => c.IsCustom));
        Assert.Equal(new TileImportRequest("top", Texture: true), asked);

        const string tile = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="10" height="10" fill="#ffffff"/><circle cx="5" cy="5" r="3" fill="#808080" filter="url(#x)"/></svg>""";
        Assert.True(editor.ImportTile("top", "My Burlap.svg", ArtFile.Svg(tile), texture: true));

        Assert.Equal("texture-my-burlap.svg", top.Fabric?.Texture?.Tile);
        Assert.Equal(TextureKind.Tile, top.Fabric?.Texture?.Kind);
        Assert.Contains(top.TextureChoices, c => c.Label == "My burlap" && c.IsCurrent);
        Assert.DoesNotContain(top.PatternChoices, c => c.Label == "My burlap");
        Assert.Contains("filter", editor.Hint, StringComparison.Ordinal); // what wasn't drawn is reported

        Assert.False(editor.ImportTile("top", "broken.png", ArtFile.Png([1, 2, 3]), texture: false));
        Assert.Contains("broken.png", editor.Hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Saving_drops_library_tiles_nothing_uses_but_keeps_imported_ones()
    {
        var root = Path.Combine(Path.GetTempPath(), "stanley-tiles-" + Guid.NewGuid().ToString("N"));
        try
        {
            var (session, editor) = Dressed("T-shirt");
            var top = editor.ColorEditors.Single(e => e.Slot == "top");
            top.SetPattern.Execute(top.PatternChoices.Single(c => c.Label == "Stars"));
            top.SetPattern.Execute(top.PatternChoices.Single(c => c.Label == "Hearts")); // stars only tried on
            editor.ImportTile("top", "mine.svg", ArtFile.Svg("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="5" height="5"/></svg>"""), texture: true);

            var folder = ComicProject.CreateNew().SaveAs(root, session.Navigator.Snapshot(), null, session.Characters.Snapshot());
            var saved = ComicProject.Open(folder).Characters.Single();

            Assert.Equal(["hearts.svg", "texture-mine.svg"], saved.Wardrobe.Tiles.Keys.Order());
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void A_custom_colour_picked_for_skin_applies_it_in_one_undo_step()
    {
        var (session, editor) = Dressed();
        var customColor = ColorValue.FromHex("#ff00ff");
        var originalSkin = editor.Working.Skin;

        editor.SetSkin(customColor);

        Assert.Equal(customColor, editor.Working.Skin);
        Assert.NotEqual(originalSkin, editor.Working.Skin);
        Assert.True(session.Workspace.History.CanUndo);

        session.Workspace.History.Undo();
        Assert.Equal(originalSkin, editor.Working.Skin);
    }

    [Fact]
    public void A_custom_colour_picked_for_a_slot_applies_it_in_one_undo_step()
    {
        var (session, editor) = Dressed("T-shirt");
        var customColor = ColorValue.FromHex("#00ff00");
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        var originalColor = top.Color;

        var choice = new ColorSwatchChoice("top", "Custom", customColor);
        top.SetColor.Execute(choice);

        Assert.Equal(customColor, top.Color);
        Assert.NotEqual(originalColor, top.Color);
        Assert.True(session.Workspace.History.CanUndo);

        session.Workspace.History.Undo();
        Assert.Equal(originalColor, top.Color);
    }

    [Fact]
    public void A_custom_colour_picked_for_a_pattern_applies_it_in_one_undo_step()
    {
        var (session, editor) = Dressed("T-shirt");
        var customColor = ColorValue.FromHex("#0000ff");
        var top = editor.ColorEditors.Single(e => e.Slot == "top");
        top.SetPattern.Execute(top.PatternChoices.Single(c => c.Label == "Stripes"));
        var before = top.Fabric?.Pattern?.Colors ?? []; // a fresh pattern has no colours of its own yet

        var choice = new ColorSwatchChoice("top", "Custom", customColor);
        top.SetPatternColor.Execute(choice);

        Assert.Equal(customColor, top.Fabric?.Pattern?.Colors[0]);
        session.Workspace.History.Undo();
        Assert.Equal(before, top.Fabric?.Pattern?.Colors ?? []);
        Assert.Equal(PatternKind.Stripes, top.Fabric?.Pattern?.Kind); // only the colour came off
    }
}

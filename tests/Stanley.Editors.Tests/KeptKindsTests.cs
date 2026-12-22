using SkiaSharp;
using Stanley.EditorFramework;
using Stanley.Editing;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.StickerLibrary;
using Library = Stanley.StickerLibrary.StickerLibrary;

namespace Stanley.Editors.Tests;

/// <summary>The simpler kinds in My Assets (docs/asset-packs.md §10.5): kept where the thing is, picked in any comic from the gallery for it, and shown, packed and shared like the rest.</summary>
public sealed class KeptKindsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-kept-kinds").FullName;
    private readonly MyAssetsLibrary _mine;
    private readonly List<MyAssetsWrite> _notes = [];

    public KeptKindsTests()
    {
        _mine = new MyAssetsLibrary(Path.Combine(_root, "mine"));
        _mine.Written += _notes.Add;
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private const string Logo = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100"><circle cx="50" cy="50" r="45" fill="#ff9900"/></svg>""";

    private EditorSession Comic() => PageEditorHost.CreateWorkspace(ComicProject.CreateNew(), _mine);

    private CharacterEditorViewModel NewCharacter(string name = "Bob")
    {
        var session = Comic();
        session.Characters.NewCharacterCommand.Execute(null);
        var editor = session.Characters.Items.Single().Editor;
        editor.Name = name;
        return editor;
    }

    /// <summary>What someone else gets of <paramref name="members"/>, through a file.</summary>
    private MyAssetsLibrary Sent(params AssetPackMember[] members)
    {
        var path = Path.Combine(_root, "sent.stpack");
        AssetSharing.Write(path, _mine.ToShare(members), "1.0");
        var theirs = new MyAssetsLibrary(Path.Combine(_root, "theirs"));
        var import = new AssetImport(theirs, AssetSharing.Read(path), "sent.stpack");
        Assert.All(import.Items, i => Assert.Equal(SharedItemState.New, i.State));
        Assert.Equal(members.Length, import.Add()!.Count);
        Assert.True(new AssetImport(theirs, AssetSharing.Read(path), "sent.stpack").IsNothingNew);
        return theirs;
    }

    private static void Refused(SharedAssets assets, string reason) =>
        Assert.Contains(reason, Assert.IsType<ShareFileException>(Assert.Throws<ShareFileException>(() => AssetSharing.Write(Path.Combine(Path.GetTempPath(), "never.stpack"), assets, "1.0")).InnerException).Reason, StringComparison.Ordinal);

    // ---------------------------------------------------------------- stickers

    private CharacterEditorViewModel WithBadge(string slot = StickerSlots.Accessory)
    {
        var editor = NewCharacter();
        Assert.True(editor.ImportArt(slot, "badge.svg", ArtFile.Svg(Logo)));
        return editor;
    }

    [Fact]
    public void Only_a_sticker_of_your_own_can_be_kept()
    {
        var editor = NewCharacter();
        var gallery = editor.Gallery(StickerSlots.Print);
        Assert.False(gallery.HasMyAssets);
        editor.WearCommand.Execute(gallery.Choices.First(c => c.Library != null)); // the first of a design
        Assert.False(editor.ShowsKeepSticker);
        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Print).Choices.First(c => c.Library != null)); // another, put a step aside
        Assert.Null(editor.SelectedSticker!.Sticker.Source);
        Assert.False(editor.ShowsKeepSticker); // still nothing but the library's

        editor.WearTextCommand.Execute("BOOM");
        Assert.True(editor.ShowsKeepSticker);

        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.First(c => c.Library != null));
        Assert.False(editor.ShowsKeepSticker);
        editor.SelectedLength -= 20; // recut, so it's not the library's any more
        Assert.True(editor.ShowsKeepSticker);
    }

    [Fact]
    public void A_kept_sticker_is_offered_to_every_other_character_in_the_colours_it_had_and_can_be_taken_back()
    {
        var editor = WithBadge();
        var raised = 0;
        _mine.Changed += () => raised++;
        editor.KeepStickerInMyAssetsCommand.Execute(null);

        var kept = Assert.Single(_mine.Stickers.All());
        Assert.Equal((1, "badge"), (raised, kept.Sticker.Name));
        Assert.Equal("badge saved to My Assets", Assert.Single(_notes).Text);
        Assert.False(editor.CanKeepSticker);
        Assert.Equal("Kept in My Assets", editor.KeepStickerText);
        Assert.False(editor.Gallery(StickerSlots.Accessory).HasMyAssets); // Bob has it already

        var alice = NewCharacter("Alice");
        var choice = Assert.Single(alice.Gallery(StickerSlots.Accessory).MyAssets);
        Assert.Contains("from My Assets", choice.Tip, StringComparison.Ordinal);
        Assert.False(alice.Gallery(StickerSlots.Top).HasMyAssets);
        alice.WearCommand.Execute(choice);
        Assert.True(alice.SelectedStickerIsWorn);
        Assert.True(KeptStickers.SameDesign(kept, alice.SelectedSticker!));
        Assert.False(alice.Gallery(StickerSlots.Accessory).HasMyAssets);
        // Moved and turned it's still the same one: that's how Alice wears it.
        alice.SelectedArtRotation = 30;
        Assert.False(alice.CanKeepSticker);

        _notes[0].Undo!();
        Assert.Empty(_mine.Stickers.All());
        Assert.True(editor.CanKeepSticker);
        Assert.True(alice.SelectedStickerIsWorn); // her copy is hers
    }

    [Fact]
    public void A_kept_garment_comes_in_its_colours_and_changing_the_copy_offers_the_kept_one_again()
    {
        var editor = NewCharacter();
        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.First(c => c.Library != null));
        editor.SelectedLength -= 20;
        var slot = editor.SelectedSticker!.Sticker.Colors.Keys.First();
        editor.SetColorCommand.Execute(new ColorSwatchChoice(slot, "Red", ColorValue.FromHex("#c0392b")));
        var colors = editor.ColorEditors.Single(e => e.Slot == slot);
        colors.SetPattern.Execute(colors.PatternChoices.Single(c => c.Pattern == PatternKind.Dots));
        Assert.True(editor.KeepStickerInMyAssets());
        var kept = Assert.Single(_mine.Stickers.All()).Sticker;
        Assert.Equal("#c0392b", kept.Colors[slot].Hex);
        Assert.Equal(PatternKind.Dots, kept.Fabrics![slot].Pattern!.Kind);

        var alice = NewCharacter("Alice");
        alice.WearCommand.Execute(Assert.Single(alice.Gallery(StickerSlots.Top).MyAssets));
        Assert.Equal("#c0392b", CharacterLooks.Resolve(alice.Working).Colors[slot].Hex);
        alice.SelectedLength -= 20;
        Assert.True(alice.CanKeepSticker);
        var again = Assert.Single(alice.Gallery(StickerSlots.Top).MyAssets);
        alice.WearCommand.Execute(again);
        Assert.Equal(2, alice.Working.Stickers[StickerSlots.Top].Count); // the changed one, and the kept one as it was
        Assert.True(alice.KeepStickerInMyAssets() is false); // the one just put on is kept already
    }

    [Fact]
    public void Kept_eyes_and_whole_hairstyles_are_offered_where_those_are_picked()
    {
        foreach (var slot in new[] { StickerSlots.Eyes, StickerSlots.Hair })
            Assert.True(WithBadge(slot).KeepStickerInMyAssets());
        var alice = NewCharacter("Alice");
        var hair = Assert.Single(alice.HairstylesGallery().MyAssets);
        alice.WearHairstyleCommand.Execute(hair);
        Assert.Equal(hair.Own!.Id, Assert.Single(alice.Working.Stickers[StickerSlots.Hair]));

        alice.WearCommand.Execute(alice.Gallery(StickerSlots.Eyes).Choices.First(c => c.Library != null));
        alice.IsEyesSplit = true;
        var eye = Assert.Single(alice.EyeSideGallery(LimbSide.Left).MyAssets);
        alice.WearLeftEyeCommand.Execute(eye);
        Assert.Equal(eye.Label, alice.EyeSideGallery(LimbSide.Left).Current);
        Assert.NotEqual(eye.Label, alice.EyeSideGallery(LimbSide.Right).Current);
    }

    [Fact]
    public void My_Assets_shows_renames_packs_shares_and_removes_a_sticker()
    {
        var page = new MyAssetsPageViewModel(_mine);
        Assert.False(page.HasStickers);
        Assert.True(WithBadge().KeepStickerInMyAssets());
        Assert.Equal((true, "Stickers (1)"), (page.HasStickers, page.StickersText));
        page.IsStickers = true;
        var tile = Assert.Single(page.Tiles);
        Assert.Equal("Sticker", tile.KindText);
        tile.Name = "Sun badge";
        tile = Assert.Single(page.Tiles);
        Assert.Equal("Sun badge", Assert.Single(_mine.Stickers.All()).Sticker.Name);

        var pack = _mine.NewPack("Badges", [tile.Member], out _);
        Assert.True(_mine.Has(tile.Member));
        var session = Comic();
        Assert.False(session.Characters.Packs!.HasChoices); // the gallery has it already
        var theirs = Sent(tile.Member);
        Assert.Equal("Sun badge", Assert.Single(theirs.Stickers.All()).Sticker.Name);

        page.RemoveCommand.Execute(tile);
        page.ConfirmRemoveCommand.Execute(null);
        Assert.Empty(_mine.Stickers.All());
        Assert.Empty(_mine.Packs().Single(p => p.Id == pack.Id).Members);
        Assert.True(page.IsAll); // its chip is gone
    }

    [Fact]
    public void Another_version_of_a_sticker_can_be_kept_beside_mine()
    {
        Assert.True(WithBadge().KeepStickerInMyAssets());
        var sticker = Assert.Single(_mine.Stickers.All());
        var path = Path.Combine(_root, "changed.stpack");
        AssetSharing.Write(path, new SharedAssets([], [], []) { Stickers = [sticker with { Sticker = sticker.Sticker with { Slot = StickerSlots.Print } }] }, "1.0");
        var import = new AssetImport(_mine, AssetSharing.Read(path), "changed.stpack");
        Assert.Equal(SharedItemState.Different, Assert.Single(import.Items).State);
        import.Add();
        Assert.Equal(["badge", "badge (2)"], _mine.Stickers.All().Select(s => s.Sticker.Name).Order());
    }

    [Fact]
    public void A_sticker_that_cannot_be_drawn_is_not_let_in()
    {
        StickerAsset With(ArtFile art, params string[] variants) => new(
            new Sticker(StickerId.New(), "Odd", StickerSlots.Print, [new StickerPart("odd", BodyRegion.Torso, Art: new PartArt(ArtMapping.Pin))], [], variants.Length == 0 ? ["default"] : variants),
            new Dictionary<string, ArtFile> { ["variants/default/front." + (art.IsSvg ? "svg" : "png")] = art });
        SharedAssets One(StickerAsset sticker) => new([], [], []) { Stickers = [sticker] };

        Refused(One(With(ArtFile.Png([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]))), "picture that can't be read");
        Refused(One(With(ArtFile.Svg("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1e30 1e30\"/>"))), "drawing that can't be read");
        AssetSharing.Write(Path.Combine(_root, "fine.stpack"), One(With(ArtFile.Svg(Logo), "default", "gone")), "1.0"); // a variant without art draws nothing, or another
    }

    // ---------------------------------------------------------------- patterns

    private const string Stars = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><circle cx="5" cy="5" r="3" fill="#ffcc00"/></svg>""";

    /// <summary>A character in a T-shirt, and the dropdown for its colour.</summary>
    private (CharacterEditorViewModel Editor, ColorSlotEditor Top) Dressed(string name = "Bob")
    {
        var editor = NewCharacter(name);
        editor.WearCommand.Execute(editor.Gallery(StickerSlots.Top).Choices.First(c => c.Library != null));
        return (editor, editor.ColorEditors.Single(e => e.Slot == StickerSlots.Top));
    }

    [Fact]
    public void A_tile_of_your_own_is_kept_from_the_colour_s_dropdown_and_offered_to_every_other_character()
    {
        var (editor, top) = Dressed();
        top.SetPattern.Execute(top.PatternChoices.First(c => c.Tile != null)); // the library's
        Assert.False(top.CanKeepPattern);
        Assert.True(editor.ImportTile(top.Slot, "Night stars.svg", ArtFile.Svg(Stars), texture: false));
        Assert.True(top.CanKeepPattern);
        Assert.False(top.CanKeepTexture);
        var raised = new List<string?>();
        top.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        top.KeepPattern.Execute(null);
        Assert.Equal("Night stars", Assert.Single(_mine.Patterns.All()).Name);
        Assert.Equal("Night stars saved to My Assets", Assert.Single(_notes).Text);
        Assert.False(top.CanKeepPattern);
        Assert.Contains(nameof(ColorSlotEditor.CanKeepPattern), raised);
        Assert.False(top.HasKeptPatterns); // Bob has it among his own

        var (alice, hers) = Dressed("Alice");
        // Another tile of the same name isn't lost to it.
        Assert.True(alice.ImportTile(hers.Slot, "night-stars.svg", ArtFile.Svg(Stars.Replace("ffcc00", "ff0000", StringComparison.Ordinal)), texture: false));
        var choice = Assert.Single(hers.KeptPatternChoices);
        Assert.False(hers.HasKeptTextures);
        hers.SetPattern.Execute(choice);
        Assert.Equal("night-stars-2.svg", hers.Fabric!.Pattern!.Tile);
        Assert.Equal(Stars, alice.Working.Wardrobe.Tiles["night-stars-2.svg"].Text);
        Assert.Equal(2, alice.Working.Wardrobe.Tiles.Count);
        Assert.False(hers.HasKeptPatterns);

        _notes[0].Undo!();
        Assert.Empty(_mine.Patterns.All());
        Assert.True(top.CanKeepPattern);
    }

    [Fact]
    public void A_texture_is_kept_as_one_and_a_pack_and_a_file_carry_both()
    {
        var (editor, top) = Dressed();
        Assert.True(editor.ImportTile(top.Slot, "comets.svg", ArtFile.Svg(Stars), texture: false));
        Assert.True(editor.ImportTile(top.Slot, "weave.svg", ArtFile.Svg(Stars), texture: true));
        top.KeepPattern.Execute(null);
        top.KeepTexture.Execute(null);
        Assert.Equal([("Comets", false), ("Weave", true)], _mine.Patterns.All().Select(p => (p.Name, p.ShadesTheColor)));

        var (alice, hers) = Dressed("Alice");
        hers.SetTexture.Execute(Assert.Single(hers.KeptTextureChoices));
        Assert.Equal(("texture-weave.svg", null), (hers.Fabric!.Texture!.Tile, hers.Fabric.Pattern));
        Assert.True(hers.HasKeptPatterns);

        var page = new MyAssetsPageViewModel(_mine) { IsPatterns = true };
        Assert.Equal("Patterns (2)", page.PatternsText);
        Assert.Equal(["Pattern", "Texture"], page.Tiles.Select(t => t.KindText));
        page.Tiles[0].Name = "Sky";
        _mine.NewPack("Cloth", page.Tiles.Select(t => t.Member).ToList(), out _);
        var theirs = Sent([.. page.Tiles.Select(t => t.Member)]);
        Assert.Equal(["Sky", "Weave"], theirs.Patterns.All().Select(p => p.Name));
        foreach (var tile in page.Tiles.ToList())
        {
            page.RemoveCommand.Execute(tile);
            Assert.Contains("Characters that use it", page.RemovalQuestion, StringComparison.Ordinal);
            page.ConfirmRemoveCommand.Execute(null);
        }
        Assert.False(page.HasPatterns);
        Assert.True(page.IsAll);
        Assert.Empty(Assert.Single(_mine.Packs()).Members);
        Assert.Single(alice.Working.Wardrobe.Tiles); // hers stays
    }

    [Fact]
    public void Hair_takes_a_kept_pattern_from_among_its_other_patterns()
    {
        _mine.Patterns.Keep(new PatternAsset(PatternAssetId.New(), "Comets") { Tile = ArtFile.Svg(Stars) }, out _);
        var editor = NewCharacter();
        editor.WearHairstyleCommand.Execute(editor.HairstylesGallery().Choices.First(c => c.Label != "None"));
        var hair = editor.ColorEditors.Single(e => e.Slot == StickerSlots.Hair);
        Assert.Equal((true, false), (hair.HasKeptPatterns, hair.ShowsKeptPatterns));
        hair.SetPattern.Execute(Assert.Single(hair.KeptPatternChoices));
        Assert.Equal("comets.svg", hair.Fabric!.Pattern!.Tile);
    }

    [Fact]
    public void A_pattern_that_cannot_be_drawn_is_not_let_in()
    {
        SharedAssets One(ArtFile tile) => new([], [], []) { Patterns = [new PatternAsset(PatternAssetId.New(), "Odd") { Tile = tile }] };
        Refused(One(ArtFile.Png([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3])), "picture that can't be read");
        Refused(One(ArtFile.Svg(Stars.Replace("0 0 10 10", "0 0 1e30 1e30", StringComparison.Ordinal))), "drawing that can't be read");
        AssetSharing.Write(Path.Combine(_root, "thin.stpack"), One(ArtFile.Svg(Stars.Replace("0 0 10 10", "0 0 1000000 0.001", StringComparison.Ordinal))), "1.0"); // odd, but drawn at once
    }

    // ---------------------------------------------------------------- backgrounds

    private static (PageEditorViewModel Page, PanelId Panel) Selected(EditorSession session)
    {
        var page = session.Navigator.CurrentPage.Editor;
        var panel = page.Working.PanelOrder[0];
        page.Select(panel);
        return (page, panel);
    }

    [Fact]
    public void A_picture_background_goes_into_another_comic_with_its_picture()
    {
        var (page, panel) = Selected(Comic());
        Assert.Empty(page.KeptBackgrounds);
        Assert.False(page.KeepBackgroundCommand.CanExecute(null)); // paper
        page.SetBackgroundCommand.Execute(page.BackgroundChoices.First(b => b.Background is GradientBackground));
        Assert.False(page.CanKeepBackground); // every comic has that one
        Assert.True(page.ImportPicture(new PictureImportRequest(panel, AsBackground: true), "sun.svg", ArtFile.Svg(Logo)));
        Assert.True(page.CanKeepBackground);
        page.KeepBackgroundCommand.Execute(null);
        Assert.False(page.CanKeepBackground);
        Assert.Equal("Background saved to My Assets", Assert.Single(_notes).Text);

        var session = Comic();
        var (other, target) = Selected(session);
        var kept = Assert.Single(other.KeptBackgrounds);
        Assert.Empty(other.PictureSnapshot);
        other.UseKeptBackgroundCommand.Execute(kept);
        var name = Assert.IsType<InlineBackground>(other.Working.Panels[target].Background).ArtFileName;
        Assert.Equal(Logo, other.PictureSnapshot[name].Text);
        Assert.False(other.CanKeepBackground);
        session.Workspace.History.Undo();
        Assert.Null(other.Working.Panels[target].Background);

        _notes[0].Undo!();
        Assert.Empty(other.KeptBackgrounds);
        Assert.True(page.CanKeepBackground);
    }

    [Fact]
    public void A_colour_of_your_own_is_kept_too_and_named_packed_and_shared()
    {
        var (page, panel) = Selected(Comic());
        page.SetPanelBackground(panel, new ColorBackground(ColorValue.FromHex("#123456")));
        Assert.True(page.KeepBackgroundInMyAssets(panel));
        page.SetPanelBackground(panel, new GradientBackground(ColorValue.FromHex("#123456"), ColorValue.FromHex("#654321")));
        Assert.True(page.KeepBackgroundInMyAssets(panel));
        Assert.False(page.KeepBackgroundInMyAssets(panel)); // once is enough

        var assets = new MyAssetsPageViewModel(_mine) { IsBackgrounds = true };
        Assert.Equal(["Background", "Background 2"], assets.Tiles.Select(t => t.Name));
        Assert.Equal("Backgrounds (2)", assets.BackgroundsText);
        assets.Tiles[0].Name = "Night";
        var night = assets.Tiles.Single(t => t.Name == "Night");
        _mine.NewPack("Skies", assets.Tiles.Select(t => t.Member).ToList(), out _);
        Assert.Equal(["Background 2", "Night"], Sent([.. assets.Tiles.Select(t => t.Member)]).Backgrounds.All().Select(b => b.Name));

        assets.RemoveCommand.Execute(night);
        assets.ConfirmRemoveCommand.Execute(null);
        Assert.Single(page.KeptBackgrounds);
        Assert.Single(Assert.Single(_mine.Packs()).Members);
    }

    [Fact]
    public void A_background_picture_that_cannot_be_read_is_not_let_in()
    {
        var broken = ArtFile.Png([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3]);
        var name = ProjectModel.Storage.IssueArt.NameFor(broken, "png");
        Refused(new SharedAssets([], [], []) { Backgrounds = [new BackgroundAsset(BackgroundId.New(), "Odd", new InlineBackground(name)) { ArtFiles = new Dictionary<string, ArtFile> { [name] = broken } }] },
            "picture that can't be read");
    }

    // ---------------------------------------------------------------- poses

    private static (PageEditorViewModel Page, PanelId Panel) WithCharacter(EditorSession session, string name, BodyPreset body = BodyPreset.Adult)
    {
        session.Characters.NewCharacterCommand.Execute(null);
        var character = session.Characters.Items.Last();
        character.Editor.Name = name;
        character.Editor.ApplyPresetCommand.Execute(character.Editor.Presets.Single(c => c.Preset == body));
        var (page, panel) = Selected(session);
        Assert.Equal(0, page.InsertCharacter(character.Id, panel));
        return (page, panel);
    }

    private static CharacterInstance Placed(PageEditorViewModel page, PanelId panel) => page.Working.Panels[panel].CharacterInstances[0];

    [Fact]
    public void A_pose_is_kept_whole_and_anyone_in_any_comic_can_take_it()
    {
        var (page, panel) = WithCharacter(Comic(), "Bob");
        Assert.False(page.ShowsKeptPoses);
        page.ApplyPosePreset(panel, 0, PosePresets.Get(PosePreset.Crouch));
        Assert.False(page.ShowsKeptPoses); // everyone has that one
        page.TurnHead(panel, 0, HeadDirection.Left);
        page.ApplyExpression(panel, 0, ExpressionPresets.All.First(e => e.Mouth == "grin"));
        Assert.True(page.CanKeepPose);
        page.KeepPoseCommand.Execute(null);
        Assert.False(page.CanKeepPose);
        Assert.Equal("Bob's pose saved to My Assets", Assert.Single(_notes).Text);
        var pose = Placed(page, panel).Pose;
        Assert.NotNull(pose.HeadView);

        var session = Comic();
        var (other, target) = WithCharacter(session, "Kim", BodyPreset.Child);
        var before = Placed(other, target);
        var choice = Assert.Single(other.KeptPoseChoices);
        other.ApplyKeptPoseCommand.Execute(choice);
        var taken = Placed(other, target);
        Assert.Equal((pose.ViewAngle, pose.HeadView, "grin"), (taken.Pose.ViewAngle, taken.Pose.HeadView, taken.Pose.Expression["mouth"]));
        Assert.Equal(pose.BoneRotations, taken.Pose.BoneRotations);
        Assert.Equal(before.Placement, taken.Placement);
        Assert.False(other.CanKeepPose); // it's the kept one
        session.Workspace.History.Undo();
        Assert.Equal(before, Placed(other, target));

        _notes[0].Undo!();
        Assert.False(other.ShowsKeptPoses);
        Assert.True(page.CanKeepPose);
    }

    [Fact]
    public void A_pose_is_named_packed_and_shared_and_still_looks_where_it_looked()
    {
        var (page, panel) = WithCharacter(Comic(), "Bob");
        page.TurnHead(panel, 0, HeadDirection.PartlyRight);
        Assert.True(page.KeepPoseInMyAssets(panel, 0));
        Assert.False(page.KeepPoseInMyAssets(panel, 0)); // once is enough

        var assets = new MyAssetsPageViewModel(_mine) { IsPoses = true };
        Assert.Equal("Poses (1)", assets.PosesText);
        var tile = Assert.Single(assets.Tiles);
        tile.Name = "Over the shoulder";
        tile = Assert.Single(assets.Tiles);
        _mine.NewPack("Looks", [tile.Member], out _);
        var sent = Assert.Single(Sent(tile.Member).Poses.All());
        Assert.Equal("Over the shoulder", sent.Name);
        Assert.Equal(Placed(page, panel).Pose.HeadView, sent.Data.HeadView);

        assets.RemoveCommand.Execute(tile);
        assets.ConfirmRemoveCommand.Execute(null);
        Assert.False(page.HasKeptPoses);
        Assert.False(assets.HasPoses);
    }

    [Fact]
    public void Dragging_a_limb_offers_to_keep_the_pose_only_once_it_is_let_go()
    {
        var (page, panel) = WithCharacter(Comic(), "Bob");
        page.BeginPoseLimb(panel, 0, Limb.RightArm);
        page.UpdatePoseLimb(panel, 0, Limb.RightArm, new Point2D(0, 0));
        Assert.False(page.CanKeepPose);
        page.CommitGesture();
        Assert.True(page.CanKeepPose);
    }
}

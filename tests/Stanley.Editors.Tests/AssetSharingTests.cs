using SkiaSharp;
using Stanley.Editing;
using Stanley.EditorFramework;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;
using Stanley.StickerLibrary;

namespace Stanley.Editors.Tests;

/// <summary>Sharing files from File › My Assets and taking them in (docs/asset-packs.md §10.3): mine is one person's My Assets, theirs another's.</summary>
public sealed class AssetSharingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-sharing-tests").FullName;
    private readonly MyAssetsLibrary _mine;
    private readonly MyAssetsLibrary _theirs;

    public AssetSharingTests() => (_mine, _theirs) = (new MyAssetsLibrary(Path.Combine(_root, "mine")), new MyAssetsLibrary(Path.Combine(_root, "theirs")));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string FilePath => Path.Combine(_root, "crew.stpack");

    private static ObjectGroup Thing(string name, string? text = null) => new(ObjectGroupId.New(), name,
        [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), text ?? name, TextStylePresets.Style(TextStylePreset.Caption))]);

    private static ObjectGroup Picture(byte[] bytes, string extension = "png")
    {
        var file = extension == "svg" ? ArtFile.Svg(System.Text.Encoding.UTF8.GetString(bytes)) : ArtFile.Png(bytes);
        var name = IssueArt.NameFor(file, extension);
        return new ObjectGroup(ObjectGroupId.New(), "Photo", [new PictureElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name)]) { ArtFiles = new Dictionary<string, ArtFile> { [name] = file } };
    }

    private static byte[] Png(int width = 4, int height = 4)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Teal);
        return bitmap.Encode(SKEncodedImageFormat.Png, 100).ToArray();
    }

    /// <summary>A crew of one of each kind, theirs, in a file.</summary>
    private (CharacterDefinition Alice, ObjectGroup Rocket, ShapeAsset Star, AssetPack Pack) TheirCrew()
    {
        var alice = _theirs.KeepCharacter(CharacterDefinition.Create("Alice"));
        var rocket = _theirs.KeepObjectGroup(Thing("Rocket"));
        var star = _theirs.KeepShape("Star", ShapeLibrary.Instantiate(ShapeLibrary.All[0].Key));
        var pack = _theirs.NewPack("Crew", [new(AssetKind.Character, alice.Id.Value), new(AssetKind.ObjectGroup, rocket.Id.Value), new(AssetKind.Shape, star.Id.Value)], out _);
        Write(_theirs.ToShare(pack.Members, pack));
        return (alice, rocket, star, pack);
    }

    private void Write(SharedAssets assets) => AssetSharing.Write(FilePath, assets, "1.0");

    private AssetImport Open() => new(_mine, AssetSharing.Read(FilePath), "crew.stpack");

    private static SharedItem Item(AssetImport import, string name) => import.Items.Single(i => i.Name == name);

    private string[] MyFiles() => Directory.Exists(_mine.RootDirectory)
        ? Directory.EnumerateFiles(_mine.RootDirectory, "*", SearchOption.AllDirectories).Order().Select(f => f + Convert.ToBase64String(File.ReadAllBytes(f))).ToArray()
        : [];

    [Fact]
    public void Everything_new_is_ticked_and_goes_in_with_its_pack_and_then_needs_no_question()
    {
        var crew = TheirCrew();
        var import = Open();
        Assert.Equal("Crew", import.Title);
        Assert.All(import.Items, i => Assert.Equal((SharedItemState.New, true), (i.State, i.IsAdded)));
        Assert.Equal("Add 3 to My Assets", import.AddText);
        Assert.Empty(MyFiles()); // looking changes nothing

        var added = import.Add()!;
        Assert.Equal((3, "Crew", crew.Pack.Id), (added.Count, added.Name, added.Pack!.Value));
        Assert.Equal(crew.Alice.Id, Assert.Single(_mine.Characters()).Id);
        Assert.Equal(crew.Rocket.Id, Assert.Single(_mine.ObjectGroups()).Id);
        Assert.Equal("Star", Assert.Single(_mine.Shapes()).Name);
        Assert.Equal(crew.Pack.Members.ToHashSet(), Assert.Single(_mine.Packs()).Members.ToHashSet());

        var again = Open();
        Assert.All(again.Items, i => Assert.Equal(SharedItemState.Same, i.State));
        Assert.True(again.IsNothingNew);
        Assert.False(again.CanAdd);
    }

    [Fact]
    public void What_is_left_out_is_not_added_nor_listed_in_the_pack()
    {
        TheirCrew();
        var import = Open();
        Item(import, "Alice").IsAdded = false;
        Assert.Equal("Add 2 to My Assets", import.AddText);
        import.Add();
        Assert.Empty(_mine.Characters());
        Assert.Equal(2, Assert.Single(_mine.Packs()).Members.Count);

        import = Open();
        foreach (var item in import.Items)
            item.Choice = SharedItemChoice.Skip;
        Assert.False(import.CanAdd);
    }

    /// <summary>Mine has the crew too, with an Alice who was changed since.</summary>
    private AssetImport WithAnotherAlice(out CharacterDefinition mine)
    {
        var alice = TheirCrew().Alice;
        Open().Add();
        mine = _mine.KeepCharacter(alice with { Body = alice.Body with { Height = alice.Body.Height + 0.1 } });
        var import = Open();
        Assert.Equal(SharedItemState.Different, Item(import, "Alice").State);
        Assert.Contains("body", Item(import, "Alice").Detail, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(2, import.Same.Count);
        return import;
    }

    [Fact]
    public void Another_version_is_kept_beside_mine_unless_told_otherwise()
    {
        var import = WithAnotherAlice(out var mine);
        Assert.True(Item(import, "Alice").IsKeepBoth);
        var added = import.Add()!;

        Assert.Equal(["Alice", "Alice (2)"], _mine.Characters().Select(c => c.Name).Order());
        Assert.Equal(mine.Body, _mine.Kept(mine.Id)!.Character.Body);
        var other = _mine.Characters().Single(c => c.Id != mine.Id);
        Assert.NotEqual(mine.Body, other.Body);
        // Both are in the pack, and what came from the file is the new one.
        Assert.Contains(new AssetPackMember(AssetKind.Character, other.Id.Value), Assert.Single(_mine.Packs()).Members);
        Assert.Equal(4, _mine.Packs()[0].Members.Count);
        Assert.Contains(new AssetPackMember(AssetKind.Character, other.Id.Value), added.Members);
        Assert.DoesNotContain(new AssetPackMember(AssetKind.Character, mine.Id.Value), added.Members);
    }

    [Fact]
    public void Replace_takes_theirs_and_Skip_leaves_mine()
    {
        var import = WithAnotherAlice(out var mine);
        Item(import, "Alice").IsSkip = true;
        Assert.False(import.CanAdd);

        import = Open();
        Item(import, "Alice").IsReplace = true;
        import.Add();
        var now = Assert.Single(_mine.Characters());
        Assert.Equal(mine.Id, now.Id);
        Assert.NotEqual(mine.Body, now.Body);
        Assert.All(Open().Items, i => Assert.Equal(SharedItemState.Same, i.State));
    }

    [Fact]
    public void Both_versions_of_a_group_and_a_shape_can_be_kept()
    {
        var crew = TheirCrew();
        Open().Add();
        _mine.KeepObjectGroup(crew.Rocket with { Children = Thing("x", "Whoosh").Children });
        _mine.RenameShape(crew.Star.Id, "My star");
        var import = Open();
        Assert.Equal("Yours is called My star", Item(import, "Star").Detail);
        Assert.NotNull(import.Add());

        Assert.Equal(["Rocket", "Rocket (2)"], _mine.ObjectGroups().Select(g => g.Name).Order());
        Assert.Equal(["My star", "Star (2)"], _mine.Shapes().Select(s => s.Name).Order());
        var copy = _mine.ObjectGroups().Single(g => g.Name == "Rocket (2)");
        Assert.StartsWith(copy.Id.Value + "_", copy.Children[0].Id.Value, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pack_I_have_gains_what_is_new_and_loses_nothing()
    {
        var crew = TheirCrew();
        Open().Add();
        var bob = _mine.KeepCharacter(CharacterDefinition.Create("Bob"));
        _mine.AddToPack(crew.Pack.Id, [new(AssetKind.Character, bob.Id.Value)]);
        _mine.RemoveShape(crew.Star.Id);
        var import = Open();
        Assert.Contains("already", import.PackText, StringComparison.Ordinal);
        import.Add();
        Assert.Equal(4, Assert.Single(_mine.Packs()).Members.Count);
        Assert.Single(_mine.Shapes());
    }

    [Fact]
    public void Nothing_is_replaced_that_changed_after_it_was_shown()
    {
        var import = WithAnotherAlice(out var mine);
        Item(import, "Alice").IsReplace = true;
        _mine.KeepCharacter(mine with { Name = "Alice the Great" });
        var files = MyFiles();

        Assert.Null(import.Add());
        Assert.NotNull(import.Problem);
        Assert.Equal(files, MyFiles());
        Assert.Equal("Alice the Great", Item(import, "Alice").Kept!.Character!.Name); // asked again, about what's there now
        Assert.True(Item(import, "Alice").IsKeepBoth);
    }

    [Fact]
    public void A_write_that_fails_halfway_says_so_and_leaves_My_Assets_as_it_was()
    {
        TheirCrew();
        Directory.CreateDirectory(_mine.RootDirectory);
        var inTheWay = Path.Combine(_mine.RootDirectory, "shapes");
        File.WriteAllText(inTheWay, "");
        var files = MyFiles();
        var import = Open();

        Assert.Null(import.Add());
        Assert.Contains("nothing was added", import.Problem, StringComparison.Ordinal);
        Assert.Equal(files, MyFiles());
        Assert.Equal([inTheWay], Directory.EnumerateFileSystemEntries(_mine.RootDirectory, "*", SearchOption.AllDirectories));

        File.Delete(inTheWay);
        Assert.NotNull(import.Add()); // and the same view tries again
        Assert.Single(_mine.Shapes());
    }

    // ---------------------------------------------------------------- what only drawing it tells

    private static SharedAssets One(ObjectGroup group) => new([], [group], []);

    private void Refused(SharedAssets assets, string reason)
    {
        File.WriteAllBytes(FilePath, AssetShareFile.Pack(assets, "1.0"));
        Assert.Contains(reason, Assert.Throws<ShareFileException>(() => AssetSharing.Read(FilePath)).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void Pictures_that_do_not_open_or_would_fill_the_memory_are_refused()
    {
        var good = Png();
        Write(One(Picture(good)));
        Assert.Single(AssetSharing.Read(FilePath).Groups[0].ArtFiles);

        Refused(One(Picture([.. good[..8], .. new byte[40]])), "can't be read");
        // The same picture, its header claiming 60000 x 60000.
        byte[] huge = [.. good];
        new byte[] { 0, 0, 0xEA, 0x60, 0, 0, 0xEA, 0x60 }.CopyTo(huge, 16);
        var crc = uint.MaxValue;
        foreach (var b in huge.AsSpan(12, 17))
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(huge.AsSpan(29), ~crc);
        Refused(One(Picture(huge)), "too big");
        Refused(One(Picture("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 1 1\"><path d=\"M nonsense\"/></svg>"u8.ToArray(), "svg")), "can't be");
    }

    [Fact]
    public void Something_that_could_not_be_opened_is_never_written_and_is_named()
    {
        File.WriteAllText(FilePath, "what was there");
        var broken = Picture([1, 2, 3]) with { Name = "Broken" };
        var refusal = Assert.Throws<ShareFileException>(() => Write(new SharedAssets([CharacterDefinition.Create("Alice")], [broken], [])));
        Assert.StartsWith("Broken can't be shared", refusal.Message, StringComparison.Ordinal);
        Assert.Equal("what was there", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Everything_the_sticker_library_has_can_be_shared()
    {
        // Each character wearing one thing from every slot, until it's all worn - and so all drawn.
        var stickers = StickerLibrary.StickerLibrary.All.Select(e => e.Instantiate()).ToList();
        var dressed = stickers.GroupBy(s => s.Sticker.Slot).SelectMany(slot => slot.Select((s, i) => (Sticker: s, Character: i))).GroupBy(s => s.Character, s => s.Sticker)
            .Select(worn => CharacterDefinition.Create($"Number {worn.Key}") with
            {
                Wardrobe = new Wardrobe(worn.ToDictionary(s => s.Id), new Dictionary<string, ArtFile>()),
                Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>>(worn.ToDictionary(s => s.Sticker.Slot, IReadOnlyList<StickerId> (s) => [s.Id]))
            }).ToList();
        Write(new SharedAssets([.. dressed, .. CreaturePresets.All.Select(p => CharacterDefinition.Create(p.Name) with { Modules = p.Body })], [],
            ShapeLibrary.All.Select(s => new ShapeAsset(ShapeAssetId.New(), s.Name, ShapeLibrary.Instantiate(s.Key))).ToList()));

        var read = AssetSharing.Read(FilePath);
        Assert.Equal(dressed.Count + CreaturePresets.All.Count, read.Characters.Count);
        Assert.Equal(stickers.Count, read.Characters.Sum(c => c.Wardrobe.Stickers.Count));
        Assert.All(dressed, c => Assert.Equal(SharedForm.Fingerprint(c), SharedForm.Fingerprint(read.Characters.Single(r => r.Id == c.Id))));
    }

    // ---------------------------------------------------------------- the page

    [Fact]
    public async Task The_page_shares_what_is_picked_and_adds_a_file_to_My_Assets_and_the_comic()
    {
        TheirCrew();
        var theirs = new MyAssetsPageViewModel(_theirs) { StanleyVersion = "1.0" };
        Assert.False(theirs.ShareSelectionCommand.CanExecute(null));
        foreach (var tile in theirs.Tiles)
            tile.IsSelected = true;
        string? suggested = null;
        theirs.PickFileToSave = name => Task.FromResult<string?>(Path.Combine(_root, suggested = name)[..^7]); // the extension taken off by hand
        await theirs.ShareSelectionCommand.ExecuteAsync(null);
        Assert.Equal("Rocket and 2 more.stpack", suggested);
        Assert.True(theirs.HasNotice, theirs.Problem);
        Assert.Null(AssetSharing.Read(Path.Combine(_root, suggested!)).Pack);
        await theirs.SharePackCommand.ExecuteAsync(theirs.Packs[0]);
        Assert.Equal("Crew.stpack", suggested);

        var session = PageEditorHost.CreateWorkspace(ComicProject.CreateNew(), _mine);
        var page = new MyAssetsPageViewModel(_mine) { Comic = session.Navigator.Packs, PickFileToOpen = () => Task.FromResult<string?>(Path.Combine(_root, "Crew.stpack")) };
        var left = false;
        page.AddedToComic += () => left = true;
        await page.AddFromFileCommand.ExecuteAsync(null);
        Assert.True(page.IsImporting, page.Problem);
        page.CancelImportCommand.Execute(null);
        Assert.Empty(_mine.Characters());

        await page.AddFromFileCommand.ExecuteAsync(null);
        page.AddImportCommand.Execute(null);
        Assert.False(page.IsImporting);
        Assert.Equal("Crew", page.OpenPack!.Name);
        Assert.Equal("Crew: 3 things added to My Assets.", page.Notice);
        Assert.True(page.CanAddToComic);
        page.AddToComicCommand.Execute(null);
        Assert.True(left);
        Assert.Equal("Alice", Assert.Single(session.Characters.Items).Name);
        session.Workspace.History.Undo();
        Assert.Empty(session.Characters.Items);
    }

    [Fact]
    public async Task A_file_that_is_refused_says_so_and_changes_nothing()
    {
        File.WriteAllText(FilePath, "not a zip at all");
        var page = new MyAssetsPageViewModel(_mine);
        Exception? logged = null;
        page.FileFailed += (_, e) => logged = e;
        await page.OpenFileAsync(FilePath);
        Assert.False(page.IsImporting);
        Assert.Equal("crew.stpack: " + ShareFileException.DamagedMessage, page.Problem);
        Assert.IsType<ShareFileException>(logged);
        await page.OpenFileAsync(Path.Combine(_root, "missing.stpack"));
        Assert.Contains("missing.stpack", page.Problem, StringComparison.Ordinal);
        Assert.Empty(MyFiles());
    }
}

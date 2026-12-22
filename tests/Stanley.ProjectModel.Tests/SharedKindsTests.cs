using System.Text;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;
using static Stanley.ProjectModel.Tests.AssetShareFileTests;

namespace Stanley.ProjectModel.Tests;

/// <summary>The simpler kinds in My Assets and in a .stpack file (docs/asset-packs.md §10.5): each comes back the same, and a hostile one is refused whole.</summary>
public sealed class SharedKindsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-kinds-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private const string Drawing = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="5" height="5"/></svg>""";

    private static StickerAsset Badge() => new(
        new Sticker(StickerId.FromValue("badge00001"), "Badge", "print", [new StickerPart("badge", BodyRegion.Torso, Art: new PartArt(ArtMapping.Pin, new Point2D(3, 4)))],
            new SortedDictionary<string, ColorValue> { ["print"] = ColorValue.FromHex("#112233") }, ["default"],
            Fabrics: new SortedDictionary<string, Fabric> { ["print"] = new(new PatternFill(PatternKind.Dots, [ColorValue.FromHex("#ffffff")])) }),
        new Dictionary<string, ArtFile> { ["variants/default/front.svg"] = ArtFile.Svg(Drawing), ["variants/default/profile.png"] = ArtFile.Png(PlainPng) });

    private static PatternAsset Stars() => new(PatternAssetId.FromValue("stars00001"), "Stars") { Tile = ArtFile.Svg(Drawing) };

    private static PatternAsset Weave() => new(PatternAssetId.FromValue("weave00001"), "Weave", IsTexture: true) { Tile = ArtFile.Png(PlainPng) };

    private static BackgroundAsset Beach()
    {
        var picture = ArtFile.Png(PlainPng);
        var name = IssueArt.NameFor(picture, "png");
        return new BackgroundAsset(BackgroundId.FromValue("beach00001"), "Beach", new InlineBackground(name)) { ArtFiles = new Dictionary<string, ArtFile> { [name] = picture } };
    }

    private static BackgroundAsset Dusk() => new(BackgroundId.FromValue("dusk000001"), "Dusk", new GradientBackground(ColorValue.FromHex("#221144"), ColorValue.FromHex("#ff8866")));

    private static SharedAssets All()
    {
        var all = new SharedAssets([], [], []) { Stickers = [Badge()], Patterns = [Stars(), Weave()], Backgrounds = [Beach(), Dusk()] };
        return all with { Pack = new AssetPack(AssetPackId.FromValue("mixed00001"), "Mixed", all.Members.ToList()) };
    }

    private static byte[] Packed() => AssetShareFile.Pack(All(), "1.0");

    /// <summary>The file with the entry whose path ends so changed.</summary>
    private static byte[] Changed(string ending, Func<string, string> change)
    {
        var entries = Entries(Packed());
        var at = entries.FindIndex(e => e.Path.EndsWith(ending, StringComparison.Ordinal));
        var before = Encoding.UTF8.GetString(entries[at].Bytes);
        var after = change(before);
        Assert.NotEqual(before, after);
        entries[at] = (entries[at].Path, Encoding.UTF8.GetBytes(after));
        return Zip(entries);
    }

    private static byte[] With(string path, byte[] bytes) => Zip([.. Entries(Packed()), (path, bytes)]);

    private static byte[] Without(string ending) => Zip(Entries(Packed()).Where(e => !e.Path.EndsWith(ending, StringComparison.Ordinal)));

    [Fact]
    public void Each_kind_comes_back_the_same_from_a_file_and_from_the_folder()
    {
        var all = All();
        var back = AssetShareFile.Unpack(Packed());
        Assert.Equal(all.Members, back.Members);
        Assert.Equal(all.Members, back.Pack!.Members);
        Assert.Equal(Prints(all), Prints(back));
        Assert.Equal(Entries(Packed()).Select(e => e.Bytes), Entries(AssetShareFile.Pack(back, "1.0")).Select(e => e.Bytes));

        var assets = new MyAssets(_root);
        assets.SaveTogether(back, new HashSet<AssetPackMember>());
        var kept = new SharedAssets([], [], []) { Stickers = assets.Stickers.List(), Patterns = assets.Patterns.List(), Backgrounds = assets.Backgrounds.List() };
        Assert.Equal(Prints(all), Prints(kept));
        Assert.All(all.Members, m => Assert.True(assets.Has(m)));
        Assert.Equal(all.Members, Assert.Single(assets.ListPacks()).Members);

        assets.Stickers.Remove(Badge().Id);
        Assert.Empty(assets.Stickers.List());
        Assert.DoesNotContain(new AssetPackMember(AssetKind.Sticker, "badge00001"), Assert.Single(assets.ListPacks()).Members);

        static string[] Prints(SharedAssets assets) => [.. assets.Stickers.Select(SharedForm.Fingerprint), .. assets.Patterns.Select(SharedForm.Fingerprint), .. assets.Backgrounds.Select(SharedForm.Fingerprint)];
    }

    [Fact]
    public void A_kept_pattern_is_two_files_and_says_only_what_it_must()
    {
        var assets = new MyAssets(_root);
        assets.Patterns.Save(Stars());
        assets.Patterns.Save(Stars() with { Name = "Night sky", Tile = ArtFile.Png(PlainPng) });
        var dir = Assert.Single(Directory.GetDirectories(Path.Combine(_root, "patterns")));
        Assert.Equal(["pattern.json", "tile.png"], Directory.GetFiles(dir).Select(Path.GetFileName).Order());
        Assert.Equal(["{", "\"id\": \"stars00001\",", "\"name\": \"Night sky\"", "}"], File.ReadAllLines(Path.Combine(dir, "pattern.json")).Select(l => l.Trim()));
    }

    [Fact]
    public void A_background_is_kept_from_a_panel_with_just_its_own_picture()
    {
        var beach = Beach();
        var comic = new Dictionary<string, ArtFile>(beach.ArtFiles) { ["other.png"] = ArtFile.Png([1]) };
        Assert.Equal(beach.ArtFiles.Keys, BackgroundAsset.From(beach.Id, "Beach", beach.Background, comic)!.ArtFiles.Keys);
        Assert.Null(BackgroundAsset.From(beach.Id, "Gone", new InlineBackground("missing.png"), comic));
        Assert.Null(BackgroundAsset.From(beach.Id, "Paper", null, comic));

        var assets = new MyAssets(_root);
        assets.Backgrounds.Save(beach);
        assets.Backgrounds.Save(Dusk());
        assets.Backgrounds.Save(beach with { Background = Dusk().Background, ArtFiles = new Dictionary<string, ArtFile>() });
        Assert.Equal(["background.json", "background.json"], Directory.GetFiles(Path.Combine(_root, "backgrounds"), "*", SearchOption.AllDirectories).Select(Path.GetFileName)); // its picture went with it
    }

    // ---------------------------------------------------------------- hostile files

    [Theory]
    [InlineData("stickers/badge00001-badge/variants/default/front.html", "sticker file that isn't art")]
    [InlineData("stickers/badge00001-badge/art/front.svg", "sticker file that isn't art")]
    [InlineData("stickers/badge00001-badge/variants/../../../front.svg", "unsafe path")]
    [InlineData("stickers/badge00001-again/sticker.json", "two things with one id")]
    [InlineData("stickers/BADGE00002-badge/sticker.json", "without a plain id")]
    [InlineData("stickers/other00001-other/variants/default/front.png", "something missing")]
    [InlineData("stickers/loose.json", "file where a folder belongs")]
    [InlineData("patterns/stars00001-stars/tile.png", "isn't one tile")]
    [InlineData("patterns/stars00001-stars/art/tile.png", "isn't one tile")]
    [InlineData("patterns/stars00001-stars/tile.exe", "isn't one tile")]
    [InlineData("patterns/other00001-other/tile.png", "something missing")]
    [InlineData("patterns/tile.png", "file where a folder belongs")]
    [InlineData("backgrounds/dusk000001-dusk/art/0123456789abcdef.png", "picture nothing uses")]
    [InlineData("backgrounds/beach00001-beach/art/0123456789abcdef.png", "picture nothing uses")]
    [InlineData("backgrounds/beach00001-beach/revisions/day.json", "belongs to nothing")]
    [InlineData("backgrounds/other00001-other/art/0123456789abcdef.png", "something missing")]
    [InlineData("backgrounds/loose.json", "file where a folder belongs")]
    public void An_entry_that_does_not_belong_refuses_the_whole_file(string path, string reason) => Refused(With(path, PlainPng), reason);

    [Fact]
    public void A_hostile_sticker_is_refused()
    {
        Refused(Changed("sticker.json", s => s.Replace("badge00001", "badge00002", StringComparison.Ordinal)), "named after another id");
        Refused(Changed("sticker.json", s => s.Replace("\"Badge\"", "\"Ba\\u0007dge\"", StringComparison.Ordinal)), "name that isn't one");
        Refused(Changed("sticker.json", s => s.Replace("\"x\": 3", "\"x\": 3e300", StringComparison.Ordinal)), "number out of range");
        Refused(Changed("front.svg", s => s.Replace("<rect", "<script>alert(1)</script><rect", StringComparison.Ordinal)), "");
        Refused(Changed("profile.png", _ => "MZ this is a program"), "picture that isn't one");
        Refused(Without("sticker.json"), "something missing");
        Refused(AssetShareFile.Pack(All() with { Stickers = [Badge() with { Sticker = Badge().Sticker with { Parts = [] } }] }, "1.0"), "nothing in it, or without end");
        Refused(AssetShareFile.Pack(All() with { Stickers = [Badge() with { Sticker = Badge().Sticker with { Variants = Enumerable.Range(0, 101).Select(i => $"v{i}").ToList() } }] }, "1.0"), "without end");
    }

    [Fact]
    public void A_hostile_pattern_is_refused()
    {
        Refused(Changed("pattern.json", s => s.Replace("stars00001", "stars00002", StringComparison.Ordinal)), "named after another id");
        Refused(Changed("pattern.json", s => s.Replace("\"Stars\"", $"\"{new string('x', 300)}\"", StringComparison.Ordinal)), "name that isn't one");
        Refused(Changed("stars/tile.svg", s => s.Replace("<rect", "<image href=\"file:///etc/passwd\"/><rect", StringComparison.Ordinal)), "");
        Refused(Changed("weave/tile.png", _ => "<svg/>"), "picture that isn't one");
        Refused(Without("stars/tile.svg"), "isn't one tile");
        Refused(Without("weave/pattern.json"), "something missing");
    }

    [Fact]
    public void A_hostile_background_is_refused()
    {
        var picture = Beach().ArtFiles.Keys.Single();
        Refused(Changed("dusk/background.json", s => s.Replace("dusk000001", "dusk000002", StringComparison.Ordinal)), "named after another id");
        Refused(Changed("beach/background.json", s => s.Replace(picture, "../../../secret.png", StringComparison.Ordinal)), "picture with a bad name");
        Refused(Changed("beach/background.json", s => s.Replace(picture, "0123456789abcdef.png", StringComparison.Ordinal)), "picture nothing uses");
        Refused(Changed("dusk/background.json", s => s.Replace("#221144", "url(http://x)", StringComparison.Ordinal)), "");
        Refused(Changed("dusk/background.json", s => s.Replace("\"gradient\"", "\"hologram\"", StringComparison.Ordinal)), "");
        Refused(Without(picture), "background without its picture");
        var library = new LibraryBackground(BackgroundId.FromValue("place00001"), BackgroundRevisionId.FromValue("day0000001"), new BackgroundCrop(0, 0, 1, 1));
        Refused(AssetShareFile.Pack(All() with { Backgrounds = [Dusk() with { Background = library }] }, "1.0"), "from a comic that isn't here");
        // A picture under the name of another one would pass for it in a comic that has that one.
        var entries = Entries(Packed());
        var at = entries.FindIndex(e => e.Path.EndsWith(picture, StringComparison.Ordinal));
        entries[at] = (entries[at].Path, [.. PlainPng, 0]);
        Refused(Zip(entries), "");
    }

    [Fact]
    public void A_sticker_on_its_own_says_nothing_about_a_character_or_the_library()
    {
        var claims = Changed("sticker.json", s => s.Replace("\"slot\":", "\"source\": \"library:hats/cap\",\n  \"slot\":", StringComparison.Ordinal)
            .Replace("\"kind\": \"dots\"", "\"kind\": \"tile\",\n        \"tile\": \"theirs.png\"", StringComparison.Ordinal));
        var sticker = Assert.Single(AssetShareFile.Unpack(claims).Stickers).Sticker;
        Assert.Null(sticker.Source);
        Assert.Null(sticker.Fabrics);
    }
}

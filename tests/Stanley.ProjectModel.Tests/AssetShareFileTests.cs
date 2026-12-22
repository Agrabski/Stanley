using System.IO.Compression;
using System.Text;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Tests;

/// <summary>.stpack files (docs/asset-packs.md §7.4, §10.3): what's shared comes back the same, and a hostile file is refused whole, for the reason it should be.</summary>
public sealed class AssetShareFileTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-share-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // A 1x1 PNG with a tEXt chunk naming whoever made it.
    private static readonly byte[] PlainPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private const string Drawing = """<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><rect width="5" height="5"/></svg>""";

    private static CharacterDefinition Alice()
    {
        var hat = new StickerAsset(new Sticker(StickerId.FromValue("hat0000001"), "Hat", "hat", [new StickerPart("hat", BodyRegion.Head, Art: new PartArt(ArtMapping.Warp))],
            new SortedDictionary<string, ColorValue> { ["hat"] = ColorValue.FromHex("#112233") }, ["default"]), new Dictionary<string, ArtFile> { ["variants/default/front.svg"] = ArtFile.Svg(Drawing) });
        var alice = CharacterDefinition.Create("Alice") with
        {
            Id = CharacterId.FromValue("alice00001"),
            Stickers = new SortedDictionary<string, IReadOnlyList<StickerId>> { ["hat"] = [hat.Id] },
            MyAssetsVersion = "sha256:something",
            Wardrobe = new Wardrobe(new Dictionary<StickerId, StickerAsset> { [hat.Id] = hat }, new Dictionary<string, ArtFile> { ["dots.png"] = ArtFile.Png(PlainPng) })
        };
        var look = new CharacterRevision(CharacterRevisionId.FromValue("look000001"), alice.Id, "Winter", [], [], null, null);
        return alice with { Revisions = new Dictionary<CharacterRevisionId, CharacterRevision> { [look.Id] = look } };
    }

    private static ObjectGroup Rocket(byte[]? picture = null)
    {
        var file = ArtFile.Png(picture ?? PlainPng);
        var name = IssueArt.NameFor(file, "png");
        return new ObjectGroup(ObjectGroupId.FromValue("rocket0001"), "Rocket",
            [new PictureElement(ElementId.FromValue("rocket0001_0"), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name)]) { ArtFiles = new Dictionary<string, ArtFile> { [name] = file } };
    }

    private static ShapeAsset Star() => new(ShapeAssetId.FromValue("star000001"), "Star", ModuleShapes.Triangle());

    private static SharedAssets Crew(params AssetPackMember[] missing)
    {
        var all = new SharedAssets([Alice()], [Rocket()], [Star()]);
        return all with { Pack = new AssetPack(AssetPackId.FromValue("crew000001"), "Space Cats crew", [.. all.Members, .. missing]) };
    }

    // ---------------------------------------------------------------- making a file and changing it

    private static List<(string Path, byte[] Bytes)> Entries(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        return zip.Entries.Select(e =>
        {
            using var stream = e.Open();
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            return (e.FullName, memory.ToArray());
        }).ToList();
    }

    private static byte[] Zip(IEnumerable<(string Path, byte[] Bytes)> entries, Action<ZipArchiveEntry>? each = null)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in entries)
            {
                var entry = zip.CreateEntry(path);
                each?.Invoke(entry);
                using var stream = entry.Open();
                stream.Write(bytes);
            }
        }
        return output.ToArray();
    }

    private static byte[] With(string path, byte[] bytes) => Zip([.. Entries(AssetShareFile.Pack(Crew(), "1.0")), (path, bytes)]);

    private static byte[] With(string path, string text) => With(path, Encoding.UTF8.GetBytes(text));

    /// <summary>The crew's file with the entry whose path ends so changed.</summary>
    private static byte[] Changed(string ending, Func<string, string> change, Func<string, string>? rename = null)
    {
        var entries = Entries(AssetShareFile.Pack(Crew(), "1.0"));
        var at = entries.FindIndex(e => e.Path.EndsWith(ending, StringComparison.Ordinal));
        var before = Encoding.UTF8.GetString(entries[at].Bytes);
        var after = change(before);
        Assert.True(after != before || rename != null, "the test's change changed nothing");
        entries[at] = (rename?.Invoke(entries[at].Path) ?? entries[at].Path, Encoding.UTF8.GetBytes(after));
        return Zip(entries);
    }

    private static void Refused(byte[] file, string reason)
    {
        var refusal = Assert.Throws<ShareFileException>(() => AssetShareFile.Unpack(file));
        Assert.Contains(reason, refusal.Reason, StringComparison.Ordinal);
        Assert.Equal(ShareFileException.DamagedMessage, refusal.Message);
    }

    // ---------------------------------------------------------------- what's shared

    [Fact]
    public void Everything_comes_back_with_its_ids_and_fingerprints()
    {
        var crew = Crew();
        var back = AssetShareFile.Unpack(AssetShareFile.Pack(crew, "1.0"));

        Assert.Equal(crew.Members, back.Members);
        Assert.Equal(AssetFingerprint.CharacterFingerprint(crew.Characters[0]), AssetFingerprint.CharacterFingerprint(back.Characters[0]));
        Assert.Equal(AssetFingerprint.ObjectGroupFingerprint(crew.Groups[0]), AssetFingerprint.ObjectGroupFingerprint(back.Groups[0]));
        Assert.Equal(AssetFingerprint.ShapeFingerprint(crew.Shapes[0]), AssetFingerprint.ShapeFingerprint(back.Shapes[0]));
        Assert.Equal("Space Cats crew", back.Pack!.Name);
        Assert.Equal(3, back.Pack.Members.Count);
    }

    [Fact]
    public void The_same_things_give_the_same_bytes_whatever_order_they_were_picked_in()
    {
        var bob = CharacterDefinition.Create("Bob");
        Assert.Equal(AssetShareFile.Pack(new SharedAssets([Alice(), bob], [], []), "1.0"), AssetShareFile.Pack(new SharedAssets([bob, Alice()], [], []), "1.0"));
        Assert.Equal(AssetShareFile.ManifestFileName, Entries(AssetShareFile.Pack(Crew(), "1.0"))[0].Path);
    }

    [Fact]
    public void A_pack_lists_only_what_is_in_the_file()
    {
        var back = AssetShareFile.Unpack(AssetShareFile.Pack(Crew(missing: new AssetPackMember(AssetKind.Character, "gone000001")), "1.0"));
        Assert.Equal(3, back.Pack!.Members.Count);
    }

    [Fact]
    public void Nothing_about_whoever_made_it_goes_along()
    {
        var chunk = "Author\0Jane Doe"u8.ToArray();
        byte[] signed = [.. PlainPng[..33], 0, 0, 0, (byte)chunk.Length, .. "tEXt"u8, .. chunk, 1, 2, 3, 4, .. PlainPng[33..], .. "C:\\Users\\jane"u8];
        var drawn = Drawing.Replace("<rect", """
            <!-- jane's --><metadata><creator>Jane Doe</creator></metadata><rect onclick="x()"
            """, StringComparison.Ordinal).Replace("<svg ", """
            <svg xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" xmlns:sodipodi="http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd" sodipodi:docname="jane.svg" inkscape:export-filename="/home/jane/hat.png" 
            """, StringComparison.Ordinal);
        var alice = Alice();
        var hat = alice.Wardrobe.Stickers.Values.Single();
        alice = alice with
        {
            Wardrobe = alice.Wardrobe.With(hat with { Files = new Dictionary<string, ArtFile> { ["variants/default/front.svg"] = ArtFile.Svg(drawn), ["notes.txt"] = ArtFile.Png("jane"u8.ToArray()) } })
        };
        var shared = new SharedAssets([alice], [Rocket(signed)], []);

        var file = AssetShareFile.Pack(shared, "1.0");
        foreach (var (path, bytes) in Entries(file))
        {
            Assert.DoesNotContain("jane", Encoding.Latin1.GetString(bytes), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("sha256", Encoding.Latin1.GetString(bytes), StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("notes", path, StringComparison.Ordinal);
        }
        var back = AssetShareFile.Unpack(file);
        // The cleaned picture has the name of what it is now, and it's what the group shows.
        Assert.Equal(PlainPng, Assert.Single(back.Groups[0].ArtFiles).Value.Bytes);
        Assert.Equal(Assert.Single(back.Groups[0].ArtFiles).Key, ((PictureElement)back.Groups[0].Children[0]).ArtFileName);
        // And whoever made it still has the same thing, as far as sharing goes.
        Assert.Equal(SharedForm.Fingerprint(alice), SharedForm.Fingerprint(back.Characters[0]));
        Assert.Equal(SharedForm.Fingerprint(shared.Groups[0]), SharedForm.Fingerprint(back.Groups[0]));
    }

    [Fact]
    public void A_photo_loses_where_it_was_taken_but_not_which_way_up_it_goes()
    {
        byte[] exif = [.. "Exif\0\0II*\0"u8, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0, .. "GPS here"u8];
        byte[] photo = [0xFF, 0xD8, 0xFF, 0xE1, 0, (byte)(exif.Length + 2), .. exif, 0xFF, 0xFE, 0, 6, .. "jane"u8, 0xFF, 0xDA, 0, 2, 1, 0xFF, 0, 2, 0xFF, 0xD9, .. "video"u8];
        var clean = SharedArt.Clean(ArtFile.Png(photo)).Bytes!;
        var text = Encoding.Latin1.GetString(clean);
        Assert.DoesNotContain("GPS", text, StringComparison.Ordinal);
        Assert.DoesNotContain("jane", text, StringComparison.Ordinal);
        Assert.EndsWith("\u00FF\u00D9", text, StringComparison.Ordinal);
        Assert.Equal([0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, 6], clean[22..32]);
        Assert.Same(clean, SharedArt.Clean(ArtFile.Png(clean)).Bytes);
    }

    // ---------------------------------------------------------------- hostile files

    [Theory]
    [InlineData("notes.txt", "unknown folder")]
    [InlineData("issues/x/issue.json", "unknown folder")]
    [InlineData("/etc/passwd", "unsafe path")]
    [InlineData("characters/../../evil.json", "unsafe path")]
    [InlineData("characters\\..\\evil.json", "unsafe path")]
    [InlineData("C:/evil.json", "unsafe path")]
    [InlineData("characters/alice00001-alice/patterns/a.png:hidden", "unsafe path")]
    [InlineData("characters/alice00001-alice/patterns/nul.png", "unsafe path")]
    [InlineData("characters/alice00001-alice/patterns/dots.png ", "unsafe path")]
    [InlineData("characters/alice00001-alice/patterns/\u202Egnp.exe.png", "unsafe path")]
    [InlineData("characters/alice00001-alice/patterns/DOTS.png", "two entries with one name")]
    [InlineData("characters/alice00001-alice/patterns/dots.png", "two entries with one name")]
    [InlineData("characters/alice00001-alice/patterns/run.exe", "pattern that isn't art")]
    [InlineData("characters/alice00001-alice/stickers/hat0000001-hat/variants/default/front.html", "sticker file that isn't art")]
    [InlineData("characters/alice00001-alice/stickers/hat0000001-hat/notes.svg", "sticker file that isn't art")]
    [InlineData("characters/alice00001-alice/readme.json", "belongs to nothing")]
    [InlineData("characters/alice00001-again/character.json", "two things with one id")]
    [InlineData("characters/ALICE00001-alice/character.json", "two entries with one name")]
    [InlineData("characters/BOB0000001-bob/character.json", "without a plain id")]
    [InlineData("characters/b.o.b-bob/character.json", "without a plain id")]
    [InlineData("characters/bob0000001-bob/", "unsafe path")]
    [InlineData("characters/bob0000001-bob/patterns/a.png", "something missing")]
    [InlineData("characters/loose.json", "file where a folder belongs")]
    [InlineData("shapes/dir0000001-dir/shape.json", "file where a folder belongs")]
    [InlineData("objects/rocket0001-rocket/art/0123456789abcdef.png", "picture nothing uses")]
    public void An_entry_that_does_not_belong_refuses_the_whole_file(string path, string reason) => Refused(With(path, PlainPng), reason);

    [Fact]
    public void Links_are_refused()
    {
        var entries = Entries(AssetShareFile.Pack(Crew(), "1.0"));
        Refused(Zip(entries, e =>
        {
            if (e.FullName.EndsWith("dots.png", StringComparison.Ordinal))
                e.ExternalAttributes = unchecked((int)0xA1FF0000);
        }), "isn't a file");
    }

    [Fact]
    public void Too_many_entries_are_refused_before_they_are_read()
    {
        var entries = Enumerable.Range(0, AssetShareFile.MaxEntries + 1).Select(i => ($"characters/a-a/patterns/{i}.png", Array.Empty<byte>()));
        Refused(Zip(entries), "too many entries");
    }

    [Fact]
    public void A_file_that_unpacks_into_too_much_is_refused_by_what_comes_out()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, bytes) in Entries(AssetShareFile.Pack(Crew(), "1.0")))
            {
                using var stream = zip.CreateEntry(path).Open();
                stream.Write(bytes);
            }
            using var bomb = zip.CreateEntry("characters/alice00001-alice/patterns/bomb.png").Open();
            var zeros = new byte[1_000_000];
            for (var written = 0L; written <= AssetShareFile.MaxUnpackedBytes; written += zeros.Length)
                bomb.Write(zeros);
        }
        var file = output.ToArray();
        Assert.True(file.Length < 2_000_000);
        Refused(file, "too much in it");
        // Its header saying it's tiny doesn't get it in either.
        Lie(file, "bomb.png", 10);
        var refusal = Assert.Throws<ShareFileException>(() => AssetShareFile.Unpack(file));
        Assert.Equal(ShareFileException.DamagedMessage, refusal.Message);
    }

    /// <summary>Has the file's directory claim another unpacked size for an entry.</summary>
    private static void Lie(byte[] file, string ending, int size)
    {
        var name = Encoding.ASCII.GetBytes(ending);
        var at = file.AsSpan().LastIndexOf(name) + name.Length;
        for (var header = at; header > 0; header--)
        {
            if (!file.AsSpan(header).StartsWith("PK\u0001\u0002"u8))
                continue;
            BitConverter.TryWriteBytes(file.AsSpan(header + 24), size);
            return;
        }
        Assert.Fail("no header");
    }

    [Fact]
    public void Something_that_is_no_zip_or_a_cut_off_or_changed_one_is_refused()
    {
        Refused([], "not a zip");
        Refused("hello"u8.ToArray(), "not a zip");
        var file = AssetShareFile.Pack(Crew(), "1.0");
        Refused(file[..(file.Length / 2)], "not a zip");
        Refused(Zip([("characters/a-a/character.json", [])]), "no manifest");
        // One flipped bit anywhere in the packed data.
        for (var i = 200; i < file.Length / 2; i += 37)
        {
            var changed = (byte[])file.Clone();
            changed[i] ^= 4;
            try
            {
                var back = AssetShareFile.Unpack(changed);
                Assert.Equal(Entries(file).Select(e => e.Bytes), Entries(AssetShareFile.Pack(back, "1.0")).Select(e => e.Bytes)); // it was in something nobody reads
            }
            catch (ShareFileException)
            {
            }
        }
    }

    [Theory]
    [InlineData("{\"format\": 2}")]
    [InlineData("{\"format\": 99, \"anything\": []}")]
    public void A_newer_format_says_so_even_with_folders_nobody_knows_yet(string manifest)
    {
        var file = Zip([(AssetShareFile.ManifestFileName, Encoding.UTF8.GetBytes(manifest)), ("holograms/x.holo", [])]);
        Assert.Equal(ShareFileException.NewerMessage, Assert.Throws<ShareFileException>(() => AssetShareFile.Unpack(file)).Message);
    }

    [Theory]
    [InlineData("backgrounds/nebula0001-nebula/background.json")]
    [InlineData("stickers/hat0000001-hat/sticker.json")]
    public void Kinds_that_are_planned_but_not_shared_yet_are_from_a_newer_version(string path) =>
        Assert.Equal(ShareFileException.NewerMessage, Assert.Throws<ShareFileException>(() => AssetShareFile.Unpack(With(path, "{}"))).Message);

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"format\": 0}")]
    [InlineData("{\"format\": \"1\"}")]
    [InlineData("[1]")]
    [InlineData("nonsense")]
    public void A_manifest_without_a_format_is_refused(string manifest) =>
        Refused(Changed(AssetShareFile.ManifestFileName, _ => manifest), "");

    [Theory]
    [InlineData("character.json", "\"id\": \"alice00001\"", "\"id\": \"bob0000001\"", "another id")]
    [InlineData("character.json", "\"id\": \"alice00001\"", "\"id\": \"../../evil\"", "unreadable")]
    [InlineData("character.json", "\"name\": \"Alice\"", "\"name\": null", "null")]
    [InlineData("character.json", "\"name\": \"Alice\",", "", "unreadable")]
    [InlineData("character.json", "\"name\": \"Alice\"", "\"name\": \"A\\nlice\"", "name")]
    [InlineData("character.json", "\"skeleton\"", "\"skeletons\"", "unreadable")]
    [InlineData("group.json", "\"width\": 20", "\"width\": 1e300", "out of range")]
    [InlineData("group.json", "\"width\": 20", "\"width\": 1e999", "out of range")]
    [InlineData("group.json", "\"kind\": \"picture\"", "\"kind\": \"program\"", "unreadable")]
    [InlineData("group.json", ".png\"", ".exe\"", "bad name")]
    [InlineData("group.json", "\"artFileName\": \"", "\"artFileName\": \"../", "bad name")]
    [InlineData("star000001-star.json", "\"anchors\": [", "\"anchors\": [], \"unused\": [", "without an outline")]
    [InlineData("crew000001-space-cats-crew.json", "alice00001", "mallory001", "isn't there")]
    [InlineData("crew000001-space-cats-crew.json", "\"kind\": \"character\"", "\"kind\": \"virus\"", "unreadable")]
    public void Json_that_says_something_wrong_is_refused(string file, string from, string to, string reason) =>
        Refused(Changed(file, json => json.Replace(from, to, StringComparison.Ordinal)), reason);

    [Fact]
    public void Json_nested_without_end_and_a_burst_of_speed_lines_without_end_are_refused()
    {
        Refused(Changed("character.json", _ => new string('[', 100_000)), "unreadable");
        var lines = new ObjectGroup(ObjectGroupId.FromValue("lines00001"), "Lines", [new SpeedLinesElement(ElementId.FromValue("l"), ElementLayer.Foreground, new Rect2D(0, 0, 9, 9), new SpeedLinesStyle(ColorValue.FromHex("#000000"), Count: 900_000))]);
        Refused(AssetShareFile.Pack(new SharedAssets([], [lines], []), "1.0"), "speed lines");
    }

    [Fact]
    public void Two_packs_in_one_file_are_refused()
    {
        var pack = Entries(AssetShareFile.Pack(Crew(), "1.0")).Single(e => e.Path.StartsWith("packs/", StringComparison.Ordinal));
        Refused(With("packs/other00001-other.json", Encoding.UTF8.GetString(pack.Bytes).Replace("crew000001", "other00001", StringComparison.Ordinal)), "more than one pack");
    }

    [Fact]
    public void A_picture_that_is_not_one_or_not_the_one_its_name_says_is_refused()
    {
        Refused(Changed("dots.png", _ => "MZ this is a program"), "picture that isn't one");
        var entries = Entries(AssetShareFile.Pack(Crew(), "1.0"));
        var at = entries.FindIndex(e => e.Path.StartsWith("objects/", StringComparison.Ordinal) && e.Path.EndsWith(".png", StringComparison.Ordinal));
        entries[at] = (entries[at].Path, [.. PlainPng, 0]);
        Refused(Zip(entries), "isn't the one its name says");
    }

    [Theory]
    [InlineData("""<use id="a" href="#a"/>""", "contains itself")]
    [InlineData("""<g id="a"><use href="#b"/></g><g id="b"><use href="#a"/></g>""", "contains itself")]
    [InlineData("""<clipPath id="c"><path clip-path="url(#c)" d="M0,0h9v9z"/></clipPath><rect clip-path="url(#c)"/>""", "contains itself")]
    [InlineData("""<style>.x{clip-path:url( '#c' )}</style><clipPath id="c"><path class="x" d="M0,0h9v9z"/></clipPath>""", "contains itself")]
    [InlineData("""<script>alert(1)</script>""", "<script>")]
    [InlineData("""<rect onload="alert(1)"/>""", "script")]
    [InlineData("""<image href="file:///etc/passwd"/>""", "<image>")]
    [InlineData("""<use href="http://example.com/x.svg#a"/>""", "outside")]
    [InlineData("""<rect fill="url(http://example.com/x)"/>""", "outside")]
    [InlineData("""<rect style="fill:u\72l(http://example.com/x)"/>""", "escaped")]
    [InlineData("""<style>@import url(http://example.com/x.css);</style>""", "outside")]
    [InlineData("""<foreignObject/>""", "<foreignObject>")]
    [InlineData("""<rect""", "XML")]
    public void A_drawing_that_loops_or_reaches_outside_itself_is_refused(string content, string reason) =>
        Refused(Changed("front.svg", _ => $"""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">{content}</svg>"""), reason);

    [Fact]
    public void A_drawing_that_unfolds_or_nests_without_end_is_refused()
    {
        Refused(Changed("front.svg", s => "<!DOCTYPE svg [<!ENTITY a \"aaaa\"><!ENTITY b \"&a;&a;&a;\">]>" + s), "XML");
        Refused(Changed("front.svg", s => s.Replace("<rect", string.Concat(Enumerable.Repeat("<g>", 5000)) + "<rect", StringComparison.Ordinal)), "too deep");
        // Ten of the one before, twelve times over.
        var laughs = string.Concat(Enumerable.Range(1, 12).Select(n => $"<g id=\"l{n}\">{string.Concat(Enumerable.Repeat($"<use href=\"#l{n - 1}\"/>", 10))}</g>"));
        Refused(Changed("front.svg", s => s.Replace("<rect", "<g id=\"l0\"/>" + laughs + "<rect", StringComparison.Ordinal)), "unfolds");
        // Each using the next, a thousand long.
        var chain = string.Concat(Enumerable.Range(0, 1000).Select(n => $"<g id=\"c{n}\"><use href=\"#c{n + 1}\"/></g>"));
        Refused(Changed("front.svg", s => s.Replace("<rect", chain + "<rect", StringComparison.Ordinal)), "too deep");
    }

    [Fact]
    public void A_drawing_from_an_ordinary_editor_is_shared()
    {
        const string illustrator = """
            <?xml version="1.0" encoding="utf-8"?>
            <!-- Generator: Adobe Illustrator -->
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [ <!ENTITY ns_svg "http://www.w3.org/2000/svg"> ]>
            <svg xmlns="&ns_svg;" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 10 10">
            <style type="text/css">.st0{clip-path:url(#SVGID_2_);} .st1{fill:url(#SVGID_3_);}</style>
            <defs><rect id="SVGID_1_" width="10" height="10"/></defs><clipPath id="SVGID_2_"><use xlink:href="#SVGID_1_" style="overflow:visible;"/></clipPath>
            <linearGradient id="SVGID_3_"><stop offset="0" style="stop-color:#FFFFFF"/></linearGradient>
            <g class="st0"><path class="st1" d="M0,0h9v9z"/></g></svg>
            """;
        var clean = SharedSvg.Clean(ArtFile.Svg(illustrator));
        Assert.Null(SharedSvg.Problem(clean.Text!));
        Assert.Contains("clip-path:url(#SVGID_2_)", clean.Text, StringComparison.Ordinal);
        Assert.Same(clean, SharedSvg.Clean(clean));
        var plain = ArtFile.Svg(Drawing);
        Assert.Same(plain, SharedSvg.Clean(plain));
    }

    // ---------------------------------------------------------------- the disk

    [Fact]
    public void A_save_that_fails_leaves_the_file_that_was_there()
    {
        var path = Path.Combine(_root, "crew.stpack");
        AssetShareFile.WriteFile(path, [1, 2, 3]);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(path));
        AssetShareFile.WriteFile(path, [4]);
        Assert.Equal([4], File.ReadAllBytes(path));

        Directory.CreateDirectory(Path.Combine(_root, "taken.stpack", "x"));
        Assert.ThrowsAny<Exception>(() => AssetShareFile.WriteFile(Path.Combine(_root, "taken.stpack"), [5]));
        Assert.Equal(["crew.stpack", "taken.stpack"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName).Order());
    }

    private string[] Everything() => Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Order().Select(f => f + ":" + Convert.ToBase64String(File.ReadAllBytes(f))).ToArray();

    [Fact]
    public void Saving_together_is_all_or_nothing()
    {
        var assets = new MyAssets(_root);
        assets.SaveCharacter(Alice() with { Name = "Old Alice" });
        File.WriteAllText(Path.Combine(_root, "shapes"), "a file where the shapes' folder goes"); // so the last thing can't be put in its place
        var before = Everything();
        var crew = Crew();
        var replaceAlice = new HashSet<AssetPackMember> { crew.Members.First() };

        Assert.ThrowsAny<IOException>(() => assets.SaveTogether(crew.Characters, crew.Groups, crew.Shapes, crew.Pack, replaceAlice));
        Assert.Equal(before, Everything());
        Assert.Empty(assets.ListObjectGroups());

        File.Delete(Path.Combine(_root, "shapes"));
        // Something that's there and wasn't said to be replaced isn't.
        Assert.Throws<IOException>(() => assets.SaveTogether(crew.Characters, crew.Groups, crew.Shapes, crew.Pack, new HashSet<AssetPackMember>()));
        Assert.Equal("Old Alice", Assert.Single(assets.ListCharacters()).Name);
        Assert.Empty(assets.ListObjectGroups());

        assets.SaveTogether(crew.Characters, crew.Groups, crew.Shapes, crew.Pack, replaceAlice);
        Assert.Equal("Alice", Assert.Single(assets.ListCharacters()).Name);
        Assert.EndsWith("-old-alice", Assert.Single(Directory.EnumerateDirectories(Path.Combine(_root, "characters"))), StringComparison.Ordinal); // folders keep their names
        Assert.Single(assets.ListObjectGroups());
        Assert.Single(assets.ListShapes());
        Assert.Equal(3, Assert.Single(assets.ListPacks()).Members.Count);
        Assert.Equal(["characters", "objects", "packs", "shapes"], Directory.EnumerateFileSystemEntries(_root).Select(Path.GetFileName).Order());
    }
}

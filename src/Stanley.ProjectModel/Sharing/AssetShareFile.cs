using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Poses;
using Stanley.ProjectModel.Serialization;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Sharing;

/// <summary>
/// A <c>.stpack</c> file (docs/asset-packs.md §7.4, §10.3): a zip of things from My Assets, in
/// the folders they have there, with <c>stanley-assets.json</c> first.
///
/// Whoever opens one doesn't know who made it, so <see cref="Unpack"/> believes nothing in it:
/// the whole file is read and checked in memory, by what's really there rather than what its
/// headers say, and either all of it is good or a <see cref="ShareFileException"/> refuses it.
/// Nothing touches the disk here, and no path in the file is ever used as one - what comes out
/// are Stanley's own objects, saved later under names Stanley makes. What can't be told without
/// drawing (whether a picture decodes, say) is for the caller to check.
/// </summary>
public static class AssetShareFile
{
    public const string Extension = "stpack";
    public const string ManifestFileName = "stanley-assets.json";

    /// <summary>
    /// The version of the layout, raised when an older Stanley couldn't read a file any more. Stickers,
    /// patterns, backgrounds and poses came later without raising it: every version that opens these
    /// files has known their folders from the start, and calls a file with one newer. The next kind
    /// has no such place kept for it, so it raises this.
    /// </summary>
    public const int Format = 1;

    public const long MaxFileBytes = 200_000_000;
    public const int MaxEntries = 5_000;
    public const long MaxUnpackedBytes = 300_000_000;
    private const long MaxJsonBytes = 16_000_000;
    private const int MaxNameLength = 200;
    private const int MaxTextLength = 20_000;

    /// <summary>More parts, or ways to wear it, than anyone draws: each is drawn to try it out.</summary>
    private const int MaxStickerParts = 100;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static bool HasExtension(string path) => string.Equals(Path.GetExtension(path), "." + Extension, StringComparison.OrdinalIgnoreCase);

    // ---------------------------------------------------------------- writing

    /// <summary>
    /// The file's bytes. The same things written by the same version give the same bytes: sorted
    /// entries, a fixed date, and nothing about the computer or the comic they came from
    /// (<see cref="SharedForm"/>).
    /// </summary>
    /// <param name="stanley">The version writing it.</param>
    public static byte[] Pack(SharedAssets assets, string stanley)
    {
        var entries = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        void Json<T>(string path, T value) => entries[path] = Utf8.GetBytes(ProjectJson.Serialize(value) + "\n");

        void StickerIn(string parent, StickerAsset asset)
        {
            var stickerDir = $"{parent}{ProjectPaths.StickersDirName}/{ShareFileNames.Folder(asset.Id.Value, asset.Sticker.Name)}";
            Json($"{stickerDir}/{ProjectPaths.StickerFileName}", asset.Sticker);
            foreach (var (path, file) in asset.Files)
                entries[$"{stickerDir}/{path}"] = file.ToBytes();
        }

        foreach (var character in assets.Characters.Select(SharedForm.Of))
        {
            var dir = $"{ProjectPaths.CharactersDirName}/{ShareFileNames.Folder(character.Id.Value, character.Name)}";
            Json($"{dir}/{ProjectPaths.CharacterFileName}", character);
            foreach (var asset in character.Wardrobe.Stickers.Values)
                StickerIn($"{dir}/", asset);
            foreach (var (name, tile) in character.Wardrobe.Tiles)
                entries[$"{dir}/{ProjectPaths.PatternsDirName}/{name}"] = tile.ToBytes();
            foreach (var look in character.Revisions.Values)
                Json($"{dir}/{ProjectPaths.RevisionsDirName}/{ShareFileNames.Folder(look.Id.Value, look.Name)}.json", look);
        }
        foreach (var group in assets.Groups.Select(SharedForm.Of))
        {
            var dir = $"{ProjectPaths.ObjectsDirName}/{ShareFileNames.Folder(group.Id.Value, group.Name)}";
            Json($"{dir}/{ProjectPaths.GroupFileName}", group);
            foreach (var (name, art) in group.ArtFiles)
                entries[$"{dir}/{ProjectPaths.ArtDirName}/{name}"] = art.ToBytes();
        }
        foreach (var shape in assets.Shapes.Select(SharedForm.Of))
            Json($"{ProjectPaths.ShapesDirName}/{ShareFileNames.Folder(shape.Id.Value, shape.Name)}.json", shape);
        foreach (var sticker in assets.Stickers.Select(SharedForm.Of))
            StickerIn("", sticker);
        foreach (var pattern in assets.Patterns.Select(SharedForm.Of))
        {
            var dir = $"{ProjectPaths.PatternsDirName}/{ShareFileNames.Folder(pattern.Id.Value, pattern.Name)}";
            Json($"{dir}/{ProjectPaths.PatternFileName}", pattern);
            entries[$"{dir}/{pattern.TileFileName}"] = pattern.Tile.ToBytes();
        }
        foreach (var background in assets.Backgrounds.Select(SharedForm.Of))
        {
            var dir = $"{ProjectPaths.BackgroundsDirName}/{ShareFileNames.Folder(background.Id.Value, background.Name)}";
            Json($"{dir}/{ProjectPaths.BackgroundFileName}", background);
            foreach (var (name, art) in background.ArtFiles)
                entries[$"{dir}/{ProjectPaths.ArtDirName}/{name}"] = art.ToBytes();
        }
        foreach (var pose in assets.Poses)
            Json($"{ProjectPaths.PosesDirName}/{ShareFileNames.Folder(pose.Id.Value, pose.Name)}.json", pose);
        if (assets.Pack is { } pack)
        {
            // Only what's in the file: a pack can list things that aren't in My Assets any more.
            var there = assets.Members.ToHashSet();
            Json($"{ProjectPaths.PacksDirName}/{ShareFileNames.Folder(pack.Id.Value, pack.Name)}.json",
                pack with { Members = pack.Members.Where(there.Contains).Distinct().OrderBy(m => m.Kind).ThenBy(m => m.Id, StringComparer.Ordinal).ToList() });
        }

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Entry(string path, byte[] bytes)
            {
                var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using var stream = entry.Open();
                stream.Write(bytes);
            }

            Entry(ManifestFileName, Manifest(stanley));
            foreach (var (path, bytes) in entries)
                Entry(path, bytes);
        }
        return output.ToArray();
    }

    private static byte[] Manifest(string stanley)
    {
        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber("format", Format);
            json.WriteString("stanley", stanley);
            json.WriteEndObject();
        }
        output.WriteByte((byte)'\n');
        return output.ToArray();
    }

    /// <summary>Writes the finished file beside <paramref name="path"/> first and then puts it in its place, so one that's there already survives a full disk.</summary>
    public static void WriteFile(string path, byte[] file)
    {
        var full = Path.GetFullPath(path);
        var temporary = Path.Combine(Path.GetDirectoryName(full)!, $".{EntityIdValue.NewToken()}.tmp");
        try
        {
            File.WriteAllBytes(temporary, file);
            File.Move(temporary, full, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The write's own problem is the one to tell.
            }
            throw;
        }
    }

    // ---------------------------------------------------------------- reading

    public static byte[] ReadFile(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > MaxFileBytes)
            throw ShareFileException.Damaged("file too big");
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>What's in the file, or a <see cref="ShareFileException"/> if anything at all is wrong with it.</summary>
    public static SharedAssets Unpack(byte[] file)
    {
        try
        {
            if (file.LongLength > MaxFileBytes)
                throw ShareFileException.Damaged("file too big");
            ZipDirectory.Check(file, MaxEntries);
            using var zip = new ZipArchive(new MemoryStream(file, writable: false), ZipArchiveMode.Read);
            CheckFormat(zip);
            return new Reader(Entries(zip)).Read();
        }
        catch (ShareFileException)
        {
            throw;
        }
        catch (Exception e) when (StoreReads.IsUnreadable(e) || e is NullReferenceException or InvalidOperationException or KeyNotFoundException or OverflowException)
        {
            throw ShareFileException.Damaged("unreadable: " + e.Message, e);
        }
    }

    // Before anything else, as a later version may well break the rules this one has.
    private static void CheckFormat(ZipArchive zip)
    {
        if (zip.Entries.Count == 0 || zip.Entries[0].FullName != ManifestFileName)
            throw ShareFileException.Damaged("no manifest");
        var left = 100_000L;
        using var manifest = JsonDocument.Parse(Bytes(zip.Entries[0], ref left));
        if (manifest.RootElement.ValueKind != JsonValueKind.Object || !manifest.RootElement.TryGetProperty("format", out var format)
            || format.ValueKind != JsonValueKind.Number || !format.TryGetInt32(out var number) || number < 1)
            throw ShareFileException.Damaged("no format in the manifest");
        if (number > Format)
            throw ShareFileException.Newer($"format {number}");
    }

    /// <summary>Every entry but the manifest, its name checked and its bytes read, by path.</summary>
    private static Dictionary<string, byte[]> Entries(ZipArchive zip)
    {
        // Two names that differ only in case are one file on Windows and a Mac.
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var path = entry.FullName;
            var parts = path.Split('/');
            if (!parts.All(ShareFileNames.IsSafeSegment))
                throw ShareFileException.Damaged("unsafe path");
            if (!names.Add(path))
                throw ShareFileException.Damaged("two entries with one name");
            // Unix keeps a file's type here: anything but an ordinary file (a link, a device) has no business in this.
            var type = (entry.ExternalAttributes >> 16) & 0xF000;
            if (type is not (0 or 0x8000) || (entry.ExternalAttributes & 0x410) != 0)
                throw ShareFileException.Damaged("entry that isn't a file");
            if (path != ManifestFileName && !(parts.Length > 1
                         && parts[0] is ProjectPaths.CharactersDirName or ProjectPaths.ObjectsDirName or ProjectPaths.ShapesDirName or ProjectPaths.PacksDirName or ProjectPaths.StickersDirName
                             or ProjectPaths.PatternsDirName or ProjectPaths.BackgroundsDirName or ProjectPaths.PosesDirName))
                throw ShareFileException.Damaged("unknown folder");
        }

        var left = MaxUnpackedBytes;
        var entries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries.Skip(1))
            entries[entry.FullName] = Bytes(entry, ref left);
        return entries;
    }

    /// <summary>Unpacks one entry, stopping as soon as there's more than there may be - what its header says it holds is only compared after.</summary>
    private static byte[] Bytes(ZipArchiveEntry entry, ref long left)
    {
        using var stream = entry.Open();
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            left -= read;
            if (left < 0)
                throw ShareFileException.Damaged("too much in it");
            output.Write(buffer, 0, read);
        }
        var bytes = output.ToArray();
        if (bytes.LongLength != entry.Length || Crc32.Of(bytes) != entry.Crc32)
            throw ShareFileException.Damaged("entry that isn't what its header says");
        return bytes;
    }

    /// <summary>Makes assets of the entries. Each is taken as it's used, so whatever is left at the end had no place in the file.</summary>
    private sealed class Reader(Dictionary<string, byte[]> entries)
    {
        private readonly HashSet<string> _unused = [.. entries.Keys];

        public SharedAssets Read()
        {
            var characters = Folders(ProjectPaths.CharactersDirName).Select(f => Character(f.Id, f.Path)).ToList();
            var groups = Folders(ProjectPaths.ObjectsDirName).Select(f => Group(f.Id, f.Path)).ToList();
            var shapes = Files(ProjectPaths.ShapesDirName).Select(f => Shape(f.Id, f.Path)).ToList();
            var stickers = Folders(ProjectPaths.StickersDirName).Select(f => OwnSticker(f.Id, f.Path)).ToList();
            var patterns = Folders(ProjectPaths.PatternsDirName).Select(f => Pattern(f.Id, f.Path)).ToList();
            var backgrounds = Folders(ProjectPaths.BackgroundsDirName).Select(f => Background(f.Id, f.Path)).ToList();
            var poses = Files(ProjectPaths.PosesDirName).Select(f => Pose(f.Id, f.Path)).ToList();
            var packs = Files(ProjectPaths.PacksDirName).Select(f => Pack(f.Id, f.Path)).ToList();
            if (_unused.Count > 0)
                throw ShareFileException.Damaged("something that belongs to nothing");
            var assets = new SharedAssets(characters, groups, shapes, packs.FirstOrDefault()) { Stickers = stickers, Patterns = patterns, Backgrounds = backgrounds, Poses = poses };
            if (assets.Count == 0)
                throw ShareFileException.Damaged("nothing in it");
            if (packs.Count > 1)
                throw ShareFileException.Damaged("more than one pack");
            if (assets.Pack is { } pack && (pack.Members.Count == 0 || pack.Members.Distinct().Count() != pack.Members.Count || pack.Members.Except(assets.Members).Any()))
                throw ShareFileException.Damaged("pack that lists what isn't there");
            return assets;
        }

        /// <summary>The <c>&lt;id&gt;-slug</c> folders directly in <paramref name="parent"/>, one per id.</summary>
        private List<(string Id, string Path)> Folders(string parent) => Named(parent, isFile: false);

        private List<(string Id, string Path)> Files(string parent) => Named(parent, isFile: true);

        private List<(string Id, string Path)> Named(string parent, bool isFile)
        {
            var found = entries.Keys.Where(k => k.StartsWith(parent + "/", StringComparison.Ordinal))
                .Select(k => k[(parent.Length + 1)..].Split('/'))
                .Select(rest => rest.Length > 1 != isFile && (!isFile || rest[0].EndsWith(".json", StringComparison.Ordinal))
                    ? rest[0]
                    : throw ShareFileException.Damaged("file where a folder belongs, or the other way round"))
                .Distinct(StringComparer.Ordinal)
                .Select(name => (Id: ShareFileNames.IdOf(name) ?? throw ShareFileException.Damaged("name without a plain id"), Path: $"{parent}/{name}"))
                .OrderBy(f => f.Id, StringComparer.Ordinal)
                .ToList();
            if (found.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count() != found.Count)
                throw ShareFileException.Damaged("two things with one id");
            return found;
        }

        private byte[] Take(string path) =>
            _unused.Remove(path) ? entries[path] : throw ShareFileException.Damaged("something missing");

        private CharacterDefinition Character(string id, string dir)
        {
            var character = Json<CharacterDefinition>($"{dir}/{ProjectPaths.CharacterFileName}");
            Same(id, character.Id.Value);
            Name(character.Name);
            var stickers = new Dictionary<StickerId, StickerAsset>();
            foreach (var (stickerId, stickerDir) in Folders($"{dir}/{ProjectPaths.StickersDirName}"))
            {
                var sticker = Sticker(stickerId, stickerDir);
                stickers[sticker.Id] = sticker;
            }
            var tiles = new Dictionary<string, ArtFile>(StringComparer.Ordinal);
            foreach (var name in Under($"{dir}/{ProjectPaths.PatternsDirName}"))
                tiles[ShareFileNames.IsTile(name) ? name : throw ShareFileException.Damaged("pattern that isn't art")] = Art($"{dir}/{ProjectPaths.PatternsDirName}/{name}");
            var looks = new Dictionary<CharacterRevisionId, CharacterRevision>();
            foreach (var (lookId, path) in Files($"{dir}/{ProjectPaths.RevisionsDirName}"))
            {
                var look = Json<CharacterRevision>(path);
                Same(lookId, look.Id.Value);
                Name(look.Name);
                looks[look.Id] = look with { CharacterId = character.Id };
            }
            return character with { MyAssetsVersion = null, Wardrobe = new Wardrobe(stickers, tiles), Revisions = looks };
        }

        private StickerAsset Sticker(string id, string dir)
        {
            var sticker = Json<Sticker>($"{dir}/{ProjectPaths.StickerFileName}");
            Same(id, sticker.Id.Value);
            Name(sticker.Name);
            var files = new Dictionary<string, ArtFile>(StringComparer.Ordinal);
            foreach (var path in Under(dir))
                files[ShareFileNames.IsStickerArt(path) ? path : throw ShareFileException.Damaged("sticker file that isn't art")] = Art($"{dir}/{path}");
            return new StickerAsset(sticker.Normalized(), files);
        }

        /// <summary>A sticker that isn't in a character's wardrobe, so what it says about one means nothing (<see cref="SharedForm.OnItsOwn"/>).</summary>
        private StickerAsset OwnSticker(string id, string dir)
        {
            var asset = Sticker(id, dir);
            if (asset.Sticker.Parts.Count == 0 || asset.Sticker.Parts.Count > MaxStickerParts || asset.Sticker.Variants.Count > MaxStickerParts)
                throw ShareFileException.Damaged("sticker with nothing in it, or without end");
            return asset with { Sticker = SharedForm.OnItsOwn(asset.Sticker) };
        }

        private PatternAsset Pattern(string id, string dir)
        {
            var pattern = Json<PatternAsset>($"{dir}/{ProjectPaths.PatternFileName}");
            Same(id, pattern.Id.Value);
            Name(pattern.Name);
            if (Under(dir) is not [PatternAsset.TileFileStem + ".svg" or PatternAsset.TileFileStem + ".png"] tile)
                throw ShareFileException.Damaged("pattern that isn't one tile");
            return pattern with { Tile = Art($"{dir}/{tile[0]}") };
        }

        private ObjectGroup Group(string id, string dir)
        {
            var group = Json<ObjectGroup>($"{dir}/{ProjectPaths.GroupFileName}");
            Same(id, group.Id.Value);
            Name(group.Name);
            if (group.Children.Count == 0)
                throw ShareFileException.Damaged("empty group");
            foreach (var child in group.Children)
                CheckElement(child);
            return group with { MyAssetsVersion = null, ArtFiles = Pictures(dir, group.Children.SelectMany(PanelElements.ArtFileNames).ToHashSet(StringComparer.Ordinal)) };
        }

        /// <summary>Named after their content, all of them: a comic knows its pictures by name, and one of somebody else's mustn't pass for one of its own.</summary>
        private Dictionary<string, ArtFile> Pictures(string dir, HashSet<string> wanted)
        {
            if (!wanted.All(IssueArt.IsValidName))
                throw ShareFileException.Damaged("picture with a bad name");
            var art = new Dictionary<string, ArtFile>(StringComparer.Ordinal);
            foreach (var name in Under($"{dir}/{ProjectPaths.ArtDirName}"))
            {
                if (!wanted.Contains(name))
                    throw ShareFileException.Damaged("picture nothing uses");
                var file = Art($"{dir}/{ProjectPaths.ArtDirName}/{name}");
                if (name != IssueArt.NameFor(file, Path.GetExtension(name)))
                    throw ShareFileException.Damaged("picture that isn't the one its name says");
                art[name] = file;
            }
            return art;
        }

        private BackgroundAsset Background(string id, string dir)
        {
            var asset = Json<BackgroundAsset>($"{dir}/{ProjectPaths.BackgroundFileName}");
            Same(id, asset.Id.Value);
            Name(asset.Name);
            HashSet<string> wanted = asset.Background switch
            {
                ColorBackground or GradientBackground => [],
                InlineBackground picture => new(StringComparer.Ordinal) { picture.ArtFileName },
                _ => throw ShareFileException.Damaged("background from a comic that isn't here")
            };
            var art = Pictures(dir, wanted);
            return art.Count == wanted.Count ? asset with { ArtFiles = art } : throw ShareFileException.Damaged("background without its picture");
        }

        private static void CheckElement(PanelElement element)
        {
            switch (element)
            {
                case SpeedLinesElement { Style.Count: < 0 or > 1000 }:
                    throw ShareFileException.Damaged("too many speed lines");
                case GroupElement group:
                    foreach (var child in group.Children)
                        CheckElement(child);
                    break;
            }
        }

        private ShapeAsset Shape(string id, string path)
        {
            var shape = Json<ShapeAsset>(path);
            Same(id, shape.Id.Value);
            Name(shape.Name);
            return shape.Shape.Anchors.Count is >= 3 and <= 5000 ? SharedForm.Of(shape) : throw ShareFileException.Damaged("shape without an outline");
        }

        private Pose Pose(string id, string path)
        {
            var pose = Json<Pose>(path);
            Same(id, pose.Id.Value);
            Name(pose.Name);
            var data = pose.Data;
            // An enum in JSON can be any number, and a bone nobody has can be asked for twice.
            if (!Enum.IsDefined(data.ViewAngle) || data.HeadView is { } head && !Enum.IsDefined(head.Angle)
                || !data.BoneRotations.All(r => Enum.IsDefined(r.Bone) && Math.Abs(r.Degrees) <= 3600)
                || data.BoneRotations.Select(r => r.Bone).Distinct().Count() != data.BoneRotations.Count)
                throw ShareFileException.Damaged("pose of no body");
            if (data.HipsShift is { } shift && (Math.Abs(shift.X) > 10 || Math.Abs(shift.Y) > 10) || Math.Abs(pose.Lift ?? 0) > 10)
                throw ShareFileException.Damaged("pose far off the page");
            if (data.Expression.Count > 100)
                throw ShareFileException.Damaged("face without end");
            foreach (var (slot, variant) in data.Expression)
            {
                Name(slot);
                Name(variant);
            }
            return pose;
        }

        private AssetPack Pack(string id, string path)
        {
            var pack = Json<AssetPack>(path);
            Same(id, pack.Id.Value);
            Name(pack.Name);
            return pack;
        }

        /// <summary>The paths of everything not taken yet in a folder, relative to it.</summary>
        private List<string> Under(string dir) =>
            _unused.Where(k => k.StartsWith(dir + "/", StringComparison.Ordinal)).Select(k => k[(dir.Length + 1)..]).Order(StringComparer.Ordinal).ToList();

        private ArtFile Art(string path)
        {
            var bytes = Take(path);
            if (!IssueArt.IsSvg(path))
                return SharedArt.KindOf(bytes) != null ? ArtFile.Png(bytes) : throw ShareFileException.Damaged("picture that isn't one");
            // Read as the My Assets folder will read it, so its name and fingerprint stay the same there.
            var text = Utf8.GetString(bytes);
            if (text.StartsWith('\uFEFF'))
                text = text[1..];
            return SharedSvg.Problem(text) is { } problem ? throw ShareFileException.Damaged(problem) : ArtFile.Svg(text);
        }

        private T Json<T>(string path)
        {
            var bytes = Take(path);
            CheckJson(bytes);
            var value = ProjectJson.Deserialize<T>(Utf8.GetString(bytes));
            ProjectJson.ThrowIfAnythingIsMissing(value);
            return value;
        }

        /// <summary>
        /// JSON the reader would take but nothing after it expects: numbers no comic has, which
        /// overflow or draw forever, endless texts, and nulls - Stanley leaves those out.
        /// </summary>
        private static void CheckJson(byte[] bytes)
        {
            if (bytes.LongLength > MaxJsonBytes)
                throw ShareFileException.Damaged("JSON too long");
            var json = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 64 });
            var isSeed = false;
            while (json.Read())
            {
                switch (json.TokenType)
                {
                    case JsonTokenType.PropertyName:
                        isSeed = json.ValueTextEquals("seed"u8); // any whole number at all
                        break;
                    case JsonTokenType.Number when !isSeed && !(json.TryGetDouble(out var number) && Math.Abs(number) <= 1_000_000):
                        throw ShareFileException.Damaged("number out of range");
                    case JsonTokenType.String when json.ValueSpan.Length > MaxTextLength * 6:
                        throw ShareFileException.Damaged("text too long");
                    case JsonTokenType.Null:
                        throw ShareFileException.Damaged("null in JSON");
                }
            }
        }

        private static void Same(string folder, string inside)
        {
            if (folder != inside)
                throw ShareFileException.Damaged("folder named after another id");
        }

        private static void Name(string name)
        {
            if (name.Length > MaxNameLength || name.Any(char.IsControl))
                throw ShareFileException.Damaged("name that isn't one");
        }
    }
}

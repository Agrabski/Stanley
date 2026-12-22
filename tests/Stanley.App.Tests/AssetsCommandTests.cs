using System.CommandLine;
using Stanley.App.Commands;
using Stanley.App.Documents;
using Stanley.Editing;
using Stanley.Editors;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Objects;
using Stanley.ProjectModel.Sharing;
using Stanley.ProjectModel.Storage;
using Stanley.StickerLibrary;

namespace Stanley.App.Tests;

/// <summary><c>stanley assets</c> (docs/asset-packs.md §10.6): theirs is what's exported from, mine what's imported into.</summary>
[Collection(ConsoleOutput.Name)] // STANLEY_DATA_DIR is just as process-wide
public sealed class AssetsCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-assets-command-tests").FullName;
    private readonly string? _dataDirectory = Environment.GetEnvironmentVariable(AppPaths.DataDirectoryVariable);

    public AssetsCommandTests() => Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, Path.Combine(_root, "data"));

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(AppPaths.DataDirectoryVariable, _dataDirectory);
        Directory.Delete(_root, recursive: true);
    }

    private string Theirs => Path.Combine(_root, "theirs");
    private string Mine => Path.Combine(_root, "mine");
    private string FilePath => Path.Combine(_root, "crew.stpack");

    private static (int ExitCode, string[] Lines, string Error) Run(params string[] args)
    {
        var (originalOut, originalError) = (Console.Out, Console.Error);
        using var output = new StringWriter();
        using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCode = AssetsCommand.Build().Parse(args).Invoke();
            return (exitCode, output.ToString().ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    private static ObjectGroup Thing(string name) => new(ObjectGroupId.New(), name,
        [new TextElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name, TextStylePresets.Style(TextStylePreset.Caption))]);

    /// <summary>Alice, a rocket and a star, all in the pack Crew, and Bob, who isn't.</summary>
    private (CharacterDefinition Alice, ObjectGroup Rocket, ShapeAsset Star, CharacterDefinition Bob, AssetPack Pack) Crew()
    {
        var library = new MyAssetsLibrary(Theirs);
        var alice = library.KeepCharacter(CharacterDefinition.Create("Alice"));
        var bob = library.KeepCharacter(CharacterDefinition.Create("Bob"));
        var rocket = library.KeepObjectGroup(Thing("Rocket"));
        var star = library.KeepShape("Star", ShapeLibrary.Instantiate(ShapeLibrary.All[0].Key));
        var pack = library.NewPack("Crew", [new(AssetKind.Character, alice.Id.Value), new(AssetKind.ObjectGroup, rocket.Id.Value), new(AssetKind.Shape, star.Id.Value)], out _);
        return (alice, rocket, star, bob, pack);
    }

    private void Export(params string[] what) => Assert.Equal(0, Run(["export", .. what, "-o", FilePath, "--force", "--folder", Theirs]).ExitCode);

    /// <summary>An empty My Assets of mine to import into.</summary>
    private MyAssetsLibrary MyLibrary()
    {
        Directory.CreateDirectory(Mine);
        return new MyAssetsLibrary(Mine);
    }

    private static string[] Files(string folder) => Directory.Exists(folder)
        ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Order().Select(f => f + Convert.ToBase64String(File.ReadAllBytes(f))).ToArray()
        : [];

    // ---------------------------------------------------------------- list

    [Fact]
    public void List_prints_kind_name_id_and_packs_one_thing_per_line()
    {
        var crew = Crew();

        var (exitCode, lines, _) = Run("list", "--folder", Theirs);

        Assert.Equal(0, exitCode);
        Assert.Equal(
        [
            $"object-group\tRocket\t{crew.Rocket.Id.Value}\tCrew",
            $"character\tAlice\t{crew.Alice.Id.Value}\tCrew",
            $"character\tBob\t{crew.Bob.Id.Value}\t",
            $"shape\tStar\t{crew.Star.Id.Value}\tCrew",
            $"pack\tCrew\t{crew.Pack.Id.Value}\t"
        ], lines);
    }

    [Fact]
    public void List_can_be_narrowed_by_kind()
    {
        Crew();

        Assert.Equal(["Alice", "Bob"], Run("list", "--kind", "character", "--folder", Theirs).Lines.Select(l => l.Split('\t')[1]));
        Assert.Equal(["Star", "Crew"], Run("list", "--kind", "pack", "--kind", "shape", "--folder", Theirs).Lines.Select(l => l.Split('\t')[1]));
        Assert.Empty(Run("list", "--kind", "pose", "--folder", Theirs).Lines);
        Assert.NotEqual(0, Run("list", "--kind", "spaceship", "--folder", Theirs).ExitCode);
    }

    [Fact]
    public void Without_a_folder_it_is_the_one_chosen_in_Options_or_else_the_default()
    {
        Crew();
        new MyAssetsLibrary(AppPaths.MyAssetsDirectory).KeepCharacter(CharacterDefinition.Create("Default Dan"));
        Assert.Contains("Default Dan", Assert.Single(Run("list").Lines));

        new AppSettings(AppPaths.SettingsFile).MyAssetsDirectory = Theirs;
        Assert.Equal(5, Run("list").Lines.Length);
    }

    [Theory]
    [InlineData("list")]
    [InlineData("export", "Alice", "-o", "out.stpack")]
    public void A_folder_that_is_not_there_is_a_plain_message(params string[] args)
    {
        var (exitCode, lines, error) = Run([.. args, "--folder", Path.Combine(_root, "nowhere")]);
        Assert.Equal((1, 0), (exitCode, lines.Length));
        Assert.Contains("doesn't exist", error);
        Assert.Single(error.Trim().Split('\n'));

        Assert.Contains("Nothing has been kept", Run(args).Error); // the default one
        File.WriteAllText(Path.Combine(_root, "file"), "");
        Assert.Contains("isn't a folder", Run([.. args, "--folder", Path.Combine(_root, "file")]).Error);
    }

    [Fact]
    public void A_folder_that_cannot_be_read_is_a_plain_message()
    {
        if (Environment.IsPrivilegedProcess)
            Assert.Skip("Permissions don't stop this user.");
        if (OperatingSystem.IsWindows())
            return; // no such permissions
        Crew();
        File.SetUnixFileMode(Theirs, UnixFileMode.None);
        try
        {
            var (exitCode, lines, error) = Run("list", "--folder", Theirs);
            Assert.Equal((1, 0), (exitCode, lines.Length));
            Assert.Contains("Couldn't use My Assets", error);
        }
        finally
        {
            File.SetUnixFileMode(Theirs, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    // ---------------------------------------------------------------- export

    [Fact]
    public void Exported_by_name_or_id_or_as_a_pack()
    {
        var crew = Crew();

        var (exitCode, lines, _) = Run("export", "alice", crew.Star.Id.Value, "Alice", "-o", Path.Combine(_root, "two"), "--folder", Theirs);
        Assert.Equal(0, exitCode);
        Assert.Equal($"Saved 2 things to {Path.Combine(_root, "two.stpack")}", Assert.Single(lines));
        var two = AssetSharing.Read(Path.Combine(_root, "two.stpack"));
        Assert.Equal((crew.Alice.Id, crew.Star.Id, null), (Assert.Single(two.Characters).Id, Assert.Single(two.Shapes).Id, two.Pack));

        Export("Crew");
        var pack = AssetSharing.Read(FilePath);
        Assert.Equal((3, "Crew"), (pack.Count, pack.Pack!.Name));

        Export("Crew", "Bob"); // Bob comes along without joining the pack
        pack = AssetSharing.Read(FilePath);
        Assert.Equal((4, 3), (pack.Count, pack.Pack!.Members.Count));
    }

    [Fact]
    public void An_ambiguous_name_is_refused_listing_what_it_could_be()
    {
        var crew = Crew();
        var other = new MyAssetsLibrary(Theirs).KeepObjectGroup(Thing("Alice"));

        var (exitCode, _, error) = Run("export", "Alice", "-o", FilePath, "--folder", Theirs);
        Assert.Equal(1, exitCode);
        Assert.Contains($"character\tAlice\t{crew.Alice.Id.Value}", error);
        Assert.Contains($"object-group\tAlice\t{other.Id.Value}", error);
        Assert.False(File.Exists(FilePath));

        Export("Alice", "--kind", "object-group");
        Assert.Equal(other.Id, Assert.Single(AssetSharing.Read(FilePath).Groups).Id);
        Export(crew.Alice.Id.Value);
        Assert.Equal(crew.Alice.Id, Assert.Single(AssetSharing.Read(FilePath).Characters).Id);
    }

    [Fact]
    public void An_existing_file_is_only_overwritten_when_told_to()
    {
        Crew();
        File.WriteAllText(FilePath, "precious");

        var (exitCode, _, error) = Run("export", "Alice", "-o", FilePath, "--folder", Theirs);
        Assert.Equal(1, exitCode);
        Assert.Contains("--force", error);
        Assert.Equal("precious", File.ReadAllText(FilePath));

        Export("Alice");
        Assert.Single(AssetSharing.Read(FilePath).Characters);
    }

    [Fact]
    public void What_cannot_be_exported_says_why_and_writes_nothing()
    {
        Crew();
        var library = new MyAssetsLibrary(Theirs);
        library.NewPack("Empty", [], out _);
        library.NewPack("Gone", [new(AssetKind.Character, "nobody")], out _);

        void Refused(string why, params string[] what)
        {
            var (exitCode, _, error) = Run(["export", .. what, "-o", FilePath, "--folder", Theirs]);
            Assert.Equal(1, exitCode);
            Assert.Contains(why, error);
            Assert.False(File.Exists(FilePath));
        }
        Refused("nothing called 'Zoe'", "Alice", "Zoe");
        Refused("one pack at most", "Crew", "Gone");
        Refused("nothing in the pack", "Empty", "Alice");
        Refused("nothing in the pack", "Gone");
        Assert.Contains("is a folder", Run("export", "Alice", "-o", _root, "--folder", Theirs).Error);
        Assert.Equal(1, Run("export", "Alice", "-o", Path.Combine(_root, "no", "such", "place.stpack"), "--folder", Theirs).ExitCode);
        Assert.NotEqual(0, Run("export", "Alice", "--folder", Theirs).ExitCode);
    }

    [Fact]
    public void A_pack_that_lists_something_gone_is_exported_without_it_and_says_so()
    {
        var crew = Crew();
        new MyAssetsLibrary(Theirs).AddToPack(crew.Pack.Id, [new(AssetKind.Pose, "gone")]);

        var (exitCode, lines, error) = Run("export", "Crew", "-o", FilePath, "--folder", Theirs);

        Assert.Equal(0, exitCode);
        Assert.StartsWith("Saved 3 things", Assert.Single(lines));
        Assert.Contains("Left out 1 thing", error);
    }

    // ---------------------------------------------------------------- import

    [Fact]
    public void Import_adds_everything_with_its_pack_and_a_second_time_has_nothing_to_add()
    {
        var crew = Crew();
        Export("Crew");
        var mine = MyLibrary();

        var (exitCode, lines, _) = Run("import", FilePath, "--folder", Mine);

        Assert.Equal(0, exitCode);
        Assert.Equal(
        [
            $"added\tobject-group\tRocket\t{crew.Rocket.Id.Value}",
            $"added\tcharacter\tAlice\t{crew.Alice.Id.Value}",
            $"added\tshape\tStar\t{crew.Star.Id.Value}",
            "Pack: Crew",
            $"Added 3 things to {Mine}"
        ], lines);
        Assert.Equal(3, mine.Everything().Count);
        Assert.Equal(crew.Pack.Members.ToHashSet(), Assert.Single(mine.Packs()).Members.ToHashSet());

        var before = Files(Mine);
        (exitCode, lines, _) = Run("import", FilePath, "--folder", Mine);
        Assert.Equal(0, exitCode);
        Assert.Equal(["same", "same", "same", "Nothing to add."], lines.Select(l => l.Split('\t')[0]));
        Assert.Equal(before, Files(Mine));
    }

    /// <summary>Alice is in the file as they have her, and in My Assets taller.</summary>
    private (CharacterDefinition Mine, CharacterDefinition Theirs) TwoAlices()
    {
        var alice = Crew().Alice;
        Export("Alice");
        return (MyLibrary().KeepCharacter(alice with { Body = alice.Body with { Height = alice.Body.Height + 0.1 } }), alice);
    }

    [Fact]
    public void Another_version_is_kept_beside_mine_unless_told_otherwise()
    {
        var alice = TwoAlices();

        var (exitCode, lines, _) = Run("import", FilePath, "--folder", Mine);

        Assert.Equal(0, exitCode);
        var characters = new MyAssetsLibrary(Mine).Characters();
        Assert.Equal(["Alice", "Alice (2)"], characters.Select(c => c.Name));
        Assert.Equal(alice.Mine.Body, characters[0].Body);
        Assert.Equal($"kept both\tcharacter\tAlice (2)\t{characters[1].Id.Value}", lines[0]);
    }

    [Fact]
    public void Replace_takes_theirs_and_skip_leaves_mine()
    {
        var alice = TwoAlices();
        var before = Files(Mine);

        Assert.Equal("skipped", Run("import", FilePath, "--skip", "--folder", Mine).Lines[0].Split('\t')[0]);
        Assert.Equal(before, Files(Mine));
        Assert.NotEqual(0, Run("import", FilePath, "--skip", "--replace", "--folder", Mine).ExitCode);
        Assert.Equal(before, Files(Mine));

        Assert.Equal("replaced", Run("import", FilePath, "--replace", "--folder", Mine).Lines[0].Split('\t')[0]);
        Assert.Equal(alice.Theirs.Body, Assert.Single(new MyAssetsLibrary(Mine).Characters()).Body);
    }

    [Theory]
    [InlineData("--show")]
    [InlineData("--dry-run")]
    public void Showing_changes_nothing(string show)
    {
        TwoAlices();
        Export("Crew");
        var before = Files(Mine);

        var (exitCode, lines, _) = Run("import", FilePath, show, "--folder", Mine);

        Assert.Equal(0, exitCode);
        Assert.Equal(["add", "keep both", "add"], lines.Take(3).Select(l => l.Split('\t')[0]));
        Assert.Contains("body", lines[1], StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("Pack: Crew", lines[3]);
        Assert.Contains("nothing was added", lines[4]);
        Assert.Equal(before, Files(Mine));
        Assert.Equal("replace", Run("import", FilePath, show, "--replace", "--folder", Mine).Lines[1].Split('\t')[0]);
        Assert.Equal(before, Files(Mine));
    }

    [Fact]
    public void Import_makes_the_default_folder_but_not_one_that_should_have_been_there()
    {
        Crew();
        Export("Alice");

        Assert.Equal(0, Run("import", FilePath, "--show").ExitCode);
        Assert.False(Directory.Exists(AppPaths.MyAssetsDirectory));
        Assert.Equal(0, Run("import", FilePath).ExitCode);
        Assert.Single(new MyAssetsLibrary(AppPaths.MyAssetsDirectory).Characters());

        Assert.Equal(1, Run("import", FilePath, "--folder", Mine).ExitCode);
        new AppSettings(AppPaths.SettingsFile).MyAssetsDirectory = Mine; // a drive that isn't plugged in, say
        Assert.Equal(1, Run("import", FilePath).ExitCode);
        Assert.False(Directory.Exists(Mine));
    }

    [Fact]
    public void A_file_with_anything_wrong_in_it_adds_nothing()
    {
        MyLibrary();
        File.WriteAllText(FilePath, "not a zip");
        var (exitCode, lines, error) = Run("import", FilePath, "--folder", Mine);
        Assert.Equal((1, 0), (exitCode, lines.Length));
        Assert.StartsWith("crew.stpack: This isn't a file of Stanley assets", error);

        (exitCode, _, error) = Run("import", Path.Combine(_root, "missing.stpack"), "--folder", Mine);
        Assert.Equal(1, exitCode);
        Assert.Contains("Couldn't open", error);

        // Well-formed all through, but for a picture that isn't one: only the trial drawing's look at it tells.
        var name = IssueArt.NameFor(ArtFile.Png(BadPng), "png");
        var photo = new ObjectGroup(ObjectGroupId.New(), "Photo", [new PictureElement(ElementId.New(), ElementLayer.Foreground, new Rect2D(0, 0, 20, 10), name)])
        {
            ArtFiles = new Dictionary<string, ArtFile> { [name] = ArtFile.Png(BadPng) }
        };
        File.WriteAllBytes(FilePath, AssetShareFile.Pack(new SharedAssets([CharacterDefinition.Create("Alice")], [photo], []), "1.0"));
        (exitCode, _, error) = Run("import", FilePath, "--folder", Mine);
        Assert.Equal(1, exitCode);
        Assert.Contains("Nothing was added", error);
        Assert.Empty(Files(Mine));
    }

    private static readonly byte[] BadPng = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // ---------------------------------------------------------------- strangers' names

    [Fact]
    public void A_name_cannot_talk_to_the_terminal_or_break_its_line()
    {
        var name = "Al\u001b[2J\u202eice\tx\nadded\u009b1m";
        new MyAssetsLibrary(Theirs).KeepCharacter(CharacterDefinition.Create(name));
        Assert.Equal("Al [2Jice x added 1m", Assert.Single(Run("list", "--folder", Theirs).Lines).Split('\t')[1]);
        var (exitCode, _, error) = Run("export", name, "-o", FilePath, "--folder", Theirs); // as nobody could open it
        Assert.Equal(1, exitCode);
        Assert.DoesNotContain(error.TrimEnd(), char.IsControl);
        MyLibrary();
        File.WriteAllBytes(FilePath, AssetShareFile.Pack(new SharedAssets([CharacterDefinition.Create(name)], [], []), "1.0"));
        Assert.Equal(1, Run("import", FilePath, "--folder", Mine).ExitCode);

        // What turns text around is let in, and only not printed. As it's listed is how it's typed.
        new MyAssetsLibrary(Theirs).KeepCharacter(CharacterDefinition.Create("Bo\u202eb"));
        Export("Bob");
        Assert.Equal("Bob", Run("import", FilePath, "--show", "--folder", Mine).Lines[0].Split('\t')[2]);
        Assert.Equal("Bob", Run("import", FilePath, "--folder", Mine).Lines[0].Split('\t')[2]);
    }

    [Fact]
    public void Ordinary_names_and_emoji_are_left_alone() =>
        Assert.Equal("Zoë 👩‍🚀 – ночь", AssetsCommand.Plain("Zoë 👩‍🚀 – ночь"));
}

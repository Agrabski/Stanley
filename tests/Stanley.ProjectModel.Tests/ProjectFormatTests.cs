using System.Text.Json;
using Stanley.ProjectModel.Characters;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;
using Stanley.ProjectModel.Storage;

namespace Stanley.ProjectModel.Tests;

/// <summary>The project format's version (docs/project-format.md): what a comic says it needs, and that a later one than this build's is never written to.</summary>
public class ProjectFormatTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-format-tests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static readonly PageTrim A4 = new(new PageSize(210, 297), 3);

    private string ManifestPath => Path.Combine(_root, "stanley.json");

    /// <summary>Makes the comic one from a Stanley that's yet to be written.</summary>
    internal static void MakeNewer(string folder, int version = 99)
    {
        var path = Path.Combine(folder, "stanley.json");
        var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\\s*\"formatVersion\":\\s*\\d+,?", "");
        File.WriteAllText(path, "{\n  \"formatVersion\": " + version + ",\n  \"somethingNew\": true," + json[(json.IndexOf('{') + 1)..]);
    }

    private Dictionary<string, string> Files() =>
        Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(_root, f), f => Convert.ToHexString(File.ReadAllBytes(f)));

    [Fact]
    public void The_versions_count_up_from_the_first_and_the_last_is_the_one_written()
    {
        Assert.Equal(Enumerable.Range(ProjectFormat.First, ProjectFormat.Changes.Count), ProjectFormat.Changes.Select(c => c.Version));
        Assert.All(ProjectFormat.Changes, c => Assert.False(string.IsNullOrWhiteSpace(c.What)));
        Assert.Equal(ProjectFormat.Changes[^1].Version, ProjectFormat.Current);
        Assert.Equal(ProjectFormat.Current == ProjectFormat.First ? null : ProjectFormat.Current, ProjectFormat.Stamp);
    }

    [Fact]
    public void A_comic_that_names_no_version_is_the_first_and_stays_as_it_is_on_disk()
    {
        ProjectRepository.Initialize(_root, "My Comic", A4);
        // As a Stanley from before there were versions wrote it: no version named.
        File.WriteAllText(ManifestPath, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(ManifestPath), "\\s*\"formatVersion\":\\s*\\d+,?", ""));
        var before = File.ReadAllText(ManifestPath);
        var repository = new ProjectRepository(_root);

        Assert.DoesNotContain("formatVersion", before, StringComparison.Ordinal);
        Assert.Equal(ProjectFormat.First, repository.FormatVersion);
        Assert.Equal(ProjectFormat.First, ProjectFormat.Of(repository.LoadManifest()));
        Assert.False(repository.IsNewerFormat);
        Assert.Equal(before, File.ReadAllText(ManifestPath)); // opening it changed nothing; only a save stamps it
    }

    [Fact]
    public void A_manifest_is_written_as_this_builds_version_whatever_it_was_given()
    {
        var repository = ProjectRepository.Initialize(_root, "My Comic", A4);

        repository.SaveManifest(repository.LoadManifest() with { FormatVersion = 0 });

        Assert.Equal(ProjectFormat.Stamp, repository.LoadManifest().FormatVersion);
        Assert.Equal(ProjectFormat.Current, repository.FormatVersion);
    }

    [Fact]
    public void A_folder_with_no_manifest_yet_can_be_written_to()
    {
        var repository = new ProjectRepository(Path.Combine(_root, "not-yet"));

        Assert.Equal(ProjectFormat.First, repository.FormatVersion);
        repository.EnsureWritable();
    }

    [Theory]
    [InlineData("\"two\"")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("1.5")]
    public void A_version_that_is_not_a_number_from_one_up_is_a_damaged_manifest(string version)
    {
        File.WriteAllText(ManifestPath, "{ \"formatVersion\": " + version + " }");

        Assert.Throws<JsonException>(() => ProjectFormat.ReadVersion(ManifestPath));
        Assert.Throws<JsonException>(() => new ProjectRepository(_root).EnsureWritable());
    }

    [Fact]
    public void A_comic_from_a_later_version_can_be_read_but_nothing_writes_to_it()
    {
        var repository = ProjectRepository.Initialize(_root, "My Comic", A4);
        var issue = new Issue(IssueId.New(), "1", "", [], new SortedDictionary<CharacterId, CharacterRevisionId>());
        repository.SaveIssue(issue);
        repository.SaveManifest(repository.LoadManifest() with { IssueIds = [issue.Id] });
        MakeNewer(_root);
        var before = Files();
        var page = new Page(PageId.New(), "Page 1", TrimOverride: null, []);

        var newer = new ProjectRepository(_root);
        Assert.True(newer.IsNewerFormat);
        Assert.Equal(99, newer.FormatVersion);
        Assert.Equal(99, newer.LoadManifest().FormatVersion);
        Assert.Equal("1", newer.LoadIssue(issue.Id).Number);

        var writes = new Action[]
        {
            () => newer.SaveManifest(newer.LoadManifest()),
            () => newer.SaveIssue(issue with { Number = "2" }),
            () => newer.DeleteIssue(issue.Id),
            () => newer.SavePage(issue.Id, page),
            () => newer.DeletePage(issue.Id, page.Id),
            () => newer.DeletePanel(issue.Id, page.Id, PanelId.New()),
            () => newer.SaveTitlePage(page),
            () => newer.DeleteTitlePage(),
            () => newer.DeleteTitlePagePanel(PanelId.New()),
            () => newer.DeleteTitlePageArt("a.png"),
            () => newer.DeleteIssueArt(issue.Id, "a.png"),
            () => newer.DeleteCharacter(CharacterId.New()),
            () => newer.DeleteObjectGroup(ObjectGroupId.New()),
        };
        foreach (var write in writes)
        {
            var refused = Assert.Throws<NewerProjectFormatException>(write);
            Assert.Equal(ProjectFormat.NewerMessage, refused.Message);
        }
        Assert.Equal(before, Files());
    }

    [Fact]
    public void Every_public_method_that_writes_or_deletes_checks_the_version_first()
    {
        // Read from the source's shape rather than listed by hand, so a writer added later can't be forgotten.
        var writers = typeof(ProjectRepository).GetMethods().Where(m => m.DeclaringType == typeof(ProjectRepository) && !m.IsStatic && !m.IsSpecialName
            && (m.Name.StartsWith("Save", StringComparison.Ordinal) || m.Name.StartsWith("Delete", StringComparison.Ordinal))).ToList();
        Assert.True(writers.Count >= 20);
        ProjectRepository.Initialize(_root, "My Comic", A4);
        MakeNewer(_root);

        foreach (var writer in writers)
        {
#pragma warning disable IL2072 // the ids are structs, there to be made empty; nothing here is trimmed
            var arguments = writer.GetParameters().Select(p => p.ParameterType.IsValueType ? Activator.CreateInstance(p.ParameterType) : null).ToArray();
#pragma warning restore IL2072
            var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => writer.Invoke(new ProjectRepository(_root), arguments));
            Assert.True(thrown.InnerException is NewerProjectFormatException, $"{writer.Name} should refuse a later version's comic before anything else, but threw {thrown.InnerException?.GetType().Name}");
        }
    }

    [Fact]
    public void Starting_a_comic_afresh_takes_over_a_folder_whatever_version_was_there()
    {
        ProjectRepository.Initialize(_root, "Old", A4);
        MakeNewer(_root);

        var repository = ProjectRepository.Initialize(_root, "New", A4);

        Assert.False(repository.IsNewerFormat);
        Assert.Equal("New", repository.LoadManifest().Title);
    }

    // What the version is there for: a build writes back only what it knows.
    [Fact]
    public void What_a_build_does_not_know_in_a_file_is_gone_once_it_writes_the_file_again()
    {
        var repository = ProjectRepository.Initialize(_root, "My Comic", A4);
        var json = File.ReadAllText(ManifestPath);
        File.WriteAllText(ManifestPath, "{\n  \"somethingNew\": true," + json[(json.IndexOf('{') + 1)..]);

        repository.SaveManifest(repository.LoadManifest());

        Assert.DoesNotContain("somethingNew", File.ReadAllText(ManifestPath), StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_a_build_does_not_know_stops_the_file_being_read()
    {
        Assert.Equal(Geometry.PanelKind.Cloud, ProjectJson.Deserialize<Panel>("{ \"kind\": \"cloud\" }").Kind);
        Assert.Throws<JsonException>(() => ProjectJson.Deserialize<Panel>("{ \"kind\": \"tesseract\" }"));
        Assert.Throws<JsonException>(() => ProjectJson.Deserialize<Panel>("{ \"elements\": [ { \"kind\": \"hologram\" } ] }"));
    }
}

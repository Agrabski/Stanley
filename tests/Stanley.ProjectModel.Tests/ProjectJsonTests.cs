using System.Text.Json.Serialization.Metadata;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Issues;
using Stanley.ProjectModel.Serialization;

namespace Stanley.ProjectModel.Tests;

public class ProjectJsonTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("stanley-json-tests").FullName;

    [Fact]
    public void Write_produces_alphabetically_sorted_keys_two_space_indent_and_trailing_newline()
    {
        var path = Path.Combine(_dir, "manifest.json");
        var manifest = new SeriesManifest("My Comic", new PageTrim(new PageSize(210, 297), 3), [IssueId.FromValue("issue1")]);

        ProjectJson.Write(path, manifest);
        var json = File.ReadAllText(path);

        Assert.EndsWith("\n", json);
        Assert.False(json.EndsWith("\n\n"));

        var defaultPageTrimIndex = json.IndexOf("\"defaultPageTrim\"", StringComparison.Ordinal);
        var issueIdsIndex = json.IndexOf("\"issueIds\"", StringComparison.Ordinal);
        var titleIndex = json.IndexOf("\"title\"", StringComparison.Ordinal);
        Assert.True(defaultPageTrimIndex < issueIdsIndex);
        Assert.True(issueIdsIndex < titleIndex);

        // Sorting recurses into nested objects: defaultPageTrim's own keys (bleedMm, size)
        // and size's own keys (heightMm, widthMm) must also be alphabetical.
        var bleedMmIndex = json.IndexOf("\"bleedMm\"", StringComparison.Ordinal);
        var sizeIndex = json.IndexOf("\"size\"", StringComparison.Ordinal);
        var heightMmIndex = json.IndexOf("\"heightMm\"", StringComparison.Ordinal);
        var widthMmIndex = json.IndexOf("\"widthMm\"", StringComparison.Ordinal);
        Assert.True(bleedMmIndex < sizeIndex);
        Assert.True(heightMmIndex < widthMmIndex);

        Assert.Contains("\n  \"", json); // two-space indent
    }

    /// <summary>A generated writer skips the key sorting, and one on a list type was used now and then depending on what was written first.</summary>
    [Fact]
    public void No_type_carries_a_generated_writer_that_would_skip_the_sorting()
    {
        Assert.Null(StanleyJsonContext.Default.Panel.SerializeHandler);
        var elements = Assert.IsType<JsonTypeInfo<IReadOnlyList<PanelElement>>>(StanleyJsonContext.Default.GetTypeInfo(typeof(IReadOnlyList<PanelElement>)), exactMatch: false);
        Assert.Null(elements.SerializeHandler);
    }

    [Fact]
    public void Write_then_Read_round_trips()
    {
        var path = Path.Combine(_dir, "manifest.json");
        var manifest = new SeriesManifest("My Comic", new PageTrim(new PageSize(210, 297), 3), [IssueId.FromValue("issue1"), IssueId.FromValue("issue2")]);

        ProjectJson.Write(path, manifest);
        var reloaded = ProjectJson.Read<SeriesManifest>(path);

        Assert.Equivalent(manifest, reloaded, strict: true);
    }

    [Fact]
    public void A_characters_saved_faces_round_trip_and_are_left_out_when_there_are_none()
    {
        var plain = Stanley.ProjectModel.Characters.CharacterDefinition.Create("Pip");
        var path = Path.Combine(_dir, "character.json");
        ProjectJson.Write(path, plain);
        Assert.DoesNotContain("expressions", File.ReadAllText(path));

        var withFaces = plain with
        {
            Expressions = [new Stanley.ProjectModel.Characters.SavedExpression("Grin", new SortedDictionary<string, string> { ["eyes"] = "happy", ["mouth"] = "open" })]
        };
        ProjectJson.Write(path, withFaces);
        var reloaded = ProjectJson.Read<Stanley.ProjectModel.Characters.CharacterDefinition>(path);

        var face = Assert.Single(reloaded.Expressions!);
        Assert.Equal("Grin", face.Name);
        Assert.Equal(withFaces.Expressions[0].Variants, face.Variants);
    }

    [Fact]
    public void Write_creates_missing_parent_directories()
    {
        var path = Path.Combine(_dir, "nested", "deep", "manifest.json");
        ProjectJson.Write(path, new SeriesManifest("X", new PageTrim(new PageSize(1, 1), 0), []));

        Assert.True(File.Exists(path));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);
}

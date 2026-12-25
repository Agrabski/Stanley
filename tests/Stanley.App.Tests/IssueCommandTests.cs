using Stanley.App.Commands;
using Stanley.ProjectModel;
using Stanley.ProjectModel.Ids;
using Stanley.ProjectModel.Storage;

namespace Stanley.App.Tests;

[Collection(ConsoleOutput.Name)]
public class IssueCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("stanley-issue-command-tests").FullName;

    private string InitProject(string name)
    {
        var path = Path.Combine(_root, name);
        ProjectRepository.Initialize(path, name, new PageTrim(MetricPaperSizes.Size(MetricPaperSize.A4), 3));
        return path;
    }

    /// <summary>Runs the command, capturing what it wrote to stdout (init, unlike Program, never writes to stderr on success).</summary>
    private static (int ExitCode, string Output) Run(params string[] args)
    {
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var exitCode = IssueCommand.Build().Parse(args).Invoke();
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetOut(original);
        }
    }

    [Fact]
    public void List_OnAFreshProjectWithNoIssuesYet_PrintsNothing()
    {
        var path = InitProject("fresh");

        var (exitCode, output) = Run("list", path);

        Assert.Equal(0, exitCode);
        Assert.Equal("", output);
    }

    [Fact]
    public void Add_OnAFreshProject_CreatesTheFirstIssueNumberedOne_AndPrintsItsId()
    {
        var path = InitProject("first-issue");

        var (exitCode, output) = Run("add", path);

        Assert.Equal(0, exitCode);
        var repository = new ProjectRepository(path);
        var issueId = Assert.Single(repository.LoadManifest().IssueIds);
        Assert.Equal(issueId.Value, output.Trim());
        var issue = repository.LoadIssue(issueId);
        Assert.Equal("1", issue.Number);
        Assert.Single(issue.PageIds);
    }

    [Fact]
    public void Add_WithoutANumber_DefaultsToOnePastTheHighestSoFar()
    {
        var path = InitProject("sequel");
        Run("add", path); // issue "1"

        var (exitCode, output) = Run("add", path);

        Assert.Equal(0, exitCode);
        var issue = new ProjectRepository(path).LoadIssue(IssueId.FromValue(output.Trim()));
        Assert.Equal("2", issue.Number);
    }

    [Fact]
    public void Add_WithNumberAndTitleOptions_UsesThemInstead()
    {
        var path = InitProject("annual");
        Run("add", path); // issue "1"

        var (exitCode, output) = Run("add", path, "--number", "1.5", "--title", "Annual");

        Assert.Equal(0, exitCode);
        var issue = new ProjectRepository(path).LoadIssue(IssueId.FromValue(output.Trim()));
        Assert.Equal("1.5", issue.Number);
        Assert.Equal("Annual", issue.Title);
    }

    [Fact]
    public void Add_NeverTouchesAnEarlierIssuesFiles()
    {
        var path = InitProject("untouched");
        var firstId = Run("add", path).Output.Trim();
        var firstDir = Directory.EnumerateDirectories(Path.Combine(path, "issues")).Single(d => Path.GetFileName(d).StartsWith(firstId + "-", StringComparison.Ordinal));
        var before = Directory.EnumerateFiles(firstDir, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

        Run("add", path);

        var after = Directory.EnumerateFiles(firstDir, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (file, bytes) in before)
            Assert.Equal(bytes, after[file]);
    }

    [Fact]
    public void Add_OnAFolderThatIsntAProject_Fails()
    {
        var path = Path.Combine(_root, "not-a-project");
        Directory.CreateDirectory(path);

        var (exitCode, _) = Run("add", path);

        Assert.NotEqual(0, exitCode);
    }

    [Fact]
    public void List_PrintsNumberTitleAndIdOnePerLineInStorageOrder()
    {
        var path = InitProject("listing");
        var firstId = Run("add", path).Output.Trim();
        var secondId = Run("add", path, "--title", "Annual").Output.Trim();

        var (exitCode, output) = Run("list", path);

        Assert.Equal(0, exitCode);
        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal([$"1\t\t{firstId}", $"2\tAnnual\t{secondId}"], lines);
    }

    [Fact]
    public void List_OnAFolderThatIsntAProject_Fails()
    {
        var path = Path.Combine(_root, "nope");
        Directory.CreateDirectory(path);

        var (exitCode, _) = Run("list", path);

        Assert.NotEqual(0, exitCode);
    }

    [Fact]
    public void Remove_ANonCurrentIssue_DeletesItsFolderAndTheManifestEntry()
    {
        var path = InitProject("removable");
        var firstId = Run("add", path).Output.Trim();
        var secondId = Run("add", path, "--title", "Annual").Output.Trim();

        var (exitCode, _) = Run("remove", path, secondId);

        Assert.Equal(0, exitCode);
        var repository = new ProjectRepository(path);
        Assert.Equal([IssueId.FromValue(firstId)], repository.LoadManifest().IssueIds);
        Assert.False(Directory.Exists(Directory.EnumerateDirectories(Path.Combine(path, "issues"))
            .SingleOrDefault(d => Path.GetFileName(d).StartsWith(secondId + "-", StringComparison.Ordinal))));
    }

    [Fact]
    public void Remove_TheComicsOnlyIssue_Fails()
    {
        var path = InitProject("last-one");
        var firstId = Run("add", path).Output.Trim();

        var (exitCode, _) = Run("remove", path, firstId);

        Assert.NotEqual(0, exitCode);
        Assert.Single(new ProjectRepository(path).LoadManifest().IssueIds);
    }

    [Fact]
    public void Remove_NeverTouchesAnotherIssuesFiles()
    {
        var path = InitProject("remove-untouched");
        var firstId = Run("add", path).Output.Trim();
        var secondId = Run("add", path).Output.Trim();
        var firstDir = Directory.EnumerateDirectories(Path.Combine(path, "issues")).Single(d => Path.GetFileName(d).StartsWith(firstId + "-", StringComparison.Ordinal));
        var before = Directory.EnumerateFiles(firstDir, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);

        Run("remove", path, secondId);

        var after = Directory.EnumerateFiles(firstDir, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        Assert.Equal(before.Keys.OrderBy(k => k), after.Keys.OrderBy(k => k));
        foreach (var (file, bytes) in before)
            Assert.Equal(bytes, after[file]);
    }

    [Fact]
    public void Remove_AnUnknownId_Fails()
    {
        var path = InitProject("unknown-id");
        Run("add", path);
        Run("add", path);

        var (exitCode, _) = Run("remove", path, IssueId.New().Value);

        Assert.NotEqual(0, exitCode);
    }

    [Fact]
    public void Remove_AMalformedId_Fails()
    {
        var path = InitProject("malformed-id");
        Run("add", path);
        Run("add", path);

        var (exitCode, _) = Run("remove", path, "not an id!");

        Assert.NotEqual(0, exitCode);
    }

    [Fact]
    public void Remove_OnAFolderThatIsntAProject_Fails()
    {
        var path = Path.Combine(_root, "not-a-project-either");
        Directory.CreateDirectory(path);

        var (exitCode, _) = Run("remove", path, IssueId.New().Value);

        Assert.NotEqual(0, exitCode);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // ---------------------------------------------------------------- a comic from a newer Stanley (docs/project-format.md)

    private static void MakeNewer(string folder)
    {
        var path = Path.Combine(folder, "stanley.json");
        var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\\s*\"formatVersion\":\\s*\\d+,?", "");
        File.WriteAllText(path, "{\n  \"formatVersion\": 99,\n  \"somethingNew\": true," + json[(json.IndexOf('{') + 1)..]);
    }

    private static Dictionary<string, string> FilesIn(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), f => Convert.ToHexString(File.ReadAllBytes(f)));

    private static (int ExitCode, string Output, string Error) RunWithErrors(params string[] args)
    {
        var original = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            var (exitCode, output) = Run(args);
            return (exitCode, output, writer.ToString());
        }
        finally
        {
            Console.SetError(original);
        }
    }

    [Fact]
    public void Add_and_remove_refuse_a_comic_from_a_newer_Stanley_and_leave_it_as_it_is()
    {
        var path = InitProject("newer");
        Run("add", path);
        var (_, second) = Run("add", path);
        MakeNewer(path);
        var before = FilesIn(path);

        var add = RunWithErrors("add", path);
        var remove = RunWithErrors("remove", path, second.Trim());

        Assert.Equal(1, add.ExitCode);
        Assert.Equal("", add.Output);
        Assert.Contains("newer Stanley", add.Error, StringComparison.Ordinal);
        Assert.Equal(1, remove.ExitCode);
        Assert.Contains("newer Stanley", remove.Error, StringComparison.Ordinal);
        Assert.Equal(before, FilesIn(path));
    }

    [Fact]
    public void List_still_lists_a_comic_from_a_newer_Stanley_with_a_warning()
    {
        var path = InitProject("newer-list");
        var (_, id) = Run("add", path);
        MakeNewer(path);

        var list = RunWithErrors("list", path);

        Assert.Equal(0, list.ExitCode);
        Assert.Contains(id.Trim(), list.Output, StringComparison.Ordinal);
        Assert.Contains("newer Stanley", list.Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Init_with_force_starts_afresh_over_a_comic_from_a_newer_Stanley()
    {
        var path = InitProject("newer-init");
        MakeNewer(path);

        var exitCode = InitCommand.Build().Parse([path, "--force", "--title", "Fresh"]).Invoke();

        Assert.Equal(0, exitCode);
        Assert.False(new ProjectRepository(path).IsNewerFormat);
    }
}

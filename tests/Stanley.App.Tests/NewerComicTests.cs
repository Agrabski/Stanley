using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel;
using Stanley.ProjectModel.Geometry;
using Stanley.ProjectModel.Storage;

namespace Stanley.App.Tests;

/// <summary>
/// A comic from a newer Stanley than this one (docs/project-format.md): it opens to be looked
/// at, the window says so, and nothing - Save, Save As, AutoSave, a recovery snapshot, an
/// issue added or deleted - writes to it or to a copy of it.
/// </summary>
public sealed class NewerComicTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-newer-comic-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeFileDialogs _dialogs = new();
    private readonly ManualScheduler _scheduler = new();
    private readonly RecoveryStore _recovery;

    public NewerComicTests()
    {
        Directory.CreateDirectory(_root);
        _recovery = new RecoveryStore(Path.Combine(_root, "Recovery"));
    }

    public void Dispose()
    {
        _recovery.Dispose();
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private MainWindowViewModel NewViewModel(AppSettings? settings = null) =>
        new(_dialogs, new RecentProjects(null), settings: settings ?? new AppSettings(null), recovery: _recovery, scheduler: _scheduler);

    internal static void MakeNewer(string folder)
    {
        var path = Path.Combine(folder, "stanley.json");
        var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\\s*\"formatVersion\":\\s*\\d+,?", "");
        File.WriteAllText(path, "{\n  \"formatVersion\": 99,\n  \"somethingNew\": true," + json[(json.IndexOf('{') + 1)..]);
    }

    private static Dictionary<string, string> FilesIn(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).ToDictionary(f => Path.GetRelativePath(folder, f), f => Convert.ToHexString(File.ReadAllBytes(f)));

    /// <summary>A saved comic of two issues, <paramref name="name"/> under the test's folder.</summary>
    private string Comic(string name)
    {
        var project = ComicProject.CreateNew();
        var folder = project.SaveAs(Path.Combine(_root, name), new PageNavigatorViewModel(new EditorFramework.EditorHistory(), project.Pages).Snapshot());
        project.NewIssue();
        return folder;
    }

    private string NewerComic()
    {
        var folder = Comic("Newer");
        MakeNewer(folder);
        return folder;
    }

    private static void AddBubble(MainWindowViewModel vm)
    {
        var editor = vm.Editor!;
        editor.CreateBubble(editor.Working.PanelOrder[0], new Point2D(50, 50));
    }

    [Fact]
    public async Task Opening_one_says_so_and_keeps_saying_so()
    {
        var folder = NewerComic();
        var vm = NewViewModel();

        await vm.OpenAsync(folder);

        Assert.True(vm.NeedsNewerStanley);
        Assert.False(vm.IsBackstageOpen);
        Assert.True(vm.IsMessageProblem);
        Assert.Equal(vm.NewerStanleyNotice, vm.Message);
        Assert.Contains("update Stanley", vm.NewerStanleyNotice, StringComparison.Ordinal);
        Assert.Contains("needs a newer Stanley", vm.DocumentCaption, StringComparison.Ordinal);
        Assert.False(vm.AutoSaveEnabled);
        Assert.Contains("newer Stanley", vm.AutoSaveTip, StringComparison.Ordinal);

        AddBubble(vm); // the caption doesn't fall back to "unsaved changes", as if they could be saved
        Assert.Contains("needs a newer Stanley", vm.DocumentCaption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_done_to_one_reaches_the_disk()
    {
        var folder = NewerComic();
        var before = FilesIn(folder);
        var settings = new AppSettings(null);
        var vm = NewViewModel(settings);
        await vm.OpenAsync(folder);

        AddBubble(vm);
        _scheduler.Advance(MainWindowViewModel.RecoveryDelay); // AutoSave and the recovery snapshot both come due
        vm.AutoSaveNow();
        vm.WriteRecoverySnapshot();
        Assert.True(vm.IsDirty);
        Assert.False(_recovery.HasSnapshot);

        Assert.False(await vm.SaveAsync());
        Assert.True(vm.IsMessageProblem);
        Assert.Equal(ProjectFormat.NewerMessage, vm.Message);
        Assert.True(vm.IsBackstageOpen);

        _dialogs.Folders.Enqueue(Path.Combine(_root, "Copy"));
        Assert.False(await vm.SaveAsAsync());
        Assert.False(Directory.Exists(Path.Combine(_root, "Copy")));
        Assert.Single(_dialogs.Folders); // never even asked where

        await vm.NewIssueAsync();
        await vm.DeleteIssueAsync(vm.Issues.First(i => !i.IsCurrent).Id);
        Assert.Equal(2, vm.Issues.Count);

        vm.AutoSaveEnabled = true;
        Assert.False(vm.AutoSaveEnabled);
        Assert.True(settings.AutoSave); // the preference is for every comic, and wasn't touched

        Assert.Equal(before, FilesIn(folder));
        Assert.True(vm.NeedsNewerStanley);
        Assert.Equal(folder, vm.Project!.Location);
    }

    [Fact]
    public async Task Its_other_issues_are_no_different_and_leaving_it_ends_it()
    {
        var folder = NewerComic();
        var ordinary = Comic("Ordinary");
        var vm = NewViewModel();
        await vm.OpenRecentCommand.ExecuteAsync(folder);
        Assert.True(vm.NeedsNewerStanley);

        var other = vm.Issues.First(i => !i.IsCurrent).Id;
        await vm.SwitchIssueAsync(other);
        Assert.Equal(other, vm.Project!.IssueId);
        Assert.True(vm.NeedsNewerStanley);
        Assert.Equal(vm.NewerStanleyNotice, vm.Message);

        await vm.OpenAsync(ordinary);
        Assert.False(vm.NeedsNewerStanley);
        Assert.Null(vm.Message);
        Assert.True(vm.AutoSaveEnabled);
        Assert.EndsWith(" - saved", vm.DocumentCaption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Changes_made_to_one_are_asked_about_before_it_is_left_and_can_only_be_let_go()
    {
        var folder = NewerComic();
        var before = FilesIn(folder);
        var vm = NewViewModel();
        await vm.OpenAsync(folder);
        AddBubble(vm);

        _dialogs.SaveChangesAnswers.Enqueue(SaveChangesChoice.Save);
        await vm.NewAsync(null);
        Assert.True(vm.NeedsNewerStanley); // "Save" couldn't, so it's still here
        Assert.Equal(ProjectFormat.NewerMessage, vm.Message);

        _dialogs.SaveChangesAnswers.Enqueue(SaveChangesChoice.DontSave);
        await vm.NewAsync(null);
        Assert.False(vm.NeedsNewerStanley);
        Assert.Equal(before, FilesIn(folder));
    }

    [Fact]
    public async Task One_this_Stanley_cannot_read_is_not_opened_and_the_reason_is_given()
    {
        var folder = NewerComic();
        // A kind of panel that's yet to be thought of.
        foreach (var file in Directory.EnumerateFiles(Path.Combine(folder, "issues"), "*.json", SearchOption.AllDirectories).Where(f => Path.GetFileName(Path.GetDirectoryName(f)) == "panels"))
            File.WriteAllText(file, "{ \"kind\": \"tesseract\" }");
        var vm = NewViewModel();

        await vm.OpenAsync(folder);

        Assert.True(vm.Project!.IsUntitled); // the blank comic it started with
        Assert.False(vm.NeedsNewerStanley);
        Assert.True(vm.IsMessageProblem);
        Assert.Contains(ProjectFormat.UnreadableNewerMessage, vm.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_comic_that_became_a_newer_Stanleys_while_open_is_not_saved_over()
    {
        var folder = Comic("Shared");
        var vm = NewViewModel(new AppSettings(null) { AutoSave = false });
        await vm.OpenAsync(folder);
        AddBubble(vm);
        MakeNewer(folder); // a pull brought someone else's work in
        var before = FilesIn(folder);

        Assert.False(await vm.SaveAsync());

        Assert.True(vm.IsMessageProblem);
        Assert.Contains(ProjectFormat.NewerMessage, vm.Message, StringComparison.Ordinal);
        Assert.True(vm.IsDirty);
        Assert.Equal(before, FilesIn(folder));
    }
}

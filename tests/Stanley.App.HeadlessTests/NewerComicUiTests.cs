using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;
using Stanley.ProjectModel;

namespace Stanley.App.HeadlessTests;

/// <summary>A comic from a newer Stanley (docs/project-format.md): the window says why it can't be saved for as long as it's open, in both layouts.</summary>
[Collection("Page Editor Tests")]
public sealed class NewerComicUiTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-newer-comic-ui-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string NewerComic()
    {
        var project = ComicProject.CreateNew();
        var folder = project.SaveAs(Path.Combine(_root, "Newer"), new PageNavigatorViewModel(new EditorFramework.EditorHistory(), project.Pages).Snapshot());
        var path = Path.Combine(folder, "stanley.json");
        var json = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), "\\s*\"formatVersion\":\\s*\\d+,?", "");
        File.WriteAllText(path, "{\n  \"formatVersion\": 99," + json[(json.IndexOf('{') + 1)..]);
        return folder;
    }

    [Theory]
    [InlineData(InterfaceLayout.Canvas)]
    [InlineData(InterfaceLayout.Ribbon)]
    public async Task The_window_says_a_newer_comic_cannot_be_saved_until_another_is_opened(InterfaceLayout layout)
    {
        var folder = NewerComic();
        var before = File.ReadAllText(Path.Combine(folder, "stanley.json"));
        var window = CanvasLayoutHarness.Open(layout: layout);
        var vm = (MainWindowViewModel)window.DataContext!;
        var notice = window.FindControl<Border>("NewerStanleyNotice")!;
        var caption = window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Name == "CaptionText" && t.IsEffectivelyVisible);
        Assert.False(notice.IsVisible);

        await vm.OpenAsync(folder);
        Dispatcher.UIThread.RunJobs();

        Assert.True(notice.IsEffectivelyVisible);
        Assert.Contains("newer Stanley", window.FindControl<TextBlock>("NewerStanleyNoticeText")!.Text, StringComparison.Ordinal);
        Assert.Contains("needs a newer Stanley", caption.Text, StringComparison.Ordinal);
        LookTabTests.Snapshot(window, $"newer-comic-{layout}".ToLowerInvariant());

        // Ctrl+S, as the user would: the File view opens on why not, and the comic is as it was.
        await vm.SaveCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsBackstageOpen);
        Assert.Equal(ProjectFormat.NewerMessage, window.BackstageControl.FindControl<TextBlock>("MessageText")!.Text);
        Assert.Equal(before, File.ReadAllText(Path.Combine(folder, "stanley.json")));

        await vm.NewAsync(null);
        Dispatcher.UIThread.RunJobs();
        Assert.False(notice.IsVisible);
        Assert.DoesNotContain("newer Stanley", caption.Text, StringComparison.Ordinal);
    }
}

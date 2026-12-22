using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Editors;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// File › Export (docs/export.md), which both layouts share: what to make, which pages, what
/// quality - and one button that, left alone, exports the whole comic as a PDF.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class ExportPageTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-export-page-" + Guid.NewGuid().ToString("N"));

    private readonly SynchronizationContext? _before = SynchronizationContext.Current;

    // An export of several pages runs on another thread; the real app's dispatcher is what brings its end back to the window.
    public ExportPageTests()
    {
        Directory.CreateDirectory(_root);
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
    }

    public void Dispose()
    {
        SynchronizationContext.SetSynchronizationContext(_before);
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    /// <summary>Answers "where to?" with a file or a folder under the test's own temp folder, noting what was asked.</summary>
    private sealed class ExportHereDialogs(string root) : IFileDialogs
    {
        public List<string> Asked { get; } = [];
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveLocationAsync(string title, string suggestedName)
        {
            Asked.Add("folder: " + suggestedName);
            return Task.FromResult<string?>(Path.Combine(root, suggestedName));
        }
        public Task<string?> PickOpenFileAsync(string title, string extension, string fileTypeName) => Task.FromResult<string?>(null);
        public Task<string?> PickExportFileAsync(string title, string suggestedFileName, string extension, string fileTypeName)
        {
            Asked.Add("file: " + suggestedFileName);
            return Task.FromResult<string?>(Path.Combine(root, suggestedFileName));
        }
        public Task<SaveChangesChoice> AskSaveChangesAsync(string documentTitle) => Task.FromResult(SaveChangesChoice.Cancel);
        public Task<string?> PickSvgEditorAsync(string? currentPath) => Task.FromResult<string?>(null);
        public Task<bool> AskDeleteIssueAsync(string caption) => Task.FromResult(false);
        public Task<bool> AskInstallUpdateAsync(string version, string? notes) => Task.FromResult(false);
    }

    private (MainWindow Window, ExportHereDialogs Dialogs) Open(InterfaceLayout layout, int pageCount)
    {
        var dialogs = new ExportHereDialogs(_root);
        var window = new MainWindow(new MainWindowViewModel(dialogs, new RecentProjects(null), settings: new AppSettings(null) { InterfaceLayout = layout }));
        ToolTip.SetServiceEnabled(window, false);
        window.Show();
        for (var i = 1; i < pageCount; i++)
            window.ViewModel.Navigator!.AddPageCommand.Execute(null);
        window.ViewModel.ShowBackstage(BackstagePage.Export);
        Dispatcher.UIThread.RunJobs();
        return (window, dialogs);
    }

    private static T Named<T>(MainWindow window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<Backstage>().Single().GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, button.Name);
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Lets a background export finish and its end reach the window.</summary>
    private static void WaitForExport(MainWindow window)
    {
        var until = DateTime.UtcNow.AddSeconds(60);
        do
        {
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        } while (window.ViewModel.IsExporting && DateTime.UtcNow < until);
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.ViewModel.IsExporting);
    }

    [Theory]
    [InlineData(InterfaceLayout.Ribbon)]
    [InlineData(InterfaceLayout.Canvas)]
    public void The_Export_button_alone_exports_every_page_as_a_PDF(InterfaceLayout layout)
    {
        var (window, dialogs) = Open(layout, pageCount: 3);

        var kinds = Named<ListBox>(window, "ExportKindList");
        Assert.Equal(["PDF", "Pictures", "Comic archive", "Long strip"], kinds.Items.Cast<ExportKindChoice>().Select(k => k.Name));
        Assert.Equal(0, kinds.SelectedIndex);
        Assert.True(Named<RadioButton>(window, "ExportAllPagesButton").IsChecked);
        Assert.Equal("All (3 pages)", Named<RadioButton>(window, "ExportAllPagesButton").Content);
        Assert.False(Named<ComboBox>(window, "ExportQualityBox").IsEffectivelyVisible); // a PDF has no pixels to choose
        Assert.Equal("All 3 pages, as one PDF file.", Named<TextBlock>(window, "ExportSummaryText").Text);
        Assert.False(Named<StackPanel>(window, "ExportProgressPanel").IsEffectivelyVisible);
        LookTabTests.Snapshot(window, $"export-page-{layout}");

        Click(Named<Button>(window, "ExportButton"));
        WaitForExport(window);

        Assert.Equal(["file: Untitled comic.pdf"], dialogs.Asked);
        var pdf = Path.Combine(_root, "Untitled comic.pdf");
        Assert.Contains("/Count 3", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(pdf)), StringComparison.Ordinal);
        Assert.False(window.ViewModel.IsBackstageOpen);
        Assert.True(window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ExportNotice").IsVisible);
        Assert.Equal(pdf, window.ViewModel.ExportedPath);
    }

    [Fact]
    public void Pictures_of_a_range_of_pages_at_a_chosen_quality_go_into_a_folder()
    {
        var (window, dialogs) = Open(InterfaceLayout.Canvas, pageCount: 4);
        var vm = window.ViewModel;

        Named<ListBox>(window, "ExportKindList").SelectedIndex = 1;
        Dispatcher.UIThread.RunJobs();
        var quality = Named<ComboBox>(window, "ExportQualityBox");
        Assert.True(quality.IsEffectivelyVisible);
        Assert.True(Named<ComboBox>(window, "ExportImageFormatBox").IsEffectivelyVisible);
        Assert.Equal("Print (300 dpi)", Assert.IsType<ExportQualityChoice>(quality.SelectedItem).Name);
        quality.SelectedIndex = 0; // Screen
        Named<TextBox>(window, "ExportRangeBox").Text = "2-3";
        Dispatcher.UIThread.RunJobs();

        Assert.True(Named<RadioButton>(window, "ExportPageRangeButton").IsChecked); // typing a range picks it
        Assert.False(Named<RadioButton>(window, "ExportAllPagesButton").IsChecked);
        Assert.Equal("2 pages (2-3), as numbered pictures in a new folder: 794 × 1123 px each.", Named<TextBlock>(window, "ExportSummaryText").Text);
        LookTabTests.Snapshot(window, "export-page-pictures");

        Click(Named<Button>(window, "ExportButton"));
        WaitForExport(window);

        Assert.Equal(["folder: Untitled comic pages"], dialogs.Asked);
        var folder = Path.Combine(_root, "Untitled comic pages");
        Assert.Equal(["page-002.png", "page-003.png"], Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order());
        Assert.Equal(folder, vm.ExportedPath);
        Assert.Null(vm.Message);
    }

    [Fact]
    public void Pages_that_arent_there_are_said_in_red_and_the_button_waits_for_them_to_be_put_right()
    {
        var (window, dialogs) = Open(InterfaceLayout.Ribbon, pageCount: 2);

        Named<TextBox>(window, "ExportRangeBox").Text = "5";
        Dispatcher.UIThread.RunJobs();

        var problem = Named<TextBlock>(window, "ExportProblemText");
        Assert.True(problem.IsEffectivelyVisible);
        Assert.Equal("There's no page 5: the comic has 2 pages.", problem.Text);
        Assert.False(Named<TextBlock>(window, "ExportSummaryText").IsEffectivelyVisible);
        Assert.False(Named<Button>(window, "ExportButton").IsEffectivelyEnabled);
        LookTabTests.Snapshot(window, "export-page-problem");

        Named<RadioButton>(window, "ExportCurrentPageButton").IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.False(problem.IsEffectivelyVisible);
        Assert.Equal("Page 2, as one PDF file.", Named<TextBlock>(window, "ExportSummaryText").Text);
        Click(Named<Button>(window, "ExportButton"));
        Assert.Equal(["file: Untitled comic - page 2.pdf"], dialogs.Asked);
    }

    [Fact]
    public void The_canvas_layouts_main_menu_reaches_the_same_page()
    {
        var (window, _) = Open(InterfaceLayout.Canvas, pageCount: 1);
        window.ViewModel.IsBackstageOpen = false;
        Dispatcher.UIThread.RunJobs();
        var bar = CanvasLayoutHarness.TopBar(window);

        var button = bar.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "MainMenuButton");
        bar.MainMenu.ShowAt(button);
        Dispatcher.UIThread.RunJobs();
        var export = bar.MainMenu.Items.OfType<MenuItem>().Single(i => i.Name == "MenuExportItem");
        export.Open();
        Dispatcher.UIThread.RunJobs();
        var more = export.Items.OfType<MenuItem>().Single(i => i.Name == "MenuExportPageItem");
        Assert.Equal(["All pages as PDF…", "This page as PNG…", "More ways to export…"], export.Items.OfType<MenuItem>().Select(i => i.Header));
        more.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Dispatcher.UIThread.RunJobs();

        Assert.True(window.ViewModel.IsBackstageOpen);
        Assert.Equal(BackstagePage.Export, window.ViewModel.BackstagePage);
        Assert.True(Named<Button>(window, "ExportButton").IsEffectivelyVisible);
    }

    /// <summary>"Exporting page 3 of 12…" is news, not a failure: the canvas layout's message line is red only for a problem, like the title bar's.</summary>
    [Fact]
    public void The_canvas_layouts_message_line_is_red_only_for_a_problem()
    {
        var (window, _) = Open(InterfaceLayout.Canvas, pageCount: 1);
        var vm = window.ViewModel;
        vm.IsBackstageOpen = false;
        var message = CanvasLayoutHarness.TopBar(window).GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "MessageText");
        Avalonia.Media.Color Colour() => Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(message.Foreground).Color;
        Assert.True(window.TryFindResource("StanleyErrorBrush", window.ActualThemeVariant, out var error));
        var red = Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(error).Color;

        vm.ExportCurrentPage = true;
        vm.ExportCommand.Execute(null); // one page: done at once, leaving no message
        Dispatcher.UIThread.RunJobs();
        Assert.Null(vm.Message);

        Assert.True(vm.ExportAsync(new ExportOptions(ExportKind.Images, [7])).IsCompleted); // no such page
        vm.IsBackstageOpen = false;
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.IsMessageProblem);
        Assert.Equal(red, Colour());

        vm.DismissExportNotice();
        vm.SaveAsCommand.Execute(null); // "Saved to …"
        Dispatcher.UIThread.RunJobs();
        Assert.False(vm.IsMessageProblem);
        Assert.NotNull(vm.Message);
        Assert.NotEqual(red, Colour());
    }
}

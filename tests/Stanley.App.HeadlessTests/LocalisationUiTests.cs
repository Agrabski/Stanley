using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Stanley.App.Documents;
using Stanley.Localization;

namespace Stanley.App.HeadlessTests;

/// <summary>
/// The UI's language (docs/localisation.md): the window in Polish, in both layouts, and File › Options ›
/// Language. Each test that wants Polish asks for it in a <see cref="Loc.Scope(string)"/> - every other
/// test, on any machine, reads English.
/// </summary>
[Collection("Page Editor Tests")]
public sealed class LocalisationUiTests
{
    private static T Named<T>(Control root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Backstage Backstage(MainWindow window) => window.GetVisualDescendants().OfType<Backstage>().Single();

    private static IEnumerable<string> Texts(Control root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? "");

    /// <summary>With <c>STANLEY_SNAPSHOTS</c> naming a folder, saves what the window shows there - to look a language's layout over by eye.</summary>
    private static void Snapshot(MainWindow window, string name)
    {
        if (Environment.GetEnvironmentVariable("STANLEY_SNAPSHOTS") is not { Length: > 0 } folder)
            return;
        Dispatcher.UIThread.RunJobs();
        Directory.CreateDirectory(folder);
        using var frame = window.CaptureRenderedFrame();
        frame?.Save(Path.Combine(folder, name + ".png"));
    }

    [Fact]
    public void Without_a_language_set_the_window_is_in_English()
    {
        var window = CanvasLayoutHarness.Open(layout: InterfaceLayout.Ribbon);

        Assert.Equal("File", Named<Button>(window, "FileButton").Content);
        window.Close();
    }

    [Fact]
    public void The_ribbon_window_and_its_File_view_read_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var folder = Path.Combine(Path.GetTempPath(), "stanley-polish-" + Guid.NewGuid().ToString("N"));
        var window = CanvasLayoutHarness.Open(new Stanley.Editors.MyAssetsLibrary(folder), InterfaceLayout.Ribbon);

        Assert.Equal("Plik", Named<Button>(window, "FileButton").Content);
        Assert.Contains("niezapisan", window.ViewModel.DocumentCaption); // "… – jeszcze niezapisany"
        Snapshot(window, "pl-ribbon");

        foreach (var page in Enum.GetValues<BackstagePage>())
        {
            window.ViewModel.ShowBackstage(page);
            Dispatcher.UIThread.RunJobs();
            Snapshot(window, "pl-file-" + page.ToString().ToLowerInvariant());
        }

        window.ViewModel.ShowBackstage(BackstagePage.Options);
        Dispatcher.UIThread.RunJobs();
        var texts = Texts(Backstage(window)).ToList();
        Assert.Contains("Opcje", texts);
        Assert.Contains("Język", texts);
        Assert.Contains("Skróty klawiszowe", texts);
        Assert.DoesNotContain("Options", texts);
        Assert.Equal("Wstążka – karty z narzędziami nad stroną, jak w Wordzie", Named<RadioButton>(Backstage(window), "RibbonLayoutButton").Content);

        window.ViewModel.ShowBackstage(BackstagePage.Export);
        Dispatcher.UIThread.RunJobs();
        Assert.StartsWith("Jedyna strona – jako jeden plik PDF.", window.ViewModel.ExportSummary);
        Assert.Equal("Wszystkie (1 strona)", window.ViewModel.ExportAllPagesText);
        window.Close();
        if (Directory.Exists(folder))
            Directory.Delete(folder, recursive: true);
    }

    [Fact]
    public void The_canvas_layouts_top_bar_and_menu_read_in_Polish()
    {
        using var polish = Loc.Scope(Languages.Polish);
        var window = CanvasLayoutHarness.Open();
        var bar = CanvasLayoutHarness.TopBar(window);

        var menu = Assert.IsType<MenuFlyout>(Named<Button>(bar, "MainMenuButton").Flyout);
        var headers = menu.Items.OfType<MenuItem>().Select(i => i.Header as string).ToList();
        Assert.Contains("Edycja", headers);
        Assert.Contains("Widok", headers);
        Assert.DoesNotContain("Edit", headers);
        Snapshot(window, "pl-canvas");

        menu.ShowAt(Named<Button>(bar, "MainMenuButton"));
        Dispatcher.UIThread.RunJobs();
        Snapshot(window, "pl-canvas-menu");
        menu.Hide();
        window.ViewModel.ShowBackstage(BackstagePage.Options);
        Dispatcher.UIThread.RunJobs();
        Snapshot(window, "pl-canvas-file-options");
        window.Close();
    }

    [Fact]
    public void Options_offers_the_languages_each_under_its_own_name_and_a_change_waits_for_a_restart()
    {
        var settings = new AppSettings(null);
        var window = new MainWindow(new MainWindowViewModel(CanvasLayoutHarness.NoFileDialogs(), new RecentProjects(null), settings: settings));
        window.Show();
        window.ViewModel.ShowBackstage(BackstagePage.Options);
        Dispatcher.UIThread.RunJobs();
        var box = Named<ComboBox>(Backstage(window), "LanguageBox");
        var note = Named<StackPanel>(Backstage(window), "LanguageRestartNote");

        Assert.Equal(["System default", "English", "Polski"], box.Items.OfType<LanguageChoice>().Select(c => c.Name));
        Assert.Equal(0, box.SelectedIndex);
        Assert.False(note.IsVisible);

        box.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("pl", settings.Language);
        Assert.True(note.IsVisible);
        Assert.Equal("Options", Texts(Backstage(window)).First(t => t is "Options" or "Opcje")); // this window stays as it was
        Assert.True(window.ViewModel.RestartCommand.CanExecute(null));

        box.SelectedIndex = 0; // changed their mind: nothing to restart for
        Dispatcher.UIThread.RunJobs();
        Assert.Null(settings.Language);
        Assert.False(note.IsVisible);
        window.Close();
    }
}

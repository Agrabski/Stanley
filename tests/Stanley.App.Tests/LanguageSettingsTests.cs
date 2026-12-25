using Stanley.App.Documents;
using Stanley.Localization;
using Xunit;

namespace Stanley.App.Tests;

/// <summary>File › Options › Language (docs/localisation.md): an application-level setting that applies on restart, like the layout.</summary>
public sealed class LanguageSettingsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "stanley-language-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void The_systems_language_is_the_default_and_a_choice_is_remembered()
    {
        var path = Path.Combine(_root, "settings.txt");
        Assert.Null(new AppSettings(path).Language);

        new AppSettings(path).Language = Languages.Polish;
        Assert.Equal("pl", new AppSettings(path).Language);
        Assert.Contains("Language=pl", File.ReadAllLines(path));

        new AppSettings(path).Language = null;
        Assert.Null(new AppSettings(path).Language);
    }

    [Fact]
    public void A_language_this_version_doesnt_have_reads_as_the_systems()
    {
        var path = Path.Combine(_root, "settings.txt");
        Directory.CreateDirectory(_root);
        File.WriteAllLines(path, ["Language=tlh"]);

        Assert.Null(new AppSettings(path).Language);
    }

    [Fact]
    public void Options_lists_System_default_then_every_language_under_its_own_name()
    {
        var vm = new MainWindowViewModel(new NoDialogs(), new RecentProjects(null), settings: new AppSettings(null) { Language = Languages.Polish });

        Assert.Equal([null, "en", "pl"], vm.LanguageChoices.Select(c => c.Code));
        Assert.Equal(["System default", "English", "Polski"], vm.LanguageChoices.Select(c => c.Name));
        Assert.Equal("pl", vm.SelectedLanguage.Code);
    }

    [Fact]
    public void Changing_the_language_in_Options_keeps_this_window_as_it_is_until_a_restart()
    {
        var settings = new AppSettings(null);
        var vm = new MainWindowViewModel(new NoDialogs(), new RecentProjects(null), settings: settings);
        var restarts = 0;
        vm.RestartRequested += (_, _) => restarts++;

        Assert.Null(vm.SelectedLanguage.Code);
        Assert.False(vm.IsLanguageRestartPending);
        Assert.False(vm.RestartCommand.CanExecute(null));

        vm.SelectedLanguage = vm.LanguageChoices.Single(c => c.Code == "pl");

        Assert.Equal("pl", settings.Language);
        Assert.Equal("en", Loc.Language); // nothing on screen changes
        Assert.True(vm.IsLanguageRestartPending);
        Assert.False(vm.IsLayoutRestartPending);
        Assert.True(vm.RestartCommand.CanExecute(null));
        vm.RestartCommand.Execute(null);
        Assert.Equal(1, restarts);

        vm.SelectedLanguage = vm.LanguageChoices[0]; // changed their mind: nothing to restart for
        Assert.Null(settings.Language);
        Assert.False(vm.IsLanguageRestartPending);
        Assert.False(vm.RestartCommand.CanExecute(null));
    }

    [Fact]
    public void The_File_views_messages_follow_the_language()
    {
        var vm = new MainWindowViewModel(new NoDialogs(), new RecentProjects(null), settings: new AppSettings(null));
        Assert.Equal("1 page, 1 panel, 0 bubbles", vm.PanelCountText);
        Assert.EndsWith(" - not saved yet", vm.DocumentCaption);

        using var polish = Loc.Scope(Languages.Polish);

        Assert.Equal("1 strona, 1 kadr, 0 dymków", vm.PanelCountText);
        Assert.EndsWith(" – jeszcze niezapisany", vm.DocumentCaption);
        Assert.Equal("Jeszcze niezapisany – przy zapisywaniu wybierzesz dla niego folder.", vm.LocationText);
        Assert.EndsWith("210 × 297 mm, spad 3 mm", vm.PageSizeText);
    }

    private sealed class NoDialogs : IFileDialogs
    {
        public Task<string?> PickFolderAsync(string title) => Task.FromResult<string?>(null);
        public Task<string?> PickSaveLocationAsync(string title, string suggestedName) => Task.FromResult<string?>(null);
        public Task<string?> PickOpenFileAsync(string title, string extension, string fileTypeName) => Task.FromResult<string?>(null);
        public Task<string?> PickExportFileAsync(string title, string suggestedFileName, string extension, string fileTypeName) => Task.FromResult<string?>(null);
        public Task<SaveChangesChoice> AskSaveChangesAsync(string documentTitle) => Task.FromResult(SaveChangesChoice.Cancel);
        public Task<string?> PickSvgEditorAsync(string? currentPath) => Task.FromResult<string?>(null);
        public Task<bool> AskInstallUpdateAsync(string version, string? notes) => Task.FromResult(false);
        public Task<bool> AskDeleteIssueAsync(string caption) => Task.FromResult(false);
    }
}
